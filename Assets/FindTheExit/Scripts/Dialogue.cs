using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    public class Dialogue : MonoBehaviour
    {
        public const string EntityName = "The Supervisor";

        public static bool otherDialogueOn = true;

        /// <summary>While true (e.g. while you're typing on a keypad) nothing is said: lines wait and play afterwards.</summary>
        public static bool Paused = false;
        /// <summary>While true E doesn't skip lines (a cutscene times them itself).</summary>
        public static bool NoSkip = false;
        static readonly Queue<(string[] lines, string who, bool entity)> held = new Queue<(string[], string, bool)>();

        public float lettersPerSecond = 40f;
        public KeyCode continueKey = KeyCode.E;
        [Tooltip("Once a line has finished typing out, move on by itself after this many seconds (E still skips).")]
        public float autoContinueSeconds = 2.5f;
        float finishedFor;   // seconds the current line has been fully shown
        float holdFor;       // seconds to wait before typing starts (after the Supervisor's chime)

        static Dialogue instance;

        /// <summary>Back to how it is when the game starts.</summary>
        public static void ResetAll()
        {
            otherDialogueOn = true;
            Paused = false;
            NoSkip = false;
            held.Clear();
            instance = null;
        }

        Queue<string> lines = new Queue<string>();
        string speaker = "";
        bool entity = false;
        string currentLine = null;
        float lettersShown = 0f;
        int lettersPlayed = 0;
        int openedFrame = -1;
        int closedFrame = -1;

        AudioSource audioSource;
        AudioClip playerVoice;
        AudioClip otherVoice;
        AudioClip entityVoice;

        Font font;
        GUIStyle nameStyle, textStyle, continueStyle;

        public static bool IsOpen
        {
            get { return instance != null && (instance.currentLine != null || instance.closedFrame == Time.frameCount); }
        }

        void Awake()
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.volume = 0.5f;
            GameAudio.Route(audioSource, GameAudio.Channel.Dialogue);
            playerVoice = MakeBlip(220f, 0.3f);
            otherVoice = MakeBlip(330f, 0.6f);
            entityVoice = MakeBlip(95f, 0.9f);
        }

        public static void Say(string text, string who = "YOU")
        {
            if (!otherDialogueOn) return;
            Show(new string[] { text }, who, false);
        }

        public static void Say(string[] newLines, string who = "YOU")
        {
            if (!otherDialogueOn) return;
            Show(newLines, who, false);
        }

        public static void EntitySay(string[] newLines)
        {
            if (!otherDialogueOn) return;
            Show(newLines, EntityName, true);
        }

        public static void TriggerSay(string[] newLines, string who, bool isEntity)
        {
            Show(newLines, isEntity ? EntityName : who, isEntity);
        }

        static void Show(string[] newLines, string who, bool isEntity)
        {
            if (newLines == null || newLines.Length == 0) return;
            if (Paused)
            {
                held.Enqueue((newLines, who, isEntity));
                if (instance == null) instance = new GameObject("Dialogue").AddComponent<Dialogue>();
                return;
            }

            if (instance == null)
            {
                GameObject go = new GameObject("Dialogue");
                instance = go.AddComponent<Dialogue>();
            }

            if (newLines.Length == 1 && newLines[0] == instance.currentLine) return;

            // The Supervisor's chime, once at the start of what he says (not again mid-conversation); his
            // first line waits for it so they don't talk over each other.
            bool heWasTalking = instance.currentLine != null && instance.entity;
            if (isEntity && !heWasTalking) instance.holdFor = GameAudio.SupervisorChime();

            instance.speaker = who;
            instance.entity = isEntity;
            instance.lines.Clear();
            foreach (string line in newLines)
                instance.lines.Enqueue(line);
            instance.NextLine();
        }

        void NextLine()
        {
            if (lines.Count > 0)
            {
                currentLine = lines.Dequeue();
                lettersShown = 0f;
                lettersPlayed = 0;
                finishedFor = 0f;
                openedFrame = Time.frameCount;
            }
            else
            {
                currentLine = null;
                closedFrame = Time.frameCount;
            }
        }

        void Update()
        {
            if (!Paused && currentLine == null && held.Count > 0)
            {
                var next = held.Dequeue();
                Show(next.lines, next.who, next.entity);
            }
            if (currentLine == null) return;

            if (holdFor > 0f) { holdFor -= Time.deltaTime; return; }
            lettersShown += lettersPerSecond * Time.deltaTime;

            int count = Mathf.Min(Mathf.FloorToInt(lettersShown), currentLine.Length);
            if (count > lettersPlayed)
            {
                char letter = currentLine[count - 1];
                if (char.IsLetterOrDigit(letter)) PlayLetterSound();
                lettersPlayed = count;
            }

            if (!NoSkip && Input.GetKeyDown(GameSettings.Interact) && !MainMenu.Showing && Time.frameCount != openedFrame)
            {
                if (lettersShown < currentLine.Length)
                {
                    lettersShown = currentLine.Length;
                    lettersPlayed = currentLine.Length;
                }
                else
                {
                    NextLine();
                }
                return;
            }

            // Carry on by itself a couple of seconds after the line has finished.
            if (lettersShown >= currentLine.Length)
            {
                finishedFor += Time.deltaTime;
                if (finishedFor >= autoContinueSeconds) NextLine();
            }
        }

        void PlayLetterSound()
        {
            if (entity)
            {
                audioSource.pitch = Random.Range(0.85f, 0.97f);
                audioSource.PlayOneShot(entityVoice);
            }
            else
            {
                audioSource.pitch = Random.Range(0.92f, 1.08f);
                audioSource.PlayOneShot(speaker == "YOU" ? playerVoice : otherVoice);
            }
        }

        AudioClip MakeBlip(float frequency, float brightness)
        {
            int sampleRate = 44100;
            int length = sampleRate / 20;
            float[] samples = new float[length];

            for (int i = 0; i < length; i++)
            {
                float time = (float)i / sampleRate;
                float fade = 1f - (float)i / length;
                float wave = Mathf.Sin(2f * Mathf.PI * frequency * time)
                           + brightness * Mathf.Sin(2f * Mathf.PI * frequency * 3f * time);
                samples[i] = wave * fade * fade * 0.3f;
            }

            AudioClip clip = AudioClip.Create("Voice", length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void OnGUI()
        {
            if (currentLine == null) return;
            if (nameStyle == null) MakeStyles();

            float s = Screen.height / 720f;
            nameStyle.fontSize = Mathf.RoundToInt(22 * s);
            textStyle.fontSize = Mathf.RoundToInt(19 * s);
            continueStyle.fontSize = Mathf.RoundToInt(12 * s);

            Color border, panel;
            if (entity)
            {
                border = new Color(0.3f, 0.24f, 0.24f);
                panel = new Color(0.09f, 0.08f, 0.08f, 0.96f);
                nameStyle.normal.textColor = new Color(0.78f, 0.6f, 0.56f);
                textStyle.normal.textColor = new Color(0.9f, 0.88f, 0.86f);
                continueStyle.normal.textColor = new Color(0.55f, 0.5f, 0.49f);
            }
            else
            {
                border = new Color(0.42f, 0.42f, 0.44f);
                panel = new Color(0.86f, 0.86f, 0.86f);
                nameStyle.normal.textColor = new Color(0.33f, 0.33f, 0.35f);
                textStyle.normal.textColor = new Color(0.12f, 0.12f, 0.13f);
                continueStyle.normal.textColor = new Color(0.4f, 0.4f, 0.42f);
            }

            float width = 560 * s;
            float pad = 22 * s;
            float textWidth = width - 6 * s - pad * 2;
            float textHeight = textStyle.CalcHeight(new GUIContent(currentLine), textWidth);
            float height = 50 * s + textHeight + 36 * s;

            Rect box = new Rect((Screen.width - width) / 2, Screen.height - height - 30 * s, width, height);
            if (entity)
            {
                box.x += Random.Range(-0.35f, 0.35f) * s;
                box.y += Random.Range(-0.35f, 0.35f) * s;
            }

            DrawBox(new Rect(box.x + 5 * s, box.y + 5 * s, box.width, box.height), new Color(0f, 0f, 0f, 0.3f), 8 * s);
            DrawBox(box, border, 8 * s);
            Rect inside = new Rect(box.x + 3 * s, box.y + 3 * s, box.width - 6 * s, box.height - 6 * s);
            DrawBox(inside, panel, 6 * s);

            GUI.Label(new Rect(inside.x + pad, inside.y + 14 * s, textWidth, 30 * s), speaker, nameStyle);

            int count = Mathf.Min(Mathf.FloorToInt(lettersShown), currentLine.Length);
            GUI.Label(new Rect(inside.x + pad, inside.y + 50 * s, textWidth, textHeight), currentLine.Substring(0, count), textStyle);

            if (count >= currentLine.Length && Time.time % 1f < 0.7f)
                GUI.Label(new Rect(inside.x, inside.yMax - 26 * s, inside.width - pad, 20 * s), "Press " + GameSettings.Name(GameSettings.Interact) + " to continue >>", continueStyle);
        }

        void MakeStyles()
        {
            font = Resources.Load<Font>("Fonts/MAIN FONT");

            nameStyle = new GUIStyle(GUI.skin.label);
            nameStyle.font = font;
            nameStyle.fontStyle = FontStyle.Bold;

            textStyle = new GUIStyle(GUI.skin.label);
            textStyle.font = font;
            textStyle.wordWrap = true;

            continueStyle = new GUIStyle(GUI.skin.label);
            continueStyle.font = font;
            continueStyle.alignment = TextAnchor.MiddleRight;
        }

        static void DrawBox(Rect rect, Color color, float cornerRadius)
        {
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, cornerRadius);
        }
    }
}
