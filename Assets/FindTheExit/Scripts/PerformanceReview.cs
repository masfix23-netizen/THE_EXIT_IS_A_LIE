using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The good employee's reward. If you did every job the Supervisor gave you (the trash, the printing, the
    /// phone, the conference room) and told him the truth about the call, then when his office appears he opens
    /// the door for you himself and invites you in (none of his usual "leave my office" lines).
    ///
    /// Sit in the chair in front of his desk for your performance review: each good answer earns his respect,
    /// each bad one makes him angrier. Do well and he offers you a permanent position:
    ///   Accept -> the ending (ENDING 1/3: The Perfect Employee) and the credits.
    ///   Reject -> he turns hostile.
    /// </summary>
    public class PerformanceReview : MonoBehaviour
    {
        [System.Serializable]
        public class Answer
        {
            public string text;
            [Tooltip("+1 = a good answer (respect), -1 = a bad one (he gets angrier), 0 = neither.")]
            public int score;
            [TextArea] public string reply;
        }

        [System.Serializable]
        public class Question
        {
            [TextArea] public string question;
            public Answer[] answers;
        }

        public static PerformanceReview Instance { get; private set; }
        /// <summary>You turned his offer down: he's hostile now.</summary>
        public static bool Hostile { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Hostile = false;

        [Header("The Supervisor's office")]
        public ExitDoor door;
        public LoopReveal reveal;
        public Transform office;
        public Transform desk;
        [Tooltip("The chairs in front of his desk.")]
        public Transform[] seats;
        [Tooltip("How close you have to be to his door for him to open it.")]
        public float welcomeDistance = 8f;

        [Header("The ending")]
        [Tooltip("The desk and chair you work at forever, if you accept.")]
        public Transform endingDesk;
        public Transform endingChair;

        [Header("Passing")]
        [Tooltip("Good answers needed (and no bad ones).")]
        public int respectNeeded = 4;
        [Tooltip("How much he has to trust you by the end (all the jobs and the review add to it).")]
        public int trustNeeded = 8;

        [TextArea] public string[] welcomeLines =
        {
            "Ah. There you are. Right on time.",
            "Don't trouble yourself with the locks. For you, the door is already open.",
            "Come in, employee. Take a seat in front of my desk."
        };
        [TextArea] public string[] sitNagLines = { "The chair, employee. In front of my desk. Sit." };
        [TextArea] public string[] startLines =
        {
            "Good. Comfortable? Don't get too comfortable.",
            "It's time for your performance review.",
            "I'll ask you a few questions. Answer honestly. I'll know if you don't."
        };

        public Question[] questions =
        {
            new Question { question = "Let's begin. How would you describe your time here so far?", answers = new[] {
                new Answer { text = "Productive. I've done everything you've asked.", score = 1, reply = "Hm. Accurate. I've been keeping count." },
                new Answer { text = "Long. Very, very long.", score = 0, reply = "Time is relative, employee. Especially here." },
                new Answer { text = "Honestly? It's been a nightmare.", score = -1, reply = "...I'll pretend I didn't hear that." } } },
            new Question { question = "When I give you a task, what do you do?", answers = new[] {
                new Answer { text = "Complain about it first.", score = -1, reply = "Yes. I've heard you. The walls are very thin." },
                new Answer { text = "Whatever it takes to finish it.", score = 1, reply = "Exactly the right answer." },
                new Answer { text = "I do it. Eventually.", score = 0, reply = "Eventually. Mm." } } },
            new Question { question = "A door you've never seen before appears in the wall. What do you do?", answers = new[] {
                new Answer { text = "Go through it. Obviously.", score = -1, reply = "Curiosity. How... inconvenient." },
                new Answer { text = "Ignore it and get back to work.", score = 0, reply = "Sensible. A little dull, but sensible." },
                new Answer { text = "Ask you about it first.", score = 1, reply = "Good. Doors are my business, not yours." } } },
            new Question { question = "What do you think about the people who worked here before you?", answers = new[] {
                new Answer { text = "They should have stayed.", score = 1, reply = "They should have. Every one of them." },
                new Answer { text = "I didn't know them.", score = 0, reply = "No. And now you never will." },
                new Answer { text = "I hope they got out.", score = -1, reply = "Got out. You say that as if there were somewhere to go." } } },
            new Question { question = "Last question. Where do you see yourself in five years?", answers = new[] {
                new Answer { text = "Anywhere but here.", score = -1, reply = "That's a shame. Here is all there is." },
                new Answer { text = "I try not to think that far ahead.", score = 0, reply = "Wise. The future is very... repetitive." },
                new Answer { text = "Right here. At my desk.", score = 1, reply = "Now that is what I like to hear." } } },
        };

        [TextArea] public string[] failLines =
        {
            "That will be all.",
            "Your performance is... adequate. Adequate is not what I'm looking for.",
            "Back to work, employee."
        };
        [TextArea] public string[] angryLines =
        {
            "Enough.",
            "I opened my door for you. I invited you in. And this is what I get?",
            "Get out of my office. Now."
        };
        [TextArea] public string[] offerLines =
        {
            "Well, I must say, you've exceeded my expectations.",
            "You've demonstrated remarkable commitment, patience and, most importantly, obedience.",
            "I've been looking for someone like you for quite some time.",
            "So, I'd like to make you an offer. A permanent position. No more searching for exits, no more wandering around aimlessly. Just a comfortable desk, a reliable schedule and a place to belong."
        };
        [TextArea] public string[] acceptYouLines = { "...I accept." };
        [TextArea] public string[] acceptLines =
        {
            "Wonderful. Wonderful!",
            "Welcome to the family, employee. Your desk is waiting for you.",
            "It always was."
        };
        [TextArea] public string[] rejectYouLines = { "No. I don't want a desk. I want to leave." };
        [TextArea] public string[] hostileLines =
        {
            "...",
            "You'd refuse me? After everything?",
            "I gave you my respect. My trust. My door was open for you, and you spit on it.",
            "Fine. Then you can wander these halls until you rot. I'll be watching. I'm always watching."
        };

        enum State { Waiting, Welcomed, Seated, Over }
        State state = State.Waiting;
        float welcomedAt;
        bool nagged;
        Transform player;
        CharacterController controller;
        FirstPersonController fpc;
        Vector3 pivotRest;

        void Awake() => Instance = this;

        void Start()
        {
            fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null)
            {
                player = fpc.transform;
                controller = fpc.GetComponent<CharacterController>();
                if (fpc.cameraPivot != null) pivotRest = fpc.cameraPivot.localPosition;
            }
            if (seats != null)
                foreach (var s in seats)
                    if (s != null && s.GetComponent<ReviewChair>() == null) s.gameObject.AddComponent<ReviewChair>();
        }

        /// <summary>Did you do everything he asked, and answer him honestly?</summary>
        public static bool Loyal
        {
            get
            {
                var trash = TrashTask.Instance;
                var phone = PrintAndPhoneTask.Instance;
                var meeting = ConferencePrepTask.Instance;
                return (trash == null || trash.DidIt) && (phone == null || phone.ToldTruth) && (meeting == null || meeting.IsDone);
            }
        }

        void Update()
        {
            if (player == null || door == null) return;
            if (state == State.Waiting)
            {
                if (reveal != null && !reveal.Revealed) return;
                if (door.IsLocked == false && !door.UnlockedByOwner) { state = State.Over; return; }   // you got in the hard way
                if (!Loyal || Dialogue.IsOpen || Choice.IsOpen) return;
                Vector3 d = player.position - door.ClosedCenter;
                d.y = 0f;
                if (d.magnitude > welcomeDistance) return;
                Welcome();
            }
            else if (state == State.Welcomed && !nagged && Time.time - welcomedAt > 45f && !Dialogue.IsOpen)
            {
                nagged = true;
                Supervisor(sitNagLines);
            }
        }

        void Welcome()
        {
            state = State.Welcomed;
            welcomedAt = Time.time;
            // He's expecting you: none of his usual "leave my office" talk.
            var talk = office != null ? office.GetComponent<AreaTalk>() : null;
            if (talk != null) { talk.enterLines = null; talk.touchLines = null; }
            door.LetIn();
            Supervisor(welcomeLines);
        }

        /// <summary>Called by the chair in front of his desk.</summary>
        public bool TrySit(Transform chair)
        {
            if (state != State.Welcomed || Dialogue.IsOpen) return false;
            state = State.Seated;
            StartCoroutine(Review(chair));
            return true;
        }

        IEnumerator Review(Transform chair)
        {
            // Sit down, facing his desk.
            FirstPersonController.InputBlocked = true;
            Vector3 look = (desk != null ? Middle(desk) : chair.position + chair.forward) - chair.position;
            look.y = 0f;
            if (look.sqrMagnitude < 0.001f) look = chair.forward;
            MovePlayer(new Vector3(chair.position.x, player.position.y, chair.position.z), Quaternion.LookRotation(look));
            if (controller != null) controller.enabled = false;   // you're in the chair
            fpc.ResetLook();
            var pivot = fpc.cameraPivot;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.8f)
            {
                if (pivot != null) pivot.localPosition = Vector3.Lerp(pivotRest, pivotRest + Vector3.down * 0.5f, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            if (pivot != null) pivot.localRotation = Quaternion.Euler(8f, 0f, 0f);

            Supervisor(startLines);
            int respect = 0, anger = 0;
            foreach (var q in questions)
            {
                yield return Quiet();
                var texts = new string[q.answers.Length];
                for (int i = 0; i < texts.Length; i++) texts[i] = q.answers[i].text;
                int picked = -1;
                Choice.Ask(q.question, texts, p => picked = p);
                yield return new WaitUntil(() => picked >= 0);

                var a = q.answers[picked];
                Dialogue.TriggerSay(new[] { a.text }, "YOU", false);
                yield return Quiet();
                if (a.score > 0) respect++;
                if (a.score < 0) anger++;
                if (a.score != 0) PrintAndPhoneTask.AddTrust(a.score);
                Supervisor(new[] { a.reply });
            }
            yield return Quiet();
            yield return new WaitForSeconds(0.8f);
            Debug.Log("[Find The Exit] Performance review: respect " + respect + ", anger " + anger + ", trust " + PrintAndPhoneTask.Trust + ".");

            bool passed = respect >= respectNeeded && anger == 0 && PrintAndPhoneTask.Trust >= trustNeeded;
            if (!passed)
            {
                Supervisor(anger >= 2 ? angryLines : failLines);
                yield return Quiet();
                StandUp();
                state = State.Over;
                yield break;
            }

            // The offer.
            Supervisor(offerLines);
            yield return Quiet();
            int choice = -1;
            Choice.Ask("A permanent position...", new[] { "Accept the position.", "Reject the offer." }, p => choice = p);
            yield return new WaitUntil(() => choice >= 0);
            state = State.Over;

            if (choice == 0)
            {
                Dialogue.TriggerSay(acceptYouLines, "YOU", false);
                yield return Quiet();
                Supervisor(acceptLines);
                yield return Quiet();
                EndingCutscene.Play(endingDesk, endingChair);
            }
            else
            {
                Dialogue.TriggerSay(rejectYouLines, "YOU", false);
                yield return Quiet();
                Hostile = true;
                PrintAndPhoneTask.AddTrust(-10);
                TurnRed();
                Supervisor(hostileLines);
                yield return Quiet();
                StandUp();
            }
        }

        /// <summary>His office lights go red when he turns on you.</summary>
        void TurnRed()
        {
            if (office == null) return;
            foreach (var l in office.GetComponentsInChildren<Light>())
            {
                l.color = new Color(1f, 0.15f, 0.1f);
                l.intensity *= 1.2f;
            }
        }

        void StandUp()
        {
            var pivot = fpc.cameraPivot;
            if (pivot != null) { pivot.localPosition = pivotRest; pivot.localRotation = Quaternion.identity; }
            fpc.ResetLook();
            Vector3 back = -player.forward * 0.8f;   // step back from the chair
            if (controller != null) controller.enabled = true;
            MovePlayer(player.position + back, player.rotation);
            FirstPersonController.InputBlocked = false;
        }

        void MovePlayer(Vector3 pos, Quaternion rot)
        {
            if (controller != null) controller.enabled = false;
            player.SetPositionAndRotation(pos, rot);
            if (controller != null) controller.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>The middle of what you can see of something (its pivot can be anywhere).</summary>
        static Vector3 Middle(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return t.position;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b.center;
        }

        static void Supervisor(string[] lines) => Dialogue.TriggerSay(lines, "", true);

        static IEnumerator Quiet()
        {
            yield return new WaitUntil(() => !Dialogue.IsOpen && !Choice.IsOpen);
        }
    }
}
