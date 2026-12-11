using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A question with a few answers at the bottom of the screen: press 1, 2, 3...
    /// Waits for any dialogue to finish before it shows.
    ///   Choice.Ask("Do you want to escape?", "Yes.", "No.", picked => ...);   // picked is 0 or 1
    /// </summary>
    public class Choice : MonoBehaviour
    {
        static Choice instance;

        string question;
        string[] options;
        System.Action<int> onPicked;
        GUIStyle questionStyle, optionStyle;

        public static bool IsOpen => instance != null && instance.options != null;

        public static void Ask(string question, string first, string second, System.Action<int> picked) =>
            Ask(question, new[] { first, second }, picked);

        /// <summary>Up to 9 answers; picked gets the number of the answer (0 = the first).</summary>
        public static void Ask(string question, string[] answers, System.Action<int> picked)
        {
            if (instance == null) instance = new GameObject("Choice").AddComponent<Choice>();
            instance.question = question;
            instance.options = answers;
            instance.onPicked = picked;
        }

        void Update()
        {
            if (options == null || Dialogue.IsOpen) return;
            for (int i = 0; i < options.Length && i < 9; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                {
                    var picked = onPicked;
                    options = null;
                    onPicked = null;
                    picked?.Invoke(i);
                    return;
                }
        }

        void OnGUI()
        {
            if (options == null || Dialogue.IsOpen || Event.current.type != EventType.Repaint) return;
            if (questionStyle == null)
            {
                var font = Resources.Load<Font>("Fonts/MAIN FONT");
                questionStyle = new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, wordWrap = true };
                optionStyle = new GUIStyle(GUI.skin.label) { font = font, wordWrap = true };
            }
            float s = Screen.height / 720f;
            questionStyle.fontSize = Mathf.RoundToInt(20 * s);
            optionStyle.fontSize = Mathf.RoundToInt(18 * s);
            questionStyle.normal.textColor = new Color(0.25f, 0.25f, 0.27f);
            optionStyle.normal.textColor = new Color(0.12f, 0.12f, 0.13f);

            float width = 560 * s, pad = 22 * s, line = (options.Length > 4 ? 30 : 34) * s;
            float height = 56 * s + options.Length * line + 14 * s;
            var box = new Rect((Screen.width - width) / 2, Screen.height - height - 30 * s, width, height);
            Draw(new Rect(box.x + 5 * s, box.y + 5 * s, box.width, box.height), new Color(0f, 0f, 0f, 0.3f), 8 * s);
            Draw(box, new Color(0.42f, 0.42f, 0.44f), 8 * s);
            var inside = new Rect(box.x + 3 * s, box.y + 3 * s, box.width - 6 * s, box.height - 6 * s);
            Draw(inside, new Color(0.86f, 0.86f, 0.86f), 6 * s);

            GUI.Label(new Rect(inside.x + pad, inside.y + 12 * s, inside.width - pad * 2, 30 * s), question, questionStyle);
            for (int i = 0; i < options.Length; i++)
            {
                var row = new Rect(inside.x + pad, inside.y + 50 * s + i * line, inside.width - pad * 2, line - 6 * s);
                Draw(row, new Color(0.78f, 0.78f, 0.79f), 5 * s);
                Draw(new Rect(row.x + 6 * s, row.y + 4 * s, row.height - 8 * s, row.height - 8 * s), new Color(0.3f, 0.3f, 0.32f), 4 * s);
                var key = new GUIStyle(optionStyle) { alignment = TextAnchor.MiddleCenter };
                key.normal.textColor = Color.white;
                GUI.Label(new Rect(row.x + 6 * s, row.y + 4 * s, row.height - 8 * s, row.height - 8 * s), (i + 1).ToString(), key);
                GUI.Label(new Rect(row.x + row.height + 6 * s, row.y + 2 * s, row.width - row.height, row.height), options[i], optionStyle);
            }
        }

        static void Draw(Rect r, Color c, float radius) =>
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, radius);
    }
}
