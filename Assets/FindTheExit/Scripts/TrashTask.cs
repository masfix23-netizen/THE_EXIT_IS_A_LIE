using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// On loop 3 or 4 (picked at random) trash appears in the office and the Supervisor asks you to tidy up: pick it up and put it in the
    /// main trash bin. Do it and he praises you. Ignore him and he gets annoyed (twice), then stops asking.
    /// </summary>
    public class TrashTask : MonoBehaviour
    {
        public const string TrashId = "trash";
        public static TrashTask Instance { get; private set; }

        [Tooltip("The trash appears (and he asks) on a random loop between these two (loop 1 = the first time through).")]
        public int firstLoop = 3;
        public int lastLoop = 4;
        [Tooltip("Seconds he waits (without you binning anything) before getting annoyed.")]
        public float patience = 75f;
        [Tooltip("The trash to pick up. It's hidden until he asks.")]
        public Pickup[] trash;

        [TextArea] public string[] askLines =
        {
            "Ah, before I forget. Have you seen the state of this office?",
            "There's rubbish everywhere. Pick it up and put it in the main trash bin.",
            "Chop chop."
        };
        [TextArea] public string[] praiseLines =
        {
            "Well, well. Spotless.",
            "See? You can be useful when you try. I'm almost proud of you."
        };
        [TextArea] public string[] annoyedLines =
        {
            "I don't recall saying 'whenever you feel like it'. The trash. In the bin. Now.",
            "Fine. Ignore me. I'll stop asking. Just remember who decides when you leave."
        };
        [TextArea] public string[] lateLines =
        {
            "Oh. You did it after all. How... nice."
        };

        enum State { Waiting, Asked, Done, GaveUp }
        State state = State.Waiting;
        int binned;
        int timesAnnoyed;
        float timer;
        int askOnLoop;

        void Awake() => Instance = this;

        /// <summary>The trash job is over (done, or he gave up asking).</summary>
        public bool IsFinished => state == State.Done || state == State.GaveUp;

        /// <summary>You actually did the trash job (he didn't have to give up on you).</summary>
        public bool DidIt => state == State.Done;

        void Start()
        {
            askOnLoop = Random.Range(firstLoop, lastLoop + 1);
            ShowTrash(false);   // no trash until he asks
        }

        /// <summary>Shows or hides every piece of trash, including its twin in the "next loop" copy.</summary>
        static void ShowTrash(bool show)
        {
            foreach (var p in FindObjectsOfType<Pickup>(true))
                if (p.itemId == TrashId && !Inventory.IsTaken(p.Id)) p.gameObject.SetActive(show);
        }

        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        void OnLooped(int loops)
        {
            if (state == State.Waiting && LevelLoop.LoopNumber >= askOnLoop) StartCoroutine(Ask());
        }

        IEnumerator Ask()
        {
            state = State.Asked;
            timer = float.MaxValue;   // no nagging before he has even asked
            yield return new WaitForSeconds(2f);
            yield return new WaitUntil(() => !Dialogue.IsOpen);

            ShowTrash(true);
            SupervisorSays(askLines);
            timer = patience;
        }

        void Update()
        {
            if (state != State.Asked || Dialogue.IsOpen) return;

            timer -= Time.deltaTime;
            if (timer > 0f) return;

            // You ignored him.
            SupervisorSays(new[] { annoyedLines[Mathf.Min(timesAnnoyed, annoyedLines.Length - 1)] });
            timesAnnoyed++;
            timer = patience;
            if (timesAnnoyed >= 2) state = State.GaveUp;
        }

        /// <summary>Called by the <see cref="TrashBin"/> each time you throw a piece of trash away.</summary>
        public void TrashBinned()
        {
            binned++;
            timer = patience;   // you're working on it, so he waits a bit longer
            if (binned < CountTrash()) return;

            if (state == State.Asked) SupervisorSays(praiseLines);
            else if (state == State.GaveUp) SupervisorSays(lateLines);
            state = State.Done;
        }

        int CountTrash()
        {
            int n = 0;
            foreach (var t in trash) if (t != null) n++;
            return n;
        }

        static void SupervisorSays(string[] lines) => Dialogue.TriggerSay(lines, "", true);

        // ------------------------------------------------------------------ "Trash 2/6" at the top left

        GUIStyle counterStyle;

        void OnGUI()
        {
            if ((state != State.Asked && state != State.GaveUp) || Event.current.type != EventType.Repaint) return;
            if (counterStyle == null)
                counterStyle = new GUIStyle(GUI.skin.label) { font = Resources.Load<Font>("Fonts/MAIN FONT"), alignment = TextAnchor.MiddleLeft };

            float s = Screen.height / 720f;
            counterStyle.fontSize = Mathf.RoundToInt(20 * s);
            var box = new Rect(20 * s, 20 * s, 150 * s, 38 * s);
            GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.06f, 0.065f, 0.075f, 0.62f), 0f, 6 * s);
            counterStyle.normal.textColor = new Color(0.92f, 0.9f, 0.84f);
            GUI.Label(new Rect(box.x + 12 * s, box.y, box.width, box.height), "Trash  " + binned + " / " + CountTrash(), counterStyle);
        }
    }
}
