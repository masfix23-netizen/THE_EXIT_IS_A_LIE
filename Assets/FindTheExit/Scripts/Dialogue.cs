using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Subtitle-style dialogue at the bottom of the screen: a small dark box with the speaker's name ("YOU")
    /// and the line typed out letter by letter. Call <see cref="Say"/> from anywhere; it creates itself.
    /// </summary>
    public class Dialogue : MonoBehaviour
    {
        [Tooltip("Letters typed per second.")]
        public float lettersPerSecond = 38f;
        [Tooltip("Extra pause after . , ! ? (seconds).")]
        public float punctuationPause = 0.12f;

        static Dialogue instance;
        string speaker, line;
        float typed;          // how many letters are showing (fractional)
        float pause;          // punctuation pause left
        float hold;           // seconds to stay after the line is fully typed
        float alpha;          // fade of the whole box
        GUIStyle nameStyle, textStyle;

        static readonly Color BoxColor = new Color(0f, 0f, 0f, 0.72f);
        static readonly Color NameColor = new Color(1f, 0.86f, 0.55f, 1f);

        /// <summary>Shows a line of dialogue. Saying the line that's already up just keeps it up a bit longer.</summary>
        public static void Say(string text, string who = "YOU", float holdSeconds = -1f)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (instance == null)
            {
                var go = new GameObject("Dialogue");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<Dialogue>();
            }
            instance.Show(text, who, holdSeconds);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        void Show(string text, string who, float holdSeconds)
        {
            float h = holdSeconds > 0f ? holdSeconds : 1.6f + text.Length * 0.045f;
            if (text == line && who == speaker && alpha > 0.05f)
            {
                hold = Mathf.Max(hold, h);
                return;
            }
            speaker = who;
            line = text;
            typed = 0f;
            pause = 0f;
            hold = h;
        }

        void Update()
        {
            if (line == null) { alpha = 0f; return; }
            float dt = Time.unscaledDeltaTime;
            if (typed < line.Length)
            {
                alpha = Mathf.MoveTowards(alpha, 1f, dt * 6f);
                if (pause > 0f) { pause -= dt; return; }
                int before = Mathf.FloorToInt(typed);
                typed = Mathf.Min(line.Length, typed + dt * lettersPerSecond);
                int after = Mathf.FloorToInt(typed);
                if (after > before && after < line.Length && ".,!?".IndexOf(line[after - 1]) >= 0)
                    pause = punctuationPause * (line[after - 1] == ',' ? 0.5f : 1f);
            }
            else if (hold > 0f)
            {
                alpha = Mathf.MoveTowards(alpha, 1f, dt * 6f);
                hold -= dt;
            }
            else
            {
                alpha = Mathf.MoveTowards(alpha, 0f, dt * 2.5f);
                if (alpha <= 0f) line = null;
            }
        }

        void OnGUI()
        {
            if (line == null || alpha <= 0f || Event.current.type != EventType.Repaint) return;
            float u = Screen.height;
            if (nameStyle == null)
            {
                nameStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow, padding = new RectOffset() };
                textStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, wordWrap = true, richText = true, padding = new RectOffset() };
            }
            nameStyle.fontSize = Mathf.RoundToInt(u * 0.0165f);
            textStyle.fontSize = Mathf.RoundToInt(u * 0.027f);

            // Box: as wide as the line needs (wrapping past ~half the screen), sized for the whole line up front so
            // it doesn't grow while the letters type in.
            float padX = u * 0.032f, padTop = u * 0.026f, padBottom = u * 0.02f;
            float maxW = Mathf.Min(Screen.width * 0.56f, u * 1.1f);
            string plain = Plain(line);
            float lineW = textStyle.CalcSize(new GUIContent(plain)).x;
            float innerW = Mathf.Clamp(lineW + 2f, u * 0.2f, maxW - padX * 2f);
            float textH = textStyle.CalcHeight(new GUIContent(plain), innerW);
            float width = innerW + padX * 2f, height = padTop + textH + padBottom;
            float slide = (1f - alpha) * u * 0.014f;
            var box = new Rect((Screen.width - width) * 0.5f, Screen.height - u * 0.06f - height + slide, width, height);
            float radius = u * 0.012f;

            var prev = GUI.color;
            // Soft edge, then the box, then a hairline border.
            for (int i = 3; i >= 1; i--)
            {
                float g = u * 0.004f * i;
                Fill(new Rect(box.x - g, box.y - g, box.width + g * 2f, box.height + g * 2f), new Color(0f, 0f, 0f, 0.07f * alpha), radius + g);
            }
            Fill(box, new Color(BoxColor.r, BoxColor.g, BoxColor.b, BoxColor.a * alpha), radius);
            GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, 0.07f * alpha), 1f, radius);

            // Speaker tag: a small dark pill in the middle of the top edge, sitting a little above it.
            if (!string.IsNullOrEmpty(speaker))
            {
                float spacing = nameStyle.fontSize * 0.32f, nameW = 0f;
                var widths = new float[speaker.Length];
                for (int i = 0; i < speaker.Length; i++)
                {
                    widths[i] = nameStyle.CalcSize(new GUIContent(speaker[i].ToString())).x;
                    nameW += widths[i] + (i > 0 ? spacing : 0f);
                }
                float tagH = nameStyle.fontSize * 1.9f, tagW = nameW + tagH * 1.3f;
                var tag = new Rect(box.center.x - tagW * 0.5f, box.y - tagH * 0.72f, tagW, tagH);
                Fill(tag, new Color(0.03f, 0.03f, 0.035f, 0.92f * alpha), tagH * 0.5f);
                GUI.DrawTexture(tag, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                                new Color(NameColor.r, NameColor.g, NameColor.b, 0.38f * alpha), 1f, tagH * 0.5f);
                float x = tag.center.x - nameW * 0.5f;
                for (int i = 0; i < speaker.Length; i++)
                {
                    var r = new Rect(x, tag.y, widths[i], tag.height);
                    GUI.color = new Color(NameColor.r, NameColor.g, NameColor.b, alpha);
                    GUI.Label(r, speaker[i].ToString(), nameStyle);
                    x += widths[i] + spacing;
                }
            }

            // The line: the whole text is laid out (untyped letters invisible) so centred text doesn't shift as it
            // types, and the newest letter fades in.
            var textRect = new Rect(box.x + padX, box.y + padTop, innerW, textH);
            GUI.color = Color.white;
            GUI.Label(new Rect(textRect.x + 1.5f, textRect.y + 1.5f, textRect.width, textRect.height), Typed(0f, 0f, 0f, 0.55f * alpha), textStyle);
            GUI.Label(textRect, Typed(1f, 0.97f, 0.93f, alpha), textStyle);
            GUI.color = prev;
        }

        static void Fill(Rect r, Color c, float radius) =>
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, radius);

        /// <summary>The line as rich text: typed letters in the given colour, the next one fading in, the rest invisible.</summary>
        string Typed(float r, float g, float b, float a)
        {
            string text = Plain(line);
            int n = Mathf.Clamp(Mathf.FloorToInt(typed), 0, text.Length);
            string col = ColorUtility.ToHtmlStringRGB(new Color(r, g, b));
            var sb = new System.Text.StringBuilder(text.Length + 64);
            sb.Append("<color=#").Append(col).Append(Hex(a)).Append('>').Append(text, 0, n).Append("</color>");
            if (n < text.Length)
            {
                float part = typed - n;
                sb.Append("<color=#").Append(col).Append(Hex(a * part)).Append('>').Append(text[n]).Append("</color>");
                if (n + 1 < text.Length) sb.Append("<color=#00000000>").Append(text, n + 1, text.Length - n - 1).Append("</color>");
            }
            return sb.ToString();
        }

        static string Hex(float a) => Mathf.RoundToInt(Mathf.Clamp01(a) * 255f).ToString("X2");

        // Dialogue text is drawn as rich text, so keep any '<' in a line from being read as a tag.
        static string Plain(string s) => s.Replace('<', '‹').Replace('>', '›');
    }
}
