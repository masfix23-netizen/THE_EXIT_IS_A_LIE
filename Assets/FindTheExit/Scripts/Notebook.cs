using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The codes you've noted down (press E on a sticky note). Shown as a small list at the top right of
    /// the screen, and under the keypad while you type.
    /// </summary>
    public class Notebook : MonoBehaviour
    {
        static readonly List<string> codes = new List<string>();
        static Notebook instance;
        GUIStyle titleStyle, lineStyle;

        public static IReadOnlyList<string> Codes => codes;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => codes.Clear();

        /// <summary>Notes a code down. Returns false if you'd already noted it.</summary>
        public static bool Add(string code)
        {
            if (codes.Contains(code)) return false;
            codes.Add(code);
            if (instance == null) instance = new GameObject("Notebook").AddComponent<Notebook>();
            return true;
        }

        /// <summary>Wipes the notes (once a keypad has been opened with them).</summary>
        public static void Clear() => codes.Clear();

        void OnGUI()
        {
            if (codes.Count == 0 || EndingCutscene.Playing || Event.current.type != EventType.Repaint) return;
            if (titleStyle == null)
            {
                var font = Resources.Load<Font>("Fonts/MAIN FONT");
                titleStyle = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold };
                lineStyle = new GUIStyle(GUI.skin.label) { font = font };
            }

            float s = Screen.height / 720f;
            titleStyle.fontSize = Mathf.RoundToInt(14 * s);
            lineStyle.fontSize = Mathf.RoundToInt(18 * s);
            titleStyle.normal.textColor = new Color(0.35f, 0.33f, 0.25f);
            lineStyle.normal.textColor = new Color(0.1f, 0.14f, 0.42f);

            float w = 120 * s, line = 22 * s;
            var box = new Rect(Screen.width - w - 20 * s, 20 * s, w, 36 * s + codes.Count * line);
            GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.98f, 0.93f, 0.55f, 0.92f), 0f, 4 * s);
            GUI.Label(new Rect(box.x + 10 * s, box.y + 6 * s, w, 20 * s), "NOTES", titleStyle);
            for (int i = 0; i < codes.Count; i++)
                GUI.Label(new Rect(box.x + 10 * s, box.y + 28 * s + i * line, w, line), codes[i], lineStyle);
        }
    }
}
