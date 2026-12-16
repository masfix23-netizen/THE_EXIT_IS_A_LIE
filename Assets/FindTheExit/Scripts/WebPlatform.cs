using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// What's different in the browser (WebGL) version. The Windows version is untouched: everything here is off
    /// unless it's a WebGL build. In the Editor, the menu item "The Exit Is A Lie / Simulate WebGL In Editor" turns
    /// it on, to try the browser behaviour without making a build.
    /// </summary>
    public static class WebPlatform
    {
        /// <summary>True in a WebGL build (or in the Editor while simulating it).</summary>
        public static bool Active
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.EditorPrefs.GetBool(SimulateKey, false);
#elif UNITY_WEBGL
                return true;
#else
                return false;
#endif
            }
        }

        public const string SimulateKey = "FindTheExit.SimulateWebGL";

        /// <summary>Browsers ignore Application.Quit, so there are no Quit buttons there.</summary>
        public static bool CanQuit => !Active;

        /// <summary>How much decorative, purely visual extra to make (debris, plants, sparks): less in the browser.</summary>
        public static float Detail => Active ? 0.45f : 1f;

        /// <summary>The strength of the screen effects (lens distortion, colour fringes, grain): a little lower in the browser.</summary>
        public static float ScreenFx => Active ? 0.7f : 1f;

        /// <summary>Scales a count of decorative things for the platform (at least <paramref name="min"/>).</summary>
        public static int Count(int full, int min = 1) => Mathf.Max(min, Mathf.RoundToInt(full * Detail));

        /// <summary>The pause key in the browser: Escape belongs to the browser (it releases the mouse), so P or Tab.</summary>
        public static bool PauseKeyDown => Active ? Input.GetKeyDown(KeyCode.P) || Input.GetKeyDown(KeyCode.Tab) : Input.GetKeyDown(KeyCode.Escape);
    }

    /// <summary>
    /// Browser-only tuning, made by itself in WebGL builds. Keeps the lights that matter casting shadows: only the
    /// few shadowed lights nearest the camera keep their shadows (hard, not soft); the rest light the room without.
    /// Realtime reflection probes render once instead of every frame.
    /// </summary>
    public class WebGLTuning : MonoBehaviour
    {
        const int ShadowedLights = 4;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (!WebPlatform.Active || FindObjectOfType<WebGLTuning>() != null) return;
            var go = new GameObject("WebGL Tuning");
            DontDestroyOnLoad(go);
            go.AddComponent<WebGLTuning>();
        }

        readonly List<Light> lights = new List<Light>();
        readonly Dictionary<Light, LightShadows> wanted = new Dictionary<Light, LightShadows>();
        float nextScan, nextSort;

        void Update()
        {
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 4f; Scan(); }
            if (Time.unscaledTime >= nextSort) { nextSort = Time.unscaledTime + 0.4f; Shadows(); }
        }

        /// <summary>Every light that wants shadows (new ones come and go: the endings and rooms make their own).</summary>
        void Scan()
        {
            lights.Clear();
            foreach (var l in FindObjectsOfType<Light>())
            {
                if (!wanted.ContainsKey(l)) wanted[l] = l.shadows;
                if (wanted[l] == LightShadows.None) continue;
                if (l.type == LightType.Directional) { l.shadows = LightShadows.Hard; continue; }
                lights.Add(l);
            }
            foreach (var p in FindObjectsOfType<ReflectionProbe>())
                if (p.mode == UnityEngine.Rendering.ReflectionProbeMode.Realtime && p.refreshMode == UnityEngine.Rendering.ReflectionProbeRefreshMode.EveryFrame)
                    p.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.OnAwake;
            // Forget lights that were destroyed.
            var gone = new List<Light>();
            foreach (var k in wanted.Keys) if (k == null) gone.Add(k);
            foreach (var k in gone) wanted.Remove(k);
        }

        void Shadows()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 at = cam.transform.position;
            lights.RemoveAll(l => l == null);
            lights.Sort((a, b) => (a.transform.position - at).sqrMagnitude.CompareTo((b.transform.position - at).sqrMagnitude));
            int given = 0;
            foreach (var l in lights)
            {
                bool on = l.isActiveAndEnabled && given < ShadowedLights && (l.transform.position - at).sqrMagnitude < (l.range + 6f) * (l.range + 6f);
                if (on) given++;
                l.shadows = on ? LightShadows.Hard : LightShadows.None;
            }
        }
    }
}
