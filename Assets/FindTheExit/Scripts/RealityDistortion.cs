using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FindTheExit
{
    /// <summary>
    /// Once you have the Master Key, the loop starts to come apart. Every time round it gets worse: the picture
    /// bends and smears, colours drain and shift, lights sicken and stutter, and things in the office tilt, float
    /// and twist out of place. After <see cref="LoopsUntilWhiteDoor"/> loops the EXIT door is a plain white door,
    /// and the Master Key opens it: through it is the <see cref="FinalRoom"/>.
    /// Added next to <see cref="MasterKeyEvent"/> automatically.
    /// </summary>
    public class RealityDistortion : MonoBehaviour
    {
        public const int LoopsUntilWhiteDoor = 3;

        /// <summary>-1 before you have the key, then 0, 1, 2... loops since you took it (up to the white door).</summary>
        public static int Stage => !MasterKeyEvent.KeyTaken ? -1 : Mathf.Clamp(LevelLoop.LoopCount - MasterKeyEvent.LoopTaken, 0, LoopsUntilWhiteDoor);
        public static bool WhiteDoorReady => Stage >= LoopsUntilWhiteDoor;

        public static RealityDistortion Instance { get; private set; }
        /// <summary>Turned off while you're in the final room (it has its own look).</summary>
        public static bool Suspended;
        /// <summary>0..1: forced strength (the Reality Essence breaking his control); overrides everything else.</summary>
        public static float Force;
        /// <summary>The Interloper is holding reality steady: no distortion on screen or in the office.</summary>
        static bool Calm => RealityEssenceQuest.Stabilizing && Force <= 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Instance = null; Suspended = false; Force = 0f; }

        Volume volume;
        LensDistortion lens;
        ChromaticAberration chroma;
        FilmGrain grain;
        ColorAdjustments color;
        Vignette vignette;
        float shown;   // the strength on screen, easing towards the stage

        class Bent
        {
            public Transform t;
            public Vector3 pos;
            public Quaternion rot;
            public Vector3 scale;
            public Vector3 tilt;     // degrees
            public float lift;       // metres
            public float spin;       // degrees a second (round the vertical)
            public Vector3 squash;
            public float phase;
            public int fromStage;
        }
        readonly List<Bent> bent = new List<Bent>();
        readonly List<(Light l, Color c, float i, float seed, int fromStage)> sick = new List<(Light, Color, float, float, int)>();
        bool gathered;
        int appliedStage = -1;
        bool doorWhite;
        Material whitePaint;
        Light doorLight;
        FirstPersonController fpc;
        bool opening;

        void Awake() => Instance = this;

        void Start()
        {
            fpc = FindObjectOfType<FirstPersonController>();
            volume = FxKit.MakeVolume("Distortion Volume", 50, out var profile);
            volume.transform.SetParent(transform, false);
            lens = profile.Add<LensDistortion>(true);
            chroma = profile.Add<ChromaticAberration>(true);
            grain = profile.Add<FilmGrain>(true);
            color = profile.Add<ColorAdjustments>(true);
            vignette = profile.Add<Vignette>(true);
            grain.type.Override(FilmGrainLookup.Medium3);
            volume.weight = 0f;
            ExitDoor.Intercept = OnExitDoor;
        }

        void OnDestroy()
        {
            if (ExitDoor.Intercept == OnExitDoor) ExitDoor.Intercept = null;
        }

        void Update()
        {
            int stage = Stage;
            if (stage >= 0 && Camera.main != null) FxKit.PostFx(Camera.main);
            if (stage != appliedStage && stage >= 0) Apply(stage);

            // How strong it is on screen (0 = nothing, 1 = the last loop), easing in.
            float target = Force > 0f ? Force : Suspended || stage < 0 || Calm ? 0f : Mathf.Lerp(0.15f, 1f, stage / (float)LoopsUntilWhiteDoor);
            shown = Mathf.MoveTowards(shown, target, Time.deltaTime * (Force > 0f ? 1.5f : Calm ? 0.5f : 0.12f));
            volume.weight = (Suspended && Force <= 0f) || shown <= 0.001f ? 0f : 1f;
            // While the Essence is out, The Interloper is still holding the air together: barely anything on screen.
            ScreenFx((RealityEssenceQuest.Unravelling ? shown * 0.25f : shown) * WebPlatform.ScreenFx, Time.time);
            World(stage, Time.time);
        }

        void ScreenFx(float k, float t)
        {
            // Breathing, with the odd lurch.
            float breathe = Mathf.Sin(t * 0.9f) * 0.5f + Mathf.Sin(t * 0.37f + 1.3f) * 0.5f;
            float lurch = Mathf.PerlinNoise(t * 0.7f, 3.1f) > 0.78f ? Mathf.Sin(t * 23f) * 0.25f * k : 0f;
            float li = -0.5f * k + breathe * 0.18f * k + lurch;
            lens.intensity.Override(Mathf.Clamp(li, -0.75f, 0.75f));
            lens.scale.Override(1f + Mathf.Abs(li) * 0.35f);
            lens.xMultiplier.Override(1f);
            lens.yMultiplier.Override(0.7f + 0.3f * Mathf.Sin(t * 0.5f));
            chroma.intensity.Override(Mathf.Clamp01(k + lurch));
            grain.intensity.Override(0.75f * k);
            color.saturation.Override(-60f * k);
            color.hueShift.Override(Mathf.Sin(t * 0.21f) * 35f * k * k);
            color.contrast.Override(15f * k);
            color.postExposure.Override(-0.35f * k);
            vignette.intensity.Override(0.5f * k);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(new Color(0.05f, 0f, 0f));
        }

        // ------------------------------------------------------------------ the office coming apart

        void Gather()
        {
            gathered = true;
            var loop = FindObjectOfType<LevelLoop>();
            var roots = new List<Transform>();
            if (loop != null && loop.level != null) roots.Add(loop.level);
            foreach (var c in FindObjectsOfType<LevelLoopCopy>()) roots.Add(c.transform);

            var candidates = new List<Transform>();
            var seen = new HashSet<Transform>();
            // The Interloper's desk: he keeps that one steady.
            var helpers = new List<Vector3>();
            foreach (var h in FindObjectsOfType<HelperComputer>()) helpers.Add(h.transform.position);
            foreach (var root in roots)
            {
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                {
                    if (r.isPartOfStaticBatch || !r.enabled) continue;
                    var b = r.bounds;
                    float big = Mathf.Max(b.size.x, b.size.y, b.size.z);
                    if (big > 2.2f || big < 0.08f) continue;
                    if (Busy(r.transform)) continue;
                    bool nearHim = false;
                    foreach (var hp in helpers) if (Vector3.Distance(b.center, hp) < 3f) nearHim = true;
                    if (nearHim) continue;
                    if (seen.Add(r.transform)) candidates.Add(r.transform);
                }
                foreach (var l in root.GetComponentsInChildren<Light>())
                {
                    if (l.type == LightType.Directional || InSupervisorsOffice(l.transform)) continue;
                    sick.Add((l, l.color, l.intensity, Random.value * 50f, 1 + Random.Range(0, LoopsUntilWhiteDoor)));
                }
            }
            // Shuffle, and cap it so it stays cheap.
            for (int i = candidates.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (candidates[i], candidates[j]) = (candidates[j], candidates[i]); }
            int count = Mathf.Min(candidates.Count, 320);
            for (int i = 0; i < count; i++)
            {
                var t = candidates[i];
                // Spread over the stages: a few go wrong after the first loop, more after each one.
                float f = i / (float)Mathf.Max(1, count);
                int from = f < 0.2f ? 1 : f < 0.5f ? 2 : 3;
                bent.Add(new Bent
                {
                    t = t, pos = t.localPosition, rot = t.localRotation, scale = t.localScale,
                    tilt = new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-1f, 1f)),
                    lift = Random.value < 0.35f ? Random.Range(0.15f, 0.7f) : 0f,
                    spin = Random.value < 0.12f ? Random.Range(-25f, 25f) : 0f,
                    squash = new Vector3(Random.Range(0.8f, 1.25f), Random.Range(0.75f, 1.3f), Random.Range(0.8f, 1.25f)),
                    phase = Random.value * 10f,
                    fromStage = from
                });
            }
        }

        /// <summary>Doors, keypads, things you pick up or use: leave those alone.</summary>
        static bool Busy(Transform t)
        {
            foreach (var mb in t.GetComponentsInParent<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                if (mb is LevelLoopCopy || mb is LevelLoop) continue;
                if (mb.GetType().Namespace == "FindTheExit") return true;
            }
            return t.GetComponentInParent<FirstPersonController>() != null;
        }

        static bool InSupervisorsOffice(Transform t)
        {
            for (var p = t; p != null; p = p.parent) if (p.name == "Supervisor's Office") return true;
            return false;
        }

        void Apply(int stage)
        {
            appliedStage = stage;
            if (!gathered && stage >= 1) Gather();
            if (stage >= LoopsUntilWhiteDoor) MakeDoorWhite();
        }

        bool calmed;

        /// <summary>Everything back where it was (The Interloper is holding it steady).</summary>
        void RestoreWorld()
        {
            calmed = true;
            foreach (var b in bent)
                if (b.t != null) { b.t.localPosition = b.pos; b.t.localRotation = b.rot; b.t.localScale = b.scale; }
            foreach (var (l, c, i, seed, from) in sick)
                if (l != null) { l.color = c; l.intensity = i; }
        }

        void World(int stage, float t)
        {
            if (Calm) { if (!calmed) RestoreWorld(); return; }
            calmed = false;
            // Forced (the Reality Essence pulling it apart): the whole office at once, as bad as it gets.
            if (Force > 0f)
            {
                if (!gathered) Gather();
                stage = RealityEssenceQuest.Unravelling ? 2 : LoopsUntilWhiteDoor;   // bent, but not wrecked, while he holds it
            }
            if (stage < 1 || Suspended) return;
            foreach (var b in bent)
            {
                if (b.t == null || b.fromStage > stage) continue;
                float k = Mathf.Clamp01((stage - b.fromStage + 1) / 2f);   // grows over the loops after it starts
                float wob = Mathf.Sin(t * 0.8f + b.phase);
                var tilt = b.tilt * (12f + 28f * k) + new Vector3(wob, 0f, -wob) * 3f * k;
                b.t.localRotation = b.rot * Quaternion.Euler(tilt) * Quaternion.Euler(0f, b.spin * t * k, 0f);
                float lift = b.lift * k * (0.8f + 0.2f * Mathf.Sin(t * 1.1f + b.phase));
                b.t.localPosition = b.pos + (b.t.parent != null ? b.t.parent.InverseTransformVector(Vector3.up * lift) : Vector3.up * lift);
                b.t.localScale = Vector3.Scale(b.scale, Vector3.Lerp(Vector3.one, b.squash, k));
            }
            // Sick lights: a greenish tint and a stutter, more of them each loop.
            var sickly = new Color(0.65f, 1f, 0.6f);
            foreach (var (l, c, i, seed, from) in sick)
            {
                if (l == null || from > stage) continue;
                l.color = Color.Lerp(c, sickly, 0.25f + 0.2f * stage);
                bool off = Mathf.PerlinNoise(seed, t * (1.5f + stage)) > 0.68f;
                l.intensity = off ? i * 0.08f : i * (0.85f + 0.15f * Mathf.PerlinNoise(seed + 3f, t * 9f));
            }
        }

        // ------------------------------------------------------------------ the white door

        void MakeDoorWhite()
        {
            if (doorWhite) return;
            doorWhite = true;
            whitePaint = FxKit.Mat(new Color(0.93f, 0.93f, 0.91f), 0.35f, new Color(0.05f, 0.05f, 0.05f));
            foreach (var door in FindObjectsOfType<ExitDoor>())
            {
                foreach (var r in door.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = whitePaint;
                    r.sharedMaterials = mats;
                }
                if (door.IsCopy) continue;
                // A cold, clean light falling on it.
                var go = new GameObject("White Door Light");
                go.transform.position = door.ClosedCenter + Vector3.up * 1.4f - door.ClosedForward * 0.8f * Side(door);
                doorLight = go.AddComponent<Light>();
                doorLight.type = LightType.Point;
                doorLight.range = 4f;
                doorLight.intensity = 1.6f;
                doorLight.color = new Color(0.85f, 0.92f, 1f);
            }
        }

        /// <summary>+1 if the level (where you come from) is in front of the door's forward, else -1.</summary>
        float Side(ExitDoor door)
        {
            if (fpc == null) return 1f;
            var loop = FindObjectOfType<LevelLoop>();
            Vector3 inside = loop != null && loop.entrance != null ? loop.entrance.position : fpc.transform.position;
            return Vector3.Dot(inside - door.ClosedCenter, -door.ClosedForward) > 0f ? 1f : -1f;
        }

        bool OnExitDoor(ExitDoor door)
        {
            if (!WhiteDoorReady || opening) return opening;
            var inv = Inventory.Instance;
            if (inv != null && inv.Has(MasterKeyEvent.KeyId))
            {
                StartCoroutine(OpenWhiteDoor(door));
                return true;
            }
            Dialogue.Say(RealityEssenceQuest.KeyShattered ? "A plain white door. It's locked... and the Master Key is gone."
                : Inventory.IsTaken(MasterKeyEvent.KeyId)
                ? "A plain white door. It's locked. The Master Key should fit... I need to be holding it."
                : "A plain white door. It's locked.");
            return true;
        }

        IEnumerator OpenWhiteDoor(ExitDoor door)
        {
            opening = true;
            FirstPersonController.InputBlocked = true;
            GameAudio.Door(door.transform, GameAudio.DoorSound.Unlock);
            yield return new WaitForSeconds(0.9f);
            GameAudio.Door(door.transform, GameAudio.DoorSound.Open);
            // Light pours through as it opens.
            var cam = Camera.main;
            float side = cam != null && Vector3.Dot(cam.transform.position - door.ClosedCenter, door.ClosedForward) < 0f ? 1f : -1f;
            Quaternion closed = door.transform.localRotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.6f)
            {
                door.transform.localRotation = closed * Quaternion.Euler(0f, -40f * side * Mathf.SmoothStep(0f, 1f, t), 0f);
                if (doorLight != null) doorLight.intensity = Mathf.Lerp(1.6f, 14f, t);
                FinalRoom.WhiteOut = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 1f, t));
                yield return null;
            }
            FinalRoom.WhiteOut = 1f;
            yield return new WaitForSeconds(0.6f);
            door.transform.localRotation = closed;
            FinalRoom.Enter();
            opening = false;
        }
    }
}
