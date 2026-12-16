using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FindTheExit
{
    /// <summary>
    /// The final escape room, through the white door: a huge, empty concrete hall, nothing like the office.
    /// Cold light, fog, and one ordinary white exit door at the far end.
    /// Built at runtime far below the level (like the main menu's set), so nothing in the scene needs setting up.
    ///
    /// The door decides the ending: without the Reality Essence it's <see cref="FalseExitEnding"/>; with it, it
    /// raises <see cref="OpenedWithEssence"/> for the other endings to pick up.
    /// </summary>
    public class FinalRoom : MonoBehaviour
    {
        /// <summary>The item id of the Reality Essence (the false exit isn't triggered if you're carrying it).</summary>
        public const string EssenceId = "reality_essence";

        /// <summary>You've got the Reality Essence (holding it, or picked it up at some point).</summary>
        public static bool HasRealityEssence =>
            Inventory.IsTaken(EssenceId) || (Inventory.Instance != null && Inventory.Instance.Has(EssenceId));

        /// <summary>Raised when you open the final door WITH the Reality Essence (hook another ending onto this).</summary>
        public static event System.Action<FinalRoom> OpenedWithEssence;

        public static FinalRoom Instance { get; private set; }
        public static bool Active => Instance != null;
        /// <summary>0..1: the screen washed out to white (the white door opening, arriving here).</summary>
        public static float WhiteOut;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; WhiteOut = 0f; OpenedWithEssence = null; Freedom = false; }

        /// <summary>
        /// The freedom version: reached by breaking the Supervisor's control with the Reality Essence. Clean, bright
        /// and white, and the door at the end really opens (onto the world outside).
        /// </summary>
        public static bool Freedom { get; private set; }

        public static readonly Vector3 Origin = new Vector3(0f, -1500f, 0f);
        public const float Width = 16f, Length = 48f, Height = 11f;

        public Transform Door { get; private set; }       // the panel (it breaks)
        public Transform DoorHandle { get; private set; }
        public Vector3 DoorFront { get; private set; }    // a point on the floor just in front of it
        public Light DoorLight { get; private set; }
        public Transform Root { get; private set; }
        /// <summary>The stretch of floor in front of the door (it gives way under you).</summary>
        public Transform BreakFloor { get; private set; }
        public const float BreakLength = 10f;

        FirstPersonController fpc;
        Camera cam;
        Texture2D keyIcon;
        float promptPop;
        bool lookedAt, used;
        AudioSource drone, air;
        Volume look;

        /// <summary>Through the white door: builds the room and puts you at the near end.</summary>
        public static void Enter() => Enter(false);

        public static void Enter(bool freedom)
        {
            if (Instance != null) return;
            Freedom = freedom;
            Instance = new GameObject("Final Room").AddComponent<FinalRoom>();
        }

        /// <summary>The world beyond the door (freedom version only), and the sun that comes in when it opens.</summary>
        public Transform Outside { get; private set; }
        public Light Sun { get; private set; }
        float doorLightBase = 9f;

        /// <summary>The freedom version's plain white surfaces, in place of the concrete.</summary>
        static Material White(Material concrete, float shade) => Freedom ? FxKit.Mat(new Color(shade, shade, shade * 0.985f), 0.2f) : concrete;

        void Awake()
        {
            fpc = FindObjectOfType<FirstPersonController>();
            keyIcon = Resources.Load<Texture2D>("UI/KeyE");
            Build();
        }

        void Start() => StartCoroutine(Arrive());

        IEnumerator Arrive()
        {
            // The office is behind you now: its sounds, its talk, its distortion.
            GameAudio.Silenced = true;
            Dialogue.otherDialogueOn = false;
            RealityDistortion.Suspended = true;
            foreach (var l in FindObjectsOfType<Light>())
                if (l.type == LightType.Directional && !l.transform.IsChildOf(transform)) l.enabled = false;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = Freedom ? 0.012f : 0.045f;
            RenderSettings.fogColor = Freedom ? new Color(0.96f, 0.96f, 0.95f) : new Color(0.035f, 0.038f, 0.045f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Freedom ? new Color(0.78f, 0.78f, 0.8f) : new Color(0.035f, 0.037f, 0.045f);
            RenderSettings.ambientIntensity = 1f;

            // You at the near end, facing the far door.
            var controller = fpc.GetComponent<CharacterController>();
            controller.enabled = false;
            Vector3 spot = Origin + new Vector3(0f, controller.height * 0.5f - controller.center.y + 0.05f, -Length * 0.5f + 3f);
            fpc.transform.SetPositionAndRotation(spot, Quaternion.LookRotation(Vector3.forward));
            controller.enabled = true;
            Physics.SyncTransforms();
            fpc.ResetLook();
            cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = RenderSettings.fogColor;
                FxKit.PostFx(cam);
            }

            // Its own sound: a low drone and the hollow air of a big room.
            var a = GameAudio.I;
            // (The freedom version: just a soft, high hum of quiet air; no drone.)
            drone = FxKit.Source(gameObject, Freedom ? FxKit.Hum() : (a != null ? a.horrorDrone : null), 0f, true, GameAudio.Channel.Ambience);
            drone.pitch = Freedom ? 2f : 0.8f;
            air = FxKit.Source(gameObject, a != null ? a.ventilation : null, 0f, true, GameAudio.Channel.Ambience);
            air.pitch = Freedom ? 0.7f : 0.45f;

            for (float t = 0f; t < 1f; t += Time.deltaTime / 2.5f)
            {
                WhiteOut = 1f - Mathf.SmoothStep(0f, 1f, t);
                drone.volume = (Freedom ? 0.06f : 0.32f) * t;
                air.volume = (Freedom ? 0.08f : 0.16f) * t;
                yield return null;
            }
            WhiteOut = 0f;
            FirstPersonController.InputBlocked = false;
            if (Freedom) { StartCoroutine(Desperate()); yield break; }
            yield return new WaitForSeconds(1.2f);
            Dialogue.TriggerSay(new[] { "Where... is this?", "There's a door at the end." }, "YOU", false);
        }

        /// <summary>
        /// Freedom version: he's here, halfway down the hall, a dark shape in all that white, flickering in and out.
        /// For once he isn't in control, and he knows it. He's gone before you reach him.
        /// </summary>
        IEnumerator Desperate()
        {
            Dialogue.NoSkip = false;
            var him = SupervisorFigure.Spawn(Origin + new Vector3(2.6f, 0f, -6f), Vector3.back + Vector3.left * 0.4f);
            if (him != null) { him.Play("Idle", 0f); him.lookAt = Camera.main != null ? Camera.main.transform : null; }
            yield return new WaitForSeconds(1.5f);
            string[] lines = { "Please... you don't understand.", "Out there... I can't... you'll be-", "Don't leave." };
            float flicker = 0f;
            int next = 0;
            float lineAt = Time.time;
            while (him != null)
            {
                // He flickers, like he can't quite hold himself together here.
                flicker -= Time.deltaTime;
                if (flicker <= 0f)
                {
                    bool show = !him.gameObject.activeSelf || Random.value < 0.75f;
                    him.gameObject.SetActive(show);
                    flicker = show ? Random.Range(0.3f, 1.4f) : Random.Range(0.04f, 0.15f);
                }
                if (next < lines.Length && !Dialogue.IsOpen && Time.time >= lineAt)
                {
                    Dialogue.TriggerSay(new[] { lines[next] }, Dialogue.EntityName, true);
                    next++;
                    lineAt = Time.time + 1.2f;
                }
                bool close = fpc != null && Vector3.Distance(fpc.transform.position, him.transform.position) < 5f;
                if (close || (next >= lines.Length && !Dialogue.IsOpen && Time.time > lineAt + 4f))
                {
                    him.gameObject.SetActive(true);
                    GameAudio.Static(him.HeadPosition, 0.5f, 0.6f);
                    yield return new WaitForSeconds(0.08f);
                    Destroy(him.gameObject);
                    break;
                }
                yield return null;
            }
            while (next < lines.Length)
            {
                if (!Dialogue.IsOpen) { Dialogue.TriggerSay(new[] { lines[next] }, Dialogue.EntityName, true); next++; }
                yield return null;
            }
        }

        // ------------------------------------------------------------------ building it

        void Build()
        {
            Root = transform;
            transform.position = Origin;
            Color concrete = new Color(0.42f, 0.42f, 0.44f);
            var floorMat = FxKit.Surface("Maint_Floor", new Color(0.55f, 0.55f, 0.57f), new Vector2(Width / 3f, Length / 3f), concrete * 0.8f);
            var wallMat = FxKit.Surface("Maint_Wall", new Color(0.5f, 0.5f, 0.52f), new Vector2(Length / 4f, Height / 4f), concrete);
            var endMat = FxKit.Surface("Maint_Wall", new Color(0.5f, 0.5f, 0.52f), new Vector2(Width / 4f, Height / 4f), concrete);
            var ceilMat = FxKit.Surface("Maint_Floor", new Color(0.3f, 0.3f, 0.32f), new Vector2(Width / 4f, Length / 4f), concrete * 0.5f);
            var pillarMat = FxKit.Surface("Maint_Wall", new Color(0.45f, 0.45f, 0.47f), new Vector2(1f, Height / 3f), concrete * 0.9f);

            floorMat = White(floorMat, 0.9f); wallMat = White(wallMat, 0.95f); endMat = White(endMat, 0.95f);
            ceilMat = White(ceilMat, 0.97f); pillarMat = White(pillarMat, 0.93f);
            float hw = Width * 0.5f, hl = Length * 0.5f, t = 0.5f;
            Vector3 o = Origin;
            // The floor: the last stretch before the door is its own piece (it breaks away in the ending).
            float endLen = BreakLength;
            FxKit.Box("Floor", transform, o + new Vector3(0f, -t * 0.5f, -endLen * 0.5f - t * 0.5f), new Vector3(Width + 2 * t, t, Length + t - endLen), floorMat);
            var endFloorMat = White(FxKit.Surface("Maint_Floor", new Color(0.55f, 0.55f, 0.57f), new Vector2(Width / 3f, endLen / 3f), concrete * 0.8f), 0.9f);
            BreakFloor = FxKit.Box("Floor (end)", transform, o + new Vector3(0f, -t * 0.5f, hl - endLen * 0.5f + t * 0.5f), new Vector3(Width + 2 * t, t, endLen + t), endFloorMat).transform;
            FxKit.Box("Ceiling", transform, o + new Vector3(0f, Height + t * 0.5f, 0f), new Vector3(Width + 2 * t, t, Length + 2 * t), ceilMat);
            FxKit.Box("Wall L", transform, o + new Vector3(-hw - t * 0.5f, Height * 0.5f, 0f), new Vector3(t, Height, Length), wallMat);
            FxKit.Box("Wall R", transform, o + new Vector3(hw + t * 0.5f, Height * 0.5f, 0f), new Vector3(t, Height, Length), wallMat);
            FxKit.Box("Wall Near", transform, o + new Vector3(0f, Height * 0.5f, -hl - t * 0.5f), new Vector3(Width, Height, t), endMat);

            // Far wall, with the doorway cut in it.
            float doorW = 1.0f, doorH = 2.15f;
            float farZ = hl + t * 0.5f;
            float side = (Width - doorW) * 0.5f;
            var endMat2 = White(FxKit.Surface("Maint_Wall", new Color(0.5f, 0.5f, 0.52f), new Vector2(side / 4f, Height / 4f), concrete), 0.95f);
            FxKit.Box("Wall Far L", transform, o + new Vector3(-(doorW + side) * 0.5f, Height * 0.5f, farZ), new Vector3(side, Height, t), endMat2);
            FxKit.Box("Wall Far R", transform, o + new Vector3((doorW + side) * 0.5f, Height * 0.5f, farZ), new Vector3(side, Height, t), endMat2);
            FxKit.Box("Wall Far Top", transform, o + new Vector3(0f, (Height + doorH) * 0.5f, farZ), new Vector3(doorW, Height - doorH, t), endMat2);
            // Behind the door: just black (you never see it; the door shatters into nothing).
            if (Freedom) BuildOutside(o, farZ);
            else FxKit.Box("Behind Door", transform, o + new Vector3(0f, doorH * 0.5f, farZ + 0.6f), new Vector3(doorW + 0.4f, doorH + 0.2f, 0.1f), FxKit.Mat(Color.black, 0f));

            // Square pillars down both sides, for rhythm and long shadows.
            for (int i = 0; i < 7; i++)
            {
                float z = -hl + 6f + i * 6f;
                foreach (float x in new[] { -hw + 2.2f, hw - 2.2f })
                    FxKit.Box("Pillar", transform, o + new Vector3(x, Height * 0.5f, z), new Vector3(1.1f, Height, 1.1f), pillarMat);
            }

            // The door: frame, plain white panel, a handle.
            var frameMat = FxKit.Mat(new Color(0.8f, 0.8f, 0.78f), 0.3f);
            Vector3 dc = o + new Vector3(0f, doorH * 0.5f, hl);
            FxKit.Box("Door Frame L", transform, dc + new Vector3(-doorW * 0.5f - 0.04f, 0f, 0f), new Vector3(0.08f, doorH + 0.08f, 0.22f), frameMat);
            FxKit.Box("Door Frame R", transform, dc + new Vector3(doorW * 0.5f + 0.04f, 0f, 0f), new Vector3(0.08f, doorH + 0.08f, 0.22f), frameMat);
            FxKit.Box("Door Frame Top", transform, dc + new Vector3(0f, doorH * 0.5f + 0.04f, 0f), new Vector3(doorW + 0.16f, 0.08f, 0.22f), frameMat);
            var panel = FxKit.Box("White Door", transform, dc, new Vector3(doorW - 0.02f, doorH - 0.02f, 0.05f), FxKit.Mat(new Color(0.93f, 0.93f, 0.91f), 0.35f));
            Door = panel.transform;
            var handleMat = FxKit.Mat(new Color(0.6f, 0.6f, 0.62f), 0.8f);
            var handle = FxKit.Box("Handle", transform, dc + new Vector3(doorW * 0.36f, -0.08f, -0.06f), new Vector3(0.12f, 0.025f, 0.025f), handleMat, false);
            handle.transform.SetParent(Door, true);   // (keeps its size: the panel is scaled)
            DoorHandle = handle.transform;
            DoorFront = o + new Vector3(0f, 0f, hl - 1.5f);

            // Light: one cold lamp over the door, the rest of the hall barely lit.
            DoorLight = AddLight("Door Light", o + new Vector3(0f, 4.2f, hl - 1.6f), LightType.Spot, new Color(0.85f, 0.9f, 1f), 9f, 9f, LightShadows.Soft);
            if (Freedom) { doorLightBase = 6f; DoorLight.color = Color.white; }
            DoorLight.spotAngle = 70f;
            DoorLight.innerSpotAngle = 25f;
            DoorLight.transform.rotation = Quaternion.LookRotation(dc - DoorLight.transform.position);
            for (int i = 0; i < 4; i++)
                AddLight("Hall Light", o + new Vector3(0f, Height - 0.8f, -hl + 6f + i * 10f), LightType.Spot,
                         Freedom ? Color.white : new Color(0.7f, 0.76f, 0.85f), Freedom ? 6f : 3.2f, Height + 3f, i == 1 ? LightShadows.Soft : LightShadows.None).spotAngle = Freedom ? 110f : 75f;
            // A dim fill so the floor isn't pitch black between the pools.
            AddLight("Fill", o + new Vector3(0f, 5f, -hl + 4f), LightType.Point, Freedom ? Color.white : new Color(0.5f, 0.55f, 0.65f), Freedom ? 2.5f : 0.6f, Freedom ? 40f : 20f, LightShadows.None);

            // A grey post-process look: drained, a little grain, dark edges.
            look = FxKit.MakeVolume("Final Room Look", 40, out var profile);
            look.transform.SetParent(transform, false);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.saturation.Override(Freedom ? -10f : -55f);
            ca.contrast.Override(Freedom ? -5f : 12f);
            ca.colorFilter.Override(Freedom ? Color.white : new Color(0.9f, 0.95f, 1f));
            if (Freedom) ca.postExposure.Override(0.25f);
            var vg = profile.Add<Vignette>(true);
            vg.intensity.Override(Freedom ? 0.15f : 0.42f);
            vg.smoothness.Override(0.55f);
            var fg = profile.Add<FilmGrain>(true);
            fg.intensity.Override(Freedom ? 0.05f : 0.3f);
        }

        /// <summary>Beyond the door (freedom version): open ground, far hills, trees, sky. Unseen until it opens.</summary>
        void BuildOutside(Vector3 o, float farZ)
        {
            Outside = new GameObject("Outside").transform;
            Outside.SetParent(transform, false);
            var grass = FxKit.Mat(new Color(0.38f, 0.52f, 0.26f), 0.1f);
            var hill = FxKit.Mat(new Color(0.42f, 0.55f, 0.38f), 0.05f);
            var bark = FxKit.Mat(new Color(0.3f, 0.22f, 0.15f), 0.1f);
            var leaves = FxKit.Mat(new Color(0.25f, 0.42f, 0.2f), 0.1f);
            var path = FxKit.Mat(new Color(0.62f, 0.58f, 0.5f), 0.1f);
            float z0 = farZ + 0.3f;
            FxKit.Box("Ground", Outside, o + new Vector3(0f, -0.15f, z0 + 200f), new Vector3(500f, 0.3f, 400f), grass);
            FxKit.Box("Path", Outside, o + new Vector3(0f, 0.005f, z0 + 30f), new Vector3(1.4f, 0.02f, 60f), path, false);
            for (int i = 0; i < 7; i++)
            {
                var h = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(h.GetComponent<Collider>());
                h.name = "Hill";
                h.transform.SetParent(Outside, false);
                h.transform.position = o + new Vector3(-180f + i * 60f + Random.Range(-15f, 15f), -8f, z0 + 160f + Random.Range(0f, 60f));
                h.transform.localScale = new Vector3(Random.Range(70f, 110f), Random.Range(25f, 45f), Random.Range(60f, 90f));
                h.GetComponent<MeshRenderer>().sharedMaterial = hill;
            }
            if (!PlantNature(o, z0))
            {
                // (No nature pack found: simple trees.)
                for (int i = 0; i < 14; i++)
                {
                    float side = i % 2 == 0 ? -1f : 1f;
                    Vector3 at = o + new Vector3(side * Random.Range(6f, 40f), 0f, z0 + Random.Range(10f, 110f));
                    float s = Random.Range(0.8f, 1.4f);
                    var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Destroy(trunk.GetComponent<Collider>());
                    trunk.transform.SetParent(Outside, false);
                    trunk.transform.position = at + Vector3.up * 1.5f * s;
                    trunk.transform.localScale = new Vector3(0.35f, 1.5f, 0.35f) * s;
                    trunk.GetComponent<MeshRenderer>().sharedMaterial = bark;
                    var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(crown.GetComponent<Collider>());
                    crown.transform.SetParent(Outside, false);
                    crown.transform.position = at + Vector3.up * 3.8f * s;
                    crown.transform.localScale = new Vector3(3f, 3.4f, 3f) * s;
                    crown.GetComponent<MeshRenderer>().sharedMaterial = leaves;
                }
            }
            var sun = new GameObject("Sun");
            sun.transform.SetParent(Outside, false);
            sun.transform.rotation = Quaternion.Euler(25f, 200f, 0f);   // low, shining in through the doorway
            Sun = sun.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.color = new Color(1f, 0.92f, 0.78f);
            Sun.intensity = 1.4f;
            Sun.shadows = LightShadows.Soft;
            Sun.enabled = false;
        }

        /// <summary>
        /// The world outside, from the nature pack (Resources/NaturePack): trees framing a path, bushes and plants
        /// along it, rocks, a forest behind. False if the pack isn't there.
        /// </summary>
        bool PlantNature(Vector3 o, float z0)
        {
            var all = Resources.LoadAll<GameObject>("NaturePack");
            if (all == null || all.Length == 0) return false;
            var trees = new List<GameObject>(); var dead = new List<GameObject>(); var bushes = new List<GameObject>();
            var plants = new List<GameObject>(); var rocks = new List<GameObject>(); var bigRocks = new List<GameObject>(); var patches = new List<GameObject>();
            foreach (var g in all)
            {
                string n = g.name.ToLowerInvariant();
                if (n.StartsWith("tree")) trees.Add(g);
                else if (n.StartsWith("dry_trunk")) dead.Add(g);
                else if (n.StartsWith("bush")) bushes.Add(g);
                else if (n.StartsWith("plants")) plants.Add(g);
                else if (n.StartsWith("big_rock")) bigRocks.Add(g);
                else if (n.StartsWith("rock")) rocks.Add(g);
                else if (n.Contains("grass")) patches.Add(g);
            }
            if (trees.Count == 0) return false;
            var rng = new System.Random(2077);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            GameObject Pick(List<GameObject> l) => l[rng.Next(l.Count)];
            var fixedMats = new Dictionary<Material, Material>();

            void Plant(List<GameObject> from, Vector3 at, float height, bool shadows)
            {
                if (from.Count == 0) return;
                var go = Instantiate(Pick(from), Outside);
                go.transform.position = at;
                go.transform.rotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
                foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
                var rs = go.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) { Destroy(go); return; }
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                if (b.size.y > 0.001f) go.transform.localScale *= height / b.size.y;
                // Stand it on the ground.
                b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                go.transform.position += Vector3.up * (at.y - b.min.y - 0.02f);
                foreach (var r in rs)
                {
                    r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = Urp(mats[i], fixedMats);
                    r.sharedMaterials = mats;
                }
            }

            float ground = o.y;
            Vector3 P(float x, float z) => new Vector3(o.x + x, ground, z0 + z);
            bool OnPath(float x, float z) => Mathf.Abs(x) < 1.6f && z < 62f;

            // Trees framing the path, close in, then thicker woods further out.
            for (int i = 0; i < 26; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                Plant(trees, P(side * R(4f, 14f), R(6f, 70f)), R(6f, 10f), true);
            }
            for (int i = 0; i < WebPlatform.Count(70, 25); i++)
            {
                float x = R(-90f, 90f), z = R(25f, 150f);
                if (Mathf.Abs(x) < 10f) continue;
                Plant(rng.NextDouble() < 0.85 ? trees : (dead.Count > 0 ? dead : trees), P(x, z), R(7f, 13f), i % 3 == 0 && !WebPlatform.Active);
            }
            // Bushes and plants along the path.
            for (int i = 0; i < WebPlatform.Count(40, 20); i++)
            {
                float x = (i % 2 == 0 ? -1f : 1f) * R(1.8f, 7f), z = R(1.5f, 60f);
                Plant(bushes, P(x, z), R(0.7f, 1.6f), false);
            }
            for (int i = 0; i < WebPlatform.Count(160, 50); i++)
            {
                float x = R(-14f, 14f), z = R(0.8f, 55f);
                if (OnPath(x, z)) continue;
                Plant(plants, P(x, z), R(0.25f, 0.7f), false);
            }
            for (int i = 0; i < 16; i++)
            {
                float x = (rng.NextDouble() < 0.5 ? -1f : 1f) * R(2.2f, 16f), z = R(3f, 60f);
                Plant(rocks, P(x, z), R(0.3f, 1.1f), true);
            }
            for (int i = 0; i < 4 && bigRocks.Count > 0; i++) Plant(bigRocks, P((i % 2 == 0 ? -1f : 1f) * R(12f, 25f), R(20f, 60f)), R(2f, 3.5f), true);
            for (int i = 0; i < WebPlatform.Count(12, 5) && patches.Count > 0; i++)
            {
                float x = R(-12f, 12f), z = R(2f, 40f);
                if (OnPath(x, z)) continue;
                Plant(patches, P(x, z), R(0.15f, 0.4f), false);
            }
            return true;
        }

        /// <summary>The nature pack's materials are for the old pipeline (they'd show pink): a URP copy with the same texture.</summary>
        static Material Urp(Material m, Dictionary<Material, Material> done)
        {
            if (m == null) return null;
            if (m.shader != null && m.shader.name.StartsWith("Universal Render Pipeline")) return m;
            if (done.TryGetValue(m, out var u)) return u;
            u = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = m.name + " (URP)" };
            var tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            if (tex != null) u.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_Color")) u.SetColor("_BaseColor", m.GetColor("_Color"));
            u.SetFloat("_Smoothness", 0.15f);
            u.enableInstancing = true;
            done[m] = u;
            return u;
        }

        Light AddLight(string name, Vector3 at, LightType type, Color c, float intensity, float range, LightShadows shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = c;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows;
            return l;
        }

        // ------------------------------------------------------------------ the door

        void Update()
        {
            lookedAt = false;
            if (!used && !FirstPersonController.InputBlocked && !MainMenu.Showing && Door != null)
            {
                if (cam == null) cam = Camera.main;
                if (cam != null && Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, 2.4f, ~0, QueryTriggerInteraction.Ignore))
                    lookedAt = hit.collider.transform == Door || hit.collider.transform.IsChildOf(Door);
                if (lookedAt && Input.GetKeyDown(GameSettings.Interact) && !Dialogue.IsOpen)
                {
                    used = true;
                    if (HasRealityEssence)
                    {
                        if (OpenedWithEssence != null) OpenedWithEssence(this);
                        else { Debug.Log("[Find The Exit] Final door opened with the Reality Essence: no ending hooked up yet."); used = false; }
                    }
                    else FalseExitEnding.Play(this);
                }
            }
            promptPop = Mathf.MoveTowards(promptPop, lookedAt ? 1f : 0f, Time.deltaTime * 8f);

            // The lamp over the door hums and wavers, very slightly.
            if (DoorLight != null && !FalseExitEnding.Playing)
                DoorLight.intensity = doorLightBase * (0.94f + 0.06f * Mathf.PerlinNoise(Time.time * 2f, 0.5f));
        }

        /// <summary>The room's own sound fades out (the ending brings its own).</summary>
        public void FadeAmbience(float seconds) => StartCoroutine(FadeOut(seconds));

        IEnumerator FadeOut(float seconds)
        {
            float d = drone != null ? drone.volume : 0f, a = air != null ? air.volume : 0f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                if (drone != null) drone.volume = d * (1f - t);
                if (air != null) air.volume = a * (1f - t);
                yield return null;
            }
            if (drone != null) drone.Stop();
            if (air != null) air.Stop();
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (WhiteOut > 0.001f)
            {
                GUI.depth = -900;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                                new Color(1f, 1f, 1f, WhiteOut), 0f, 0f);
            }
            if (promptPop > 0.01f)
            {
                float s = Screen.height * 0.06f * (0.8f + 0.2f * promptPop);
                var r = new Rect((Screen.width - s) * 0.5f, Screen.height * 0.5f + Screen.height * 0.05f, s, s);
                var c = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, promptPop);
                GameSettings.DrawKeyPrompt(r, keyIcon);
                GUI.color = c;
            }
        }

        /// <summary>Draws the white-out even before the room exists (while the white door opens in the office).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void MakeOverlay()
        {
            if (FindObjectOfType<FirstPersonController>() == null) return;
            new GameObject("White Out").AddComponent<WhiteOutOverlay>();
        }

        class WhiteOutOverlay : MonoBehaviour
        {
            void OnGUI()
            {
                if (Instance != null || WhiteOut <= 0.001f || Event.current.type != EventType.Repaint) return;
                GUI.depth = -900;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                                new Color(1f, 1f, 1f, WhiteOut), 0f, 0f);
            }
        }
    }
}
