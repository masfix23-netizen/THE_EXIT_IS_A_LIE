using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// After a couple of loops, the Supervisor asks you to tidy the office: pick up the trash and put it in the
    /// main trash bin. Do it and he praises you. Ignore him and he gets annoyed (twice), then stops asking.
    /// </summary>
    public class TrashTask : MonoBehaviour
    {
        public const string TrashId = "trash";
        public static TrashTask Instance { get; private set; }

        [Tooltip("How many loops you must have done before he asks.")]
        public int startAfterLoops = 2;
        [Tooltip("Seconds he waits (without you binning anything) before getting annoyed.")]
        public float patience = 75f;
        [Tooltip("The trash to pick up. It can only be picked up once he has asked.")]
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

        void Awake() => Instance = this;

        void Start()
        {
            // The trash just lies there until he asks for it.
            foreach (var t in trash) if (t != null) t.enabled = false;
        }

        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        void OnLooped(int loops)
        {
            if (state == State.Waiting && loops >= startAfterLoops) StartCoroutine(Ask());
        }

        IEnumerator Ask()
        {
            state = State.Asked;
            yield return new WaitForSeconds(2f);
            yield return new WaitUntil(() => !Dialogue.IsOpen);

            foreach (var t in trash) if (t != null) t.enabled = true;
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
    }
}
