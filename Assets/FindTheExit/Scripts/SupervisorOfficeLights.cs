using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The Supervisor's office lighting. At the start of every loop his office is dark: the lights are off, and
    /// one narrow beam of light falls on his desk (on the Master Key), so the room is barely visible. When you're
    /// done with him (you fail his review, refuse his offer, or take the Master Key) the lights flicker and come
    /// back on, and stay on until the next loop, when it's dark again because he's back.
    /// Applies to the real office and the loop copy's. Made by itself (with <see cref="MasterKeyEvent"/>).
    /// </summary>
    public class SupervisorOfficeLights : MonoBehaviour
    {
        public static SupervisorOfficeLights Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        public class Beam
        {
            public Light light;
            public Renderer bulb;
            public AudioSource hum;
            public float baseIntensity;
            public bool broken;
            public float seed;
            public Color color;
            public bool isCopy;
        }

        class Office
        {
            public Transform root;
            public Bounds bounds;
            public readonly List<(Light l, float i, Color c)> lights = new List<(Light, float, Color)>();
            public readonly List<Renderer> glowing = new List<Renderer>();
            public Beam beam;
        }

        readonly List<Office> offices = new List<Office>();
        public bool Lit { get; private set; } = true;
        /// <summary>Extra darkness on top (0..1, 1 = nothing extra), e.g. while the beam is broken.</summary>
        public float extraDark = 1f;

        // The world's ambient light: dimmed while you're inside his dark office.
        bool ambientKnown;
        float ambientI;
        Color ambient, sky, equator, ground;
        float ambientK = 1f;
        bool ambientTouched;
        Transform player;
        MaterialPropertyBlock block;
        Color tint = Color.white;
        float flickerRate = 1f;

        void Awake() => Instance = this;
        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        void Start()
        {
            var fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null) player = fpc.transform;
            block = new MaterialPropertyBlock();

            var review = PerformanceReview.Instance != null ? PerformanceReview.Instance : FindObjectOfType<PerformanceReview>();
            Transform realOffice = review != null ? review.office : null;
            Vector3? deskLocal = null;
            if (realOffice != null && review.desk != null) deskLocal = realOffice.InverseTransformPoint(Middle(review.desk));

            var keys = new List<Pickup>();
            foreach (var p in FindObjectsOfType<Pickup>(true)) if (p.itemId == MasterKeyEvent.KeyId) keys.Add(p);

            foreach (var t in FindObjectsOfType<Transform>(true))
            {
                if (t.name != "Supervisor's Office") continue;
                var o = new Office { root = t, bounds = Bounds(t) };
                foreach (var l in t.GetComponentsInChildren<Light>(true))
                    if (l.type != LightType.Directional) o.lights.Add((l, l.intensity, l.color));
                foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor") && m.GetColor("_EmissionColor").maxColorComponent > 0.05f)
                        { o.glowing.Add(r); break; }

                // The beam: on the Master Key if it's in this office, else the middle of his desk.
                Vector3 aim;
                var key = keys.Find(k => k.transform.IsChildOf(t) || o.bounds.Contains(k.transform.position));
                if (key != null) aim = key.transform.position;
                else if (deskLocal.HasValue) aim = t.TransformPoint(deskLocal.Value);
                else aim = new Vector3(o.bounds.center.x, o.bounds.min.y + 0.8f, o.bounds.center.z);
                o.beam = MakeBeam(t, aim, GameAudio.InCopy(t));
                offices.Add(o);
            }
            SetDark();
        }

        Beam MakeBeam(Transform office, Vector3 aim, bool isCopy)
        {
            float up = 2.3f;
            if (Physics.Raycast(aim + Vector3.up * 0.3f, Vector3.up, out var hit, 5f, ~0, QueryTriggerInteraction.Ignore))
                up = Mathf.Max(0.9f, hit.distance + 0.3f - 0.3f);
            Vector3 side = new Vector3(0.3f, 0f, 0.2f);
            Vector3 at = aim + Vector3.up * up + side;

            var holder = new GameObject("Desk Beam");
            holder.transform.SetParent(office, true);
            holder.transform.position = at;
            holder.transform.rotation = Quaternion.LookRotation(aim - at);

            var l = holder.AddComponent<Light>();
            l.type = LightType.Spot;
            l.spotAngle = 30f;
            l.innerSpotAngle = 8f;
            l.range = up + 2.5f;
            l.color = new Color(1f, 0.9f, 0.72f);
            l.intensity = 6f;
            l.shadows = isCopy ? LightShadows.None : LightShadows.Soft;

            var bulbMat = FxKit.Mat(new Color(1f, 0.95f, 0.8f), 0.8f, new Color(1f, 0.85f, 0.6f) * 3f);
            var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(bulb.GetComponent<Collider>());
            bulb.name = "Bulb";
            bulb.transform.SetParent(holder.transform, false);
            bulb.transform.localScale = Vector3.one * 0.07f;
            var br = bulb.GetComponent<MeshRenderer>();
            br.sharedMaterial = bulbMat;
            br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var cord = FxKit.Box("Cord", holder.transform, at + Vector3.up * 0.2f, new Vector3(0.008f, 0.4f, 0.008f), FxKit.Mat(new Color(0.05f, 0.05f, 0.05f)), false);
            cord.transform.rotation = Quaternion.identity;

            var beam = new Beam { light = l, bulb = br, baseIntensity = l.intensity, seed = Random.value * 100f, color = l.color, isCopy = isCopy };
            if (!isCopy && GameAudio.I != null) beam.hum = GameAudio.Loop3D(holder.transform, GameAudio.I.ElectricalBuzzClip, 0.18f, 6f);
            return beam;
        }

        // ------------------------------------------------------------------ states

        /// <summary>Dark, with the beam on the desk (start of every loop).</summary>
        public void SetDark()
        {
            StopAllCoroutines();
            Lit = false;
            tint = Color.white;
            flickerRate = 1f;
            extraDark = 1f;
            foreach (var o in offices)
            {
                foreach (var (l, i, c) in o.lights) if (l != null) { l.intensity = 0f; l.color = c; }
                Glow(o, false);
                var b = o.beam;
                if (b != null && b.light != null)
                {
                    b.broken = false;
                    b.light.enabled = true;
                    b.light.color = b.color;
                    if (b.bulb != null) b.bulb.enabled = true;
                    if (b.hum != null && !b.hum.isPlaying) b.hum.Play();
                }
            }
        }

        void OnLooped(int loops) => SetDark();

        /// <summary>The lights stutter and come back on. atDarkMoment runs in the black just before (he goes then).</summary>
        public IEnumerator FlickerOn(System.Action atDarkMoment = null)
        {
            SetOffice(0f);
            foreach (var o in offices) Beams(o, false);
            yield return new WaitForSeconds(0.6f);
            atDarkMoment?.Invoke();
            tint = Color.white;
            float[] steps = { 0.6f, 0.05f, 1f, 0.2f, 0.8f, 0.1f, 1f };
            float[] waits = { 0.09f, 0.14f, 0.07f, 0.11f, 0.06f, 0.18f, 0f };
            Lit = true;
            for (int i = 0; i < steps.Length; i++)
            {
                SetOffice(steps[i]);
                if (GameAudio.I != null && i == 0 && player != null) GameAudio.Switch(player.position + Vector3.up);
                if (waits[i] > 0f) yield return new WaitForSeconds(waits[i]);
            }
            extraDark = 1f;
            SetOffice(1f);
        }

        public void StartFlickerOn(System.Action atDarkMoment = null) => StartCoroutine(FlickerOn(atDarkMoment));

        /// <summary>For the review: the beam stutters a few times, then settles (the room stays dark).</summary>
        public IEnumerator ReviewFlicker()
        {
            float[] steps = { 0.1f, 1f, 0.05f, 0.8f, 0.2f, 1f, 0.02f, 0.7f };
            float[] waits = { 0.08f, 0.15f, 0.1f, 0.25f, 0.07f, 0.4f, 0.15f, 0.1f };
            for (int i = 0; i < steps.Length; i++)
            {
                flickerRate = steps[i];
                yield return new WaitForSeconds(waits[i]);
            }
            flickerRate = 0.7f;
        }

        /// <summary>The beam goes red (he's angry).</summary>
        public void Tint(Color c) => tint = c;

        /// <summary>The beam's bulb bursts (the nearest one to where; all beams go out). Returns where it burst.</summary>
        public Vector3 BreakBeam(Vector3 near)
        {
            Beam best = null;
            float d = float.MaxValue;
            foreach (var o in offices)
            {
                var b = o.beam;
                if (b == null || b.light == null) continue;
                float dd = (b.light.transform.position - near).sqrMagnitude;
                if (dd < d) { d = dd; best = b; }
            }
            foreach (var o in offices) Beams(o, false);
            return best != null ? best.light.transform.position : near + Vector3.up * 2f;
        }

        /// <summary>A flash: the office lights at this level (0..1) right now, without changing the state.</summary>
        public void SetOffice(float k)
        {
            foreach (var o in offices)
            {
                foreach (var (l, i, c) in o.lights) if (l != null) { l.intensity = i * k; l.color = c; }
                Glow(o, k > 0.5f);
            }
        }

        void Beams(Office o, bool on)
        {
            var b = o.beam;
            if (b == null || b.light == null) return;
            b.broken = !on;
            b.light.enabled = on;
            if (b.bulb != null) b.bulb.enabled = on;
            if (b.hum != null) { if (on) { if (!b.hum.isPlaying) b.hum.Play(); } else b.hum.Stop(); }
        }

        void Glow(Office o, bool on)
        {
            foreach (var r in o.glowing)
            {
                if (r == null) continue;
                if (on) r.SetPropertyBlock(null);
                else
                {
                    r.GetPropertyBlock(block);
                    block.SetColor("_EmissionColor", Color.black);
                    r.SetPropertyBlock(block);
                }
            }
        }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            float t = Time.time;
            foreach (var o in offices)
            {
                var b = o.beam;
                if (b == null || b.broken || b.light == null || !b.light.enabled) continue;
                // An unsteady beam: a slow waver, and now and then it drops out for a moment.
                float n = Mathf.PerlinNoise(b.seed, t * 3f);
                bool drop = Mathf.PerlinNoise(b.seed + 9f, t * 1.3f) > 0.74f && Mathf.Repeat(t * 13f + b.seed, 1f) > 0.45f;
                float k = (drop ? 0.05f : 0.8f + 0.3f * n) * flickerRate;
                b.light.intensity = b.baseIntensity * k;
                b.light.color = b.color * tint;
                if (b.bulb != null) b.bulb.enabled = k > 0.2f;
            }
            Ambient();
        }

        /// <summary>The player is standing in his office while it's dark.</summary>
        public static bool PlayerInsideDark => Instance != null && Instance.PlayerInDarkOffice();

        bool PlayerInDarkOffice()
        {
            if (Lit || player == null) return false;
            foreach (var o in offices)
            {
                var b = o.bounds;
                b.Expand(new Vector3(0f, 2f, 0f));
                if (b.Contains(player.position)) return true;
            }
            return false;
        }

        /// <summary>Inside his dark office, the world's ambient light dims too, so it's barely visible.</summary>
        void Ambient()
        {
            bool skip = MainMenu.AtStart || FinalRoom.Active || EndingCutscene.Playing || FalseExitEnding.Playing || Apartment.Active || RealityEssenceQuest.InChamber || RealityCollapse.Playing;
            if (skip) { ambientKnown = false; ambientTouched = false; ambientK = 1f; return; }
            if (!ambientKnown)
            {
                ambientKnown = true;
                ambientI = RenderSettings.ambientIntensity;
                ambient = RenderSettings.ambientLight;
                sky = RenderSettings.ambientSkyColor;
                equator = RenderSettings.ambientEquatorColor;
                ground = RenderSettings.ambientGroundColor;
            }
            float target = (PlayerInDarkOffice() ? 0.3f : 1f) * extraDark;
            ambientK = Mathf.MoveTowards(ambientK, target, Time.deltaTime * 1.5f);
            if (ambientK < 0.999f || ambientTouched)
            {
                ambientTouched = ambientK < 0.999f;
                float k = ambientTouched ? ambientK : 1f;
                RenderSettings.ambientIntensity = ambientI * k;
                RenderSettings.ambientLight = ambient * k;
                RenderSettings.ambientSkyColor = sky * k;
                RenderSettings.ambientEquatorColor = equator * k;
                RenderSettings.ambientGroundColor = ground * k;
            }
        }

        /// <summary>Set the ambient darkness at once (for a sudden blackout).</summary>
        public void SnapAmbient(float k) { ambientK = k; extraDark = k; }

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(t.position, Vector3.one * 6f);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static Vector3 Middle(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return t.position;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b.center;
        }
    }
}
