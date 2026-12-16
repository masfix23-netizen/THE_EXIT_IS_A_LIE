using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FindTheExit
{
    public enum GraphicsTier { Low, Medium, High }

    /// <summary>
    /// The Graphics setting (Low / Medium / High), remembered between sessions. Each one is a Quality level in
    /// Project Settings with its own URP asset:
    ///   Low    - "Low"  (URP-Low):    no shadows from lamps, short shadow distance, far small props not drawn.
    ///   Medium - "Medium" (URP-WebGL): the two nearest lamps cast shadows, longer distances.
    ///   High   - "High Fidelity":     everything as designed (soft shadows, SSAO, every prop at any distance).
    /// The browser version starts on Low; the Windows version starts on High (as it always looked).
    /// </summary>
    public static class GraphicsQuality
    {
        const string PrefKey = "Graphics.Quality";
        static readonly string[] LevelNames = { "Low", "Medium", "High Fidelity" };
        public static readonly string[] Labels = { "Low", "Medium", "High" };

        public static GraphicsTier Default => WebPlatform.Active ? GraphicsTier.Low : GraphicsTier.High;
        public static GraphicsTier Current { get; private set; } = GraphicsTier.High;

        /// <summary>Raised after the setting changes.</summary>
        public static event System.Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load()
        {
            Current = (GraphicsTier)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, (int)Default), 0, 2);
            ApplyLevel();
        }

        public static void Set(GraphicsTier tier)
        {
            if (tier == Current) return;
            Current = tier;
            PlayerPrefs.SetInt(PrefKey, (int)tier);
            PlayerPrefs.Save();
            ApplyLevel();
            Changed?.Invoke();
        }

        static void ApplyLevel()
        {
            int i = System.Array.IndexOf(QualitySettings.names, LevelNames[(int)Current]);
            if (i >= 0 && QualitySettings.GetQualityLevel() != i) QualitySettings.SetQualityLevel(i, true);
        }

        /// <summary>Beyond this, small props (a mug, a stapler) aren't drawn. 0 = always drawn.</summary>
        public static float SmallPropDistance => Current == GraphicsTier.Low ? 14f : Current == GraphicsTier.Medium ? 22f : 0f;
        /// <summary>Beyond this, mid-sized props (chairs, boxes, desks) aren't drawn. 0 = always drawn.</summary>
        public static float PropDistance => Current == GraphicsTier.Low ? 28f : Current == GraphicsTier.Medium ? 42f : 0f;
        /// <summary>How many lamps (point and spot lights) near you may cast shadows. -1 = as designed.</summary>
        public static int ShadowedLamps => Current == GraphicsTier.Low ? 0 : Current == GraphicsTier.Medium ? 2 : -1;
    }

    /// <summary>
    /// Keeps the frame rate up, by the Graphics setting. Made by itself when the scene loads.
    /// - Props that are far away and small aren't drawn (CullingGroup; it uses Renderer.forceRenderingOff, so it never
    ///   fights the game's own showing and hiding of things, which uses Renderer.enabled).
    /// - Occlusion culling (if it has been baked: The Exit Is A Lie > Bake Occlusion Culling) is used only inside the
    ///   office and switched off while walls are coming apart (the collapse, the fading, the endings).
    /// - Lamp shadows: on Medium only the nearest two lamps that want shadows keep them (hard); on Low none.
    /// - Realtime reflection probes render once instead of every frame (Low and Medium).
    /// </summary>
    public class RenderTuning : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindObjectOfType<RenderTuning>() != null) return;
            var go = new GameObject("Render Tuning");
            DontDestroyOnLoad(go);
            go.AddComponent<RenderTuning>();
        }

        // ------------------------------------------------------------------ far props

        CullingGroup group;
        Renderer[] props = new Renderer[0];
        bool[] small = new bool[0];
        BoundingSphere[] spheres = new BoundingSphere[0];
        int refreshAt;
        Camera groupCam;

        // ------------------------------------------------------------------ occlusion and lamps

        Bounds office;
        bool haveOffice;
        readonly List<Light> lamps = new List<Light>();
        readonly Dictionary<Light, LightShadows> designed = new Dictionary<Light, LightShadows>();
        readonly Dictionary<ReflectionProbe, ReflectionProbeRefreshMode> probes = new Dictionary<ReflectionProbe, ReflectionProbeRefreshMode>();
        float nextScan, nextSort;

        void Awake()
        {
            GraphicsQuality.Changed += OnChanged;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        void Start() => StartCoroutine(Setup());

        void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            StopAllCoroutines();
            StartCoroutine(Setup());
        }

        IEnumerator Setup()
        {
            yield return null;   // after every Start() of the scene (the loop copies and props are in place)
            designed.Clear();
            probes.Clear();
            OfficeBounds();
            BuildGroup();
            nextScan = 0f;
        }

        void OnDestroy()
        {
            GraphicsQuality.Changed -= OnChanged;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            DisposeGroup();
        }

        void OnChanged()
        {
            BuildGroup();
            nextScan = 0f;
            nextSort = 0f;
        }

        void OfficeBounds()
        {
            haveOffice = false;
            foreach (var r in FindObjectsOfType<MeshRenderer>())
            {
                if (!r.gameObject.isStatic) continue;
                if (!haveOffice) { office = r.bounds; haveOffice = true; }
                else office.Encapsulate(r.bounds);
            }
            if (haveOffice) office.Expand(2f);
        }

        static bool Moves(Renderer r)
        {
            var p = r.transform;
            return p.GetComponentInParent<Interactable>() != null || p.GetComponentInParent<Pickup>() != null ||
                   p.GetComponentInParent<Rigidbody>() != null || p.GetComponentInParent<Animator>() != null ||
                   p.GetComponentInParent<FirstPersonController>() != null || p.GetComponentInParent<Camera>() != null ||
                   p.GetComponentInParent<DoorLock>() != null || p.GetComponentInParent<KeyDoor>() != null ||
                   p.GetComponentInParent<LockedDoor>() != null || p.GetComponentInParent<SecretDoor>() != null ||
                   p.GetComponentInParent<ExitDoor>() != null;
        }

        static bool Glows(Renderer r)
        {
            foreach (var m in r.sharedMaterials)
                if (m != null && m.IsKeywordEnabled("_EMISSION")) return true;
            return false;
        }

        void BuildGroup()
        {
            DisposeGroup();
            float near = GraphicsQuality.SmallPropDistance, far = GraphicsQuality.PropDistance;
            if (far <= 0f) return;

            var list = new List<Renderer>();
            var isSmall = new List<bool>();
            foreach (var r in FindObjectsOfType<MeshRenderer>())
            {
                var size = r.bounds.size;
                float big = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                if (big > 2.5f || big <= 0f) continue;            // walls, floors, big furniture: always drawn
                if (Glows(r) || Moves(r)) continue;               // lamps (seen from afar), and things that move or get picked up
                list.Add(r);
                isSmall.Add(big < 0.7f);
            }
            props = list.ToArray();
            small = isSmall.ToArray();
            spheres = new BoundingSphere[props.Length];
            for (int i = 0; i < props.Length; i++) spheres[i] = new BoundingSphere(props[i].bounds.center, props[i].bounds.extents.magnitude);

            group = new CullingGroup();
            group.SetBoundingSpheres(spheres);
            group.SetBoundingSphereCount(props.Length);
            group.SetBoundingDistances(new[] { near, far });
            group.onStateChanged = OnState;
            groupCam = null;
            AimGroup();
            StartCoroutine(ApplyAll());
        }

        void DisposeGroup()
        {
            if (group != null) { group.onStateChanged = null; group.Dispose(); group = null; }
            foreach (var r in props) if (r != null) r.forceRenderingOff = false;
            props = new Renderer[0];
            small = new bool[0];
        }

        /// <summary>The group measures from whichever camera is showing (cutscenes have their own).</summary>
        void AimGroup()
        {
            if (group == null) return;
            var cam = Camera.main;
            if (cam == null || cam == groupCam) return;
            groupCam = cam;
            group.targetCamera = cam;
            group.SetDistanceReferencePoint(cam.transform);
        }

        IEnumerator ApplyAll()
        {
            yield return null;
            yield return null;
            var g = group;
            if (g == null) yield break;
            for (int i = 0; i < props.Length; i++) Apply(i, g.GetDistance(i));
        }

        void OnState(CullingGroupEvent e)
        {
            if (e.index < props.Length) Apply(e.index, e.currentDistance);
        }

        void Apply(int i, int band)
        {
            var r = props[i];
            if (r == null) return;
            r.forceRenderingOff = small[i] ? band >= 1 : band >= 2;
        }

        void Update()
        {
            float now = Time.unscaledTime;
            AimGroup();
            // Props can be nudged about (the loops, the distortion): keep their spheres where they are, a few each frame.
            if (group != null && props.Length > 0)
            {
                for (int n = 0; n < 300; n++)
                {
                    refreshAt = (refreshAt + 1) % props.Length;
                    var r = props[refreshAt];
                    if (r != null) spheres[refreshAt].position = r.bounds.center;
                }
            }

            Occlusion();
            if (now >= nextScan) { nextScan = now + 4f; ScanLamps(); }
            if (now >= nextSort) { nextSort = now + 0.4f; LampShadows(); }
        }

        void Occlusion()
        {
            var cam = Camera.main;
            if (cam == null) return;
            bool wallsChanging = RealityCollapse.Playing || FalseExitEnding.Playing || EndingCutscene.Playing ||
                                 RealityEssenceQuest.Unravelling || RealityEssenceQuest.InChamber;
            bool use = haveOffice && office.Contains(cam.transform.position) && !wallsChanging;
            if (cam.useOcclusionCulling != use) cam.useOcclusionCulling = use;
        }

        void ScanLamps()
        {
            lamps.Clear();
            bool cheap = GraphicsQuality.Current != GraphicsTier.High;
            foreach (var l in FindObjectsOfType<Light>())
            {
                if (!designed.ContainsKey(l)) designed[l] = l.shadows;
                if (designed[l] == LightShadows.None || l.type == LightType.Directional) continue;
                lamps.Add(l);
            }
            foreach (var p in FindObjectsOfType<ReflectionProbe>())
            {
                if (p.mode != ReflectionProbeMode.Realtime) continue;
                if (!probes.ContainsKey(p)) probes[p] = p.refreshMode;
                p.refreshMode = cheap && probes[p] == ReflectionProbeRefreshMode.EveryFrame ? ReflectionProbeRefreshMode.OnAwake : probes[p];
            }
            var gone = new List<Light>();
            foreach (var k in designed.Keys) if (k == null) gone.Add(k);
            foreach (var k in gone) designed.Remove(k);
        }

        void LampShadows()
        {
            int allowed = GraphicsQuality.ShadowedLamps;
            lamps.RemoveAll(l => l == null);
            if (allowed < 0)
            {
                foreach (var l in lamps) if (designed.TryGetValue(l, out var d)) l.shadows = d;
                return;
            }
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 at = cam.transform.position;
            lamps.Sort((a, b) => (a.transform.position - at).sqrMagnitude.CompareTo((b.transform.position - at).sqrMagnitude));
            int given = 0;
            foreach (var l in lamps)
            {
                bool on = l.isActiveAndEnabled && given < allowed && (l.transform.position - at).sqrMagnitude < (l.range + 6f) * (l.range + 6f);
                if (on) given++;
                l.shadows = on ? LightShadows.Hard : LightShadows.None;
            }
        }
    }
}
