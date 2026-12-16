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

        /// <summary>When fullscreen was last switched (the browser may let go of the mouse while it changes).</summary>
        public static float FullscreenChangedAt = -10f;

        /// <summary>
        /// Switches fullscreen on or off. A browser only allows it during a click or key press, so call this on
        /// mouse-down or key-down: the switch then happens as the button or key is released.
        /// </summary>
        public static void ToggleFullscreen()
        {
            FullscreenChangedAt = Time.unscaledTime;
            Screen.fullScreen = !Screen.fullScreen;
        }

        /// <summary>F switches fullscreen in the browser, unless F has been given to one of the controls.</summary>
        public static bool FullscreenKeyDown
        {
            get
            {
                if (!Active || !Input.GetKeyDown(KeyCode.F)) return false;
                foreach (var a in GameSettings.Actions) if (GameSettings.Key(a) == KeyCode.F) return false;
                return true;
            }
        }
    }
}
