using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FindTheExit
{
    /// <summary>
    /// The third use of the Reality Essence at the exit door: the Supervisor's control breaks, and the office
    /// comes apart. The Essence leaves your hand and hangs in front of the door, a beam of light into it; glowing
    /// cracks race out across the walls, floor and ceiling; the lights stutter and the picture glitches; pieces of
    /// the building break off and fall away, until there's nothing left but white... and you're standing in the
    /// white room (<see cref="FinalRoom"/>, freedom version). The Supervisor, for once, is afraid.
    /// Started by <see cref="RealityEssenceQuest"/>; nothing to set up.
    /// </summary>
    public class RealityCollapse : MonoBehaviour
    {
        public static bool Playing { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Playing = false;

        static readonly (string line, float pause, float at)[] Lines =
        {
            ("Wait...", 0.6f, 1.2f),
            ("What have you done?", 0.8f, 4f),
            ("No. No, that's not possible.", 0.8f, 8f),
            ("That doesn't belong here.", 0.5f, 12f),
        };

        ExitDoor door;
        Transform rig;
        Camera cine, main;
        float shake, glitch, white;
        readonly List<(LineRenderer line, Vector3[] points, float start, float speed)> cracks = new List<(LineRenderer, Vector3[], float, float)>();
        readonly List<(Transform t, Vector3 v, Vector3 spin, float die)> chunks = new List<(Transform, Vector3, Vector3, float)>();
        readonly List<(Light l, float i)> lights = new List<(Light, float)>();
        Material crackMat;

        public static void Play(ExitDoor door)
        {
            if (Playing) return;
            Playing = true;
            var c = new GameObject("Reality Collapse").AddComponent<RealityCollapse>();
            c.door = door;
        }

        void Start() => StartCoroutine(Run());

        IEnumerator Run()
        {
            FirstPersonController.InputBlocked = true;
            Dialogue.NoSkip = true;
            Dialogue.otherDialogueOn = false;
            GameAudio.Silenced = true;
            main = Camera.main;
            Vector3 eye = main != null ? main.transform.position : door.ClosedCenter - door.ClosedForward * 2f;
            rig = FxKit.CineRig(out cine);
            cine.clearFlags = CameraClearFlags.SolidColor;
            cine.backgroundColor = Color.white;   // whatever falls away shows white behind it

            // The Essence leaves your hand and hangs before the door.
            var inv = Inventory.Instance;
            Vector3 handAt = inv != null && inv.HeldView != null ? inv.HeldView.position : eye + rig.forward * 0.5f;
            if (inv != null) inv.Consume(RealityEssenceQuest.EssenceId);
            var orb = MakeOrb(handAt);
            Vector3 doorMid = door.ClosedCenter + Vector3.up * 0.15f;
            Vector3 toYou = eye - doorMid; toYou.y = 0f; toYou.Normalize();
            Vector3 hang = doorMid + toYou * 1.0f + Vector3.up * 0.25f;

            var rumble = FxKit.Source(gameObject, FxKit.Loop(false), 0f, true);
            var drone = FxKit.Source(gameObject, GameAudio.I != null ? GameAudio.I.horrorDrone : null, 0f, true, GameAudio.Channel.Ambience);
            var hum = FxKit.Source(gameObject, FxKit.Hum(), 0.5f, true);
            var beam = MakeBeam();

            // Everything that can fall, and every light that can fail.
            var parts = Gather(eye);
            foreach (var l in FindObjectsOfType<Light>())
                if (l.enabled && l.type != LightType.Directional && Vector3.Distance(l.transform.position, eye) < 35f) lights.Add((l, l.intensity));
            SeedCracks(eye, doorMid);

            float fogDensity0 = RenderSettings.fog ? RenderSettings.fogDensity : 0.005f;
            Color fogColor0 = RenderSettings.fog ? RenderSettings.fogColor : new Color(0.5f, 0.5f, 0.5f);
            Color ambient0 = RenderSettings.ambientLight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.ambientMode = AmbientMode.Flat;

            StartCoroutine(Speak());
            Quaternion look0 = rig.rotation;
            float total = 16f;
            int partIndex = 0;
            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                float k = t / total;
                // The orb: to the door, then blazing.
                float o = Mathf.Clamp01(t / 1.8f);
                orb.position = Vector3.Lerp(handAt, hang, o * o * (3f - 2f * o)) + Random.insideUnitSphere * 0.01f * k * 4f;
                orb.Rotate(new Vector3(30f, 200f, 50f) * Time.deltaTime * (1f + 3f * k));
                var ol = orb.GetComponentInChildren<Light>();
                if (ol != null) ol.intensity = 3f + 9f * k;
                beam.enabled = t > 1.6f;
                if (beam.enabled)
                {
                    beam.SetPosition(0, orb.position);
                    beam.SetPosition(1, doorMid + Random.insideUnitSphere * 0.03f);
                    float w = 0.03f + 0.09f * k + 0.02f * Mathf.Sin(t * 30f);
                    beam.startWidth = w; beam.endWidth = w * 1.6f;
                }

                // Escalation.
                shake = Mathf.Lerp(0.05f, 1.2f, k * k) + (Mathf.PerlinNoise(t * 2f, 3f) > 0.8f ? 0.5f : 0f);
                glitch = Mathf.Clamp01((t - 3f) / 9f);
                RealityDistortion.Force = Mathf.Clamp01(0.3f + glitch * 0.9f);
                rumble.volume = Mathf.Lerp(0.1f, 1f, k);
                rumble.pitch = Mathf.Lerp(0.8f, 1.2f, k);
                drone.volume = Mathf.Lerp(0f, 0.45f, k);
                hum.pitch = 1f + k;
                if (Random.value < Time.deltaTime * (1f + 6f * k)) FxKit.OneShot(FxKit.Crack(Random.Range(0, 4)), 0.4f + 0.5f * k, Random.Range(0.6f, 1.1f));

                // Cracks spread (from the door outwards).
                GrowCracks(t);

                // Lights stutter, then go.
                foreach (var (l, i) in lights)
                {
                    if (l == null) continue;
                    bool off = Random.value < 0.15f + 0.6f * glitch;
                    l.intensity = t > 11f ? Mathf.MoveTowards(l.intensity, 0f, Time.deltaTime * i) : off ? i * 0.05f : i * Random.Range(0.7f, 1.3f);
                }

                // Pieces break off: a few at first, then everything.
                if (t > 4f)
                {
                    float rate = Mathf.Lerp(3f, 60f, Mathf.Clamp01((t - 4f) / 10f));
                    int target = Mathf.Min(parts.Count, partIndex + Mathf.CeilToInt(rate * Time.deltaTime));
                    for (; partIndex < target; partIndex++) BreakOff(parts[partIndex], eye);
                }
                MoveChunks();

                // White: fog and light flood in as the building goes.
                float w2 = Mathf.Clamp01((t - 8f) / 7f);
                RenderSettings.fogColor = Color.Lerp(fogColor0, Color.white, w2);
                RenderSettings.fogDensity = Mathf.Lerp(fogDensity0, 0.22f, w2 * w2);
                RenderSettings.ambientLight = Color.Lerp(ambient0, Color.white * 1.3f, w2);
                white = Mathf.Clamp01((t - 14f) / 2f);

                // The camera: a step back, looking about as it all comes down.
                float drift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 3f));
                rig.position = Vector3.Lerp(eye, eye + toYou * 0.35f, drift);
                Quaternion toDoor = Quaternion.LookRotation(orb.position - rig.position);
                float wander = Mathf.Clamp01((t - 6f) / 6f);
                Quaternion about = toDoor * Quaternion.Euler(-25f * wander * Mathf.Sin(t * 0.4f) - 10f * wander, 40f * wander * Mathf.Sin(t * 0.27f), 6f * wander * Mathf.Sin(t * 0.9f));
                rig.rotation = Quaternion.Slerp(look0, about, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 1.5f)));
                cine.fieldOfView = Mathf.Lerp(cine.fieldOfView, 65f + 15f * k, Time.deltaTime);
                yield return null;
            }
            white = 1f;
            while (speaking) yield return null;
            yield return new WaitForSeconds(0.5f);

            // Clean up, and on into the white room.
            foreach (var c in cracks) if (c.line != null) Destroy(c.line.gameObject);
            foreach (var c in chunks) if (c.t != null) Destroy(c.t.gameObject);
            Destroy(orb.gameObject);
            Destroy(beam.gameObject);
            RealityDistortion.Force = 0f;
            FxKit.ReleaseCine(rig, main);
            FinalRoom.WhiteOut = 1f;
            FinalRoom.Enter(true);
            Playing = false;
            Destroy(gameObject);
        }

        bool speaking = true;

        IEnumerator Speak()
        {
            float start = Time.time;
            foreach (var (line, pause, at) in Lines)
            {
                while (Time.time - start < at || Dialogue.IsOpen) yield return null;
                Dialogue.TriggerSay(new[] { line }, Dialogue.EntityName, true);
                yield return null;
                while (Dialogue.IsOpen) yield return null;
                yield return new WaitForSeconds(pause);
            }
            speaking = false;
        }

        void LateUpdate()
        {
            if (cine == null) return;
            float n1 = Mathf.PerlinNoise(Time.time * 22f, 0f) - 0.5f, n2 = Mathf.PerlinNoise(0f, Time.time * 22f) - 0.5f;
            cine.transform.localPosition = new Vector3(n1, n2, 0f) * 0.07f * shake;
            cine.transform.localRotation = Quaternion.Euler(n2 * 2.5f * shake, n1 * 2.5f * shake, n1 * 4f * shake);
        }

        // ------------------------------------------------------------------ the Essence and its beam

        Transform MakeOrb(Vector3 at)
        {
            var root = new GameObject("Essence (released)").transform;
            root.position = at;
            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(core.GetComponent<Collider>());
            core.transform.SetParent(root, false);
            core.transform.localScale = Vector3.one * 0.09f;
            core.GetComponent<MeshRenderer>().sharedMaterial = FxKit.Mat(Color.white, 0.9f, new Color(0.7f, 0.95f, 1f) * 6f);
            for (int i = 0; i < 2; i++)
            {
                var f = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(f.GetComponent<Collider>());
                f.transform.SetParent(root, false);
                f.transform.localScale = Vector3.one * 0.13f;
                f.transform.localRotation = i == 0 ? Quaternion.Euler(45f, 0f, 45f) : Quaternion.Euler(0f, 45f, 35.26f);
                f.GetComponent<MeshRenderer>().sharedMaterial = FxKit.Mat(new Color(0.55f, 0.85f, 0.95f), 0.95f, new Color(0.2f, 0.6f, 0.75f) * 2f);
            }
            var l = new GameObject("Light").AddComponent<Light>();
            l.transform.SetParent(root, false);
            l.type = LightType.Point;
            l.color = new Color(0.5f, 0.92f, 1f);
            l.range = 8f;
            return root;
        }

        LineRenderer MakeBeam()
        {
            var go = new GameObject("Essence Beam");
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCapVertices = 4;
            lr.sharedMaterial = FxKit.Mat(Color.black, 0f, new Color(0.6f, 0.95f, 1f) * 5f);
            lr.enabled = false;
            return lr;
        }

        // ------------------------------------------------------------------ cracks

        /// <summary>Points on the surfaces around you (the door first), each the start of a glowing crack.</summary>
        void SeedCracks(Vector3 eye, Vector3 doorMid)
        {
            crackMat = FxKit.Mat(Color.black, 0f, new Color(0.55f, 0.92f, 1f) * 3.5f);
            var seeds = new List<(Vector3 p, Vector3 n, float order)>();
            for (int i = 0; i < 12; i++)
            {
                Vector3 aim = doorMid + new Vector3(Random.Range(-1.4f, 1.4f), Random.Range(-1.1f, 1.4f), Random.Range(-1.4f, 1.4f));
                if (Physics.Raycast(eye, (aim - eye).normalized, out var h, 8f, ~0, QueryTriggerInteraction.Ignore) && !IsPlayer(h.collider))
                    seeds.Add((h.point, h.normal, i * 0.15f));
            }
            for (int i = 0; i < WebPlatform.Count(70, 30); i++)
            {
                Vector3 d = Random.onUnitSphere;
                if (Physics.Raycast(eye, d, out var h, 14f, ~0, QueryTriggerInteraction.Ignore) && !IsPlayer(h.collider))
                    seeds.Add((h.point, h.normal, 2f + Vector3.Angle(d, doorMid - eye) / 180f * 8f + Random.Range(0f, 1.5f)));
            }
            foreach (var (p, n, order) in seeds)
            {
                AddCrack(p, n, order, Random.Range(14, 26), 0.03f);
                if (Random.value < 0.5f) AddCrack(p, n, order + 0.4f, Random.Range(6, 12), 0.018f);
            }
        }

        void AddCrack(Vector3 p, Vector3 n, float start, int count, float width)
        {
            Vector3 t1 = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 t2 = Vector3.Cross(n, t1);
            var pts = new Vector3[count];
            float a = Random.value * Mathf.PI * 2f;
            Vector2 q = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                pts[i] = p + t1 * q.x + t2 * q.y + n * 0.015f;
                a += Random.Range(-0.7f, 0.7f);
                q += new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(0.08f, 0.22f);
            }
            var go = new GameObject("Crack");
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = crackMat;
            lr.startWidth = width;
            lr.endWidth = width * 0.3f;
            lr.positionCount = 0;
            cracks.Add((lr, pts, start, Random.Range(8f, 16f)));
        }

        void GrowCracks(float t)
        {
            foreach (var (line, points, start, speed) in cracks)
            {
                if (line == null || t < start) continue;
                int n = Mathf.Clamp(Mathf.FloorToInt((t - start) * speed) + 1, 1, points.Length);
                if (n == line.positionCount) continue;
                line.positionCount = n;
                for (int i = 0; i < n; i++) line.SetPosition(i, points[i]);
            }
        }

        // ------------------------------------------------------------------ coming apart

        static bool IsPlayer(Collider c) => c.GetComponentInParent<FirstPersonController>() != null;

        /// <summary>What can break off around you, roughly ceiling first, then walls and things, then the floor.</summary>
        List<Renderer> Gather(Vector3 eye)
        {
            var list = new List<Renderer>();
            var loop = FindObjectOfType<LevelLoop>();
            var roots = new List<Transform>();
            if (loop != null && loop.level != null) roots.Add(loop.level);
            foreach (var c in FindObjectsOfType<LevelLoopCopy>()) roots.Add(c.transform);
            foreach (var root in roots)
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled || r is ParticleSystemRenderer || r is LineRenderer) continue;
                    if (r.transform.IsChildOf(rig)) continue;
                    if (Vector3.Distance(r.bounds.ClosestPoint(eye), eye) > 30f) continue;
                    list.Add(r);
                }
            float floorY = eye.y - 1.6f;
            float Order(Renderer r)
            {
                var b = r.bounds;
                bool floor = b.max.y < floorY + 0.15f && b.size.y < 0.6f;
                float d = Vector3.Distance(b.ClosestPoint(eye), eye);
                return (floor ? 100f : 0f) - b.center.y * 2f + d * 0.4f + Random.Range(0f, 6f);
            }
            var keyed = new List<(float k, Renderer r)>();
            foreach (var r in list) keyed.Add((Order(r), r));
            keyed.Sort((a, b) => a.k.CompareTo(b.k));
            list.Clear();
            foreach (var (k, r) in keyed) list.Add(r);
            return list;
        }

        void BreakOff(Renderer r, Vector3 eye)
        {
            if (r == null || !r.enabled) return;
            var b = r.bounds;
            r.enabled = false;
            if (chunks.Count > WebPlatform.Count(140, 50)) return;
            var mat = r.sharedMaterial;
            int pieces = Mathf.Clamp(Mathf.RoundToInt(b.size.magnitude), 1, WebPlatform.Active ? 2 : 3);
            for (int i = 0; i < pieces; i++)
            {
                Vector3 size = new Vector3(Mathf.Clamp(b.size.x * Random.Range(0.3f, 0.7f), 0.12f, 1.4f),
                                           Mathf.Clamp(b.size.y * Random.Range(0.3f, 0.7f), 0.12f, 1.4f),
                                           Mathf.Clamp(b.size.z * Random.Range(0.3f, 0.7f), 0.12f, 1.4f));
                Vector3 at = new Vector3(Random.Range(b.min.x, b.max.x), Random.Range(b.min.y, b.max.y), Random.Range(b.min.z, b.max.z));
                var go = FxKit.Box("Chunk", null, at, size, mat, false, Random.rotation);
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                Vector3 away = at - eye; away.y = 0f;
                Vector3 v = away.normalized * Random.Range(0.5f, 3f) + Vector3.up * Random.Range(-0.5f, 2f);
                chunks.Add((go.transform, v, Random.insideUnitSphere * Random.Range(40f, 240f), Time.time + Random.Range(2.5f, 4f)));
            }
        }

        void MoveChunks()
        {
            for (int i = chunks.Count - 1; i >= 0; i--)
            {
                var c = chunks[i];
                if (c.t == null) { chunks.RemoveAt(i); continue; }
                c.v += Vector3.down * 7f * Time.deltaTime;
                c.t.position += c.v * Time.deltaTime;
                c.t.Rotate(c.spin * Time.deltaTime, Space.World);
                if (Time.time > c.die) { Destroy(c.t.gameObject); chunks.RemoveAt(i); continue; }
                chunks[i] = c;
            }
        }

        // ------------------------------------------------------------------ overlays

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.depth = 8;
            float w = Screen.width, h = Screen.height;
            // Glitches: torn bands of colour across the screen.
            int bands = Mathf.RoundToInt(glitch * 7f);
            for (int i = 0; i < bands; i++)
            {
                if (Random.value > 0.35f) continue;
                float y = Random.value * h, bh = Random.Range(2f, 26f) * (h / 720f);
                var c = Random.value < 0.5f ? new Color(0.4f, 1f, 1f, 0.18f) : Random.value < 0.5f ? new Color(1f, 0.25f, 0.6f, 0.14f) : new Color(1f, 1f, 1f, 0.2f);
                GUI.DrawTexture(new Rect(Random.Range(-40f, 40f), y, w + 80f, bh), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, 0f);
            }
            if (white > 0.001f)
                GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, white), 0f, 0f);
        }
    }
}
