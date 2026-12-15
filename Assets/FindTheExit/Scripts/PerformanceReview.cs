using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The good employee's reward. If you did every job the Supervisor gave you (the trash, the printing, the
    /// phone, the conference room) and told him the truth about the call, then when his office appears he opens
    /// the door for you himself and invites you in (none of his usual "leave my office" lines).
    ///
    /// While you're on that path, he's there in person: sitting in his own chair behind the desk, waiting, his head
    /// following you around the room. His office is darker than the rest. When you sit down the lights flicker and go
    /// out, so you can't quite make him out; when the review is over they flicker back.
    /// Fail the review and he tells you to try again on the next loop, and vanishes (he's back next loop).
    /// Reject his offer and he vanishes for good.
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
        [Tooltip("His own chair, behind the desk (found by itself if empty).")]
        public Transform bossChair;
        [Tooltip("How bright his office is, all the time (1 = as built).")]
        [Range(0.1f, 1f)] public float officeBrightness = 0.6f;
        [Tooltip("How bright his office stays once you sit down for the review (1 = no change).")]
        [Range(0.02f, 1f)] public float reviewBrightness = 0.08f;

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
        [TextArea] public string[] tryNextLoopLines =
        {
            "Come back on the next loop and we'll try this again.",
            "I'm a patient man, employee. I have all the time in the world. So do you."
        };
        [TextArea] public string[] welcomeBackLines =
        {
            "Back again? Good. Sit.",
            "Let's see if you've learned anything."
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

        enum State { Waiting, Welcomed, Seated, Retry, Over }
        State state = State.Waiting;
        float welcomedAt;
        bool nagged;
        Transform player;
        CharacterController controller;
        FirstPersonController fpc;
        Vector3 pivotRest;
        SupervisorFigure boss;
        bool bossTried;
        readonly Dictionary<Light, float> lightsBefore = new Dictionary<Light, float>();
        float ambientBefore;
        Color ambientColorBefore, skyBefore, equatorBefore, groundBefore;
        bool dimmed;
        readonly Dictionary<Light, Color> colorsBefore = new Dictionary<Light, Color>();
        int attempts;

        void Awake() => Instance = this;
        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        /// <summary>You failed the review: next loop he's back in his chair, ready to try again.</summary>
        void OnLooped(int loops)
        {
            if (state != State.Retry) return;
            state = State.Waiting;
            bossTried = false;
            nagged = false;
        }

        /// <summary>His office is a little darker than everywhere else (the loop copy's too).</summary>
        void DarkenOffices()
        {
            if (officeBrightness >= 0.999f) return;
            foreach (var t in FindObjectsOfType<Transform>(true))
            {
                if (t.name != "Supervisor's Office") continue;
                foreach (var l in t.GetComponentsInChildren<Light>(true)) l.intensity *= officeBrightness;
            }
        }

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
            if (bossChair == null) bossChair = FindBossChair();
            DarkenOffices();
        }

        /// <summary>His chair: the big one nearest his desk that isn't one of the visitor chairs.</summary>
        Transform FindBossChair()
        {
            if (office == null || desk == null) return null;
            Vector3 d = Middle(desk);
            Transform best = null;
            float bestDist = 3f;
            foreach (var t in office.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("standard_office_chair")) continue;
                if (seats != null && System.Array.IndexOf(seats, t) >= 0) continue;
                Vector3 c = Middle(t);
                c.y = d.y;
                float dist = Vector3.Distance(c, d);
                if (dist < bestDist) { bestDist = dist; best = t; }
            }
            return best;
        }

        /// <summary>He's in his chair, waiting for you, once you're on your way to being the perfect employee.</summary>
        void SeatTheBoss()
        {
            bossTried = true;
            if (bossChair == null || desk == null) return;
            boss = SupervisorFigure.Spawn(bossChair.position, Middle(desk) - bossChair.position);
            if (boss == null) return;
            boss.SitIn(bossChair, Middle(desk));
            boss.lookAt = fpc != null && fpc.cameraPivot != null ? fpc.cameraPivot : (Camera.main != null ? Camera.main.transform : null);
        }

        /// <summary>
        /// The lights flicker and go out while you sit in front of him (on), or flicker back to normal (off).
        /// If bossLeaves, he's gone when they come back on.
        /// </summary>
        IEnumerator Dim(bool on, bool bossLeaves = false)
        {
            if (on == dimmed)
            {
                if (!on && bossLeaves) SendBossAway();
                yield break;
            }
            dimmed = on;
            if (on)
            {
                lightsBefore.Clear();
                colorsBefore.Clear();
                if (office != null)
                    foreach (var l in office.GetComponentsInChildren<Light>()) { lightsBefore[l] = l.intensity; colorsBefore[l] = l.color; }
                ambientBefore = RenderSettings.ambientIntensity;
                ambientColorBefore = RenderSettings.ambientLight;
                skyBefore = RenderSettings.ambientSkyColor;
                equatorBefore = RenderSettings.ambientEquatorColor;
                groundBefore = RenderSettings.ambientGroundColor;

                // Flicker, flicker... out.
                float[] steps = { 0.15f, 1f, 0.05f, 0.9f, 0.3f, 1f, 0.02f, 0.6f, 0.02f };
                float[] times = { 0.08f, 0.12f, 0.1f, 0.25f, 0.07f, 0.4f, 0.12f, 0.08f, 0.5f };
                for (int i = 0; i < steps.Length; i++) { SetLight(steps[i]); yield return new WaitForSeconds(times[i]); }
                for (float t = 0f; t < 1f; t += Time.deltaTime / 1.2f)
                {
                    SetLight(Mathf.Lerp(0.02f, reviewBrightness, t));
                    yield return null;
                }
                SetLight(reviewBrightness);
            }
            else
            {
                // Dark for a moment (that's when he goes, if he's going)... then the lights stutter back on.
                SetLight(0f);
                yield return new WaitForSeconds(0.6f);
                if (bossLeaves) SendBossAway();
                foreach (var kv in colorsBefore) if (kv.Key != null) kv.Key.color = kv.Value;   // normal colour again
                float[] steps = { 0.6f, 0.05f, 1f, 0.2f, 1f };
                float[] times = { 0.1f, 0.15f, 0.08f, 0.1f, 0f };
                for (int i = 0; i < steps.Length; i++) { SetLight(steps[i]); if (times[i] > 0f) yield return new WaitForSeconds(times[i]); }
            }
        }

        void SendBossAway()
        {
            if (boss != null) Destroy(boss.gameObject);
            boss = null;
        }

        void SetLight(float k)
        {
            foreach (var kv in lightsBefore)
                if (kv.Key != null) kv.Key.intensity = kv.Value * k;
            float a = Mathf.Lerp(0.2f, 1f, k);   // the rest of the world dims less
            RenderSettings.ambientIntensity = ambientBefore * a;
            RenderSettings.ambientLight = ambientColorBefore * a;
            RenderSettings.ambientSkyColor = skyBefore * a;
            RenderSettings.ambientEquatorColor = equatorBefore * a;
            RenderSettings.ambientGroundColor = groundBefore * a;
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
            if (!bossTried && (state == State.Waiting || state == State.Welcomed) && Loyal && (reveal == null || reveal.Revealed)) SeatTheBoss();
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
            Supervisor(attempts > 0 ? welcomeBackLines : welcomeLines);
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
                if (pivot != null) pivot.localPosition = Vector3.Lerp(pivotRest, pivotRest + Vector3.down * 0.32f, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            if (pivot != null) pivot.localRotation = Quaternion.Euler(8f, 0f, 0f);
            // The lights go down. You can see his eyes. Not much else.
            yield return Dim(true);

            Supervisor(startLines);
            int respect = 0, anger = 0, reviewTrust = 0;
            attempts++;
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
                if (a.score != 0) { PrintAndPhoneTask.AddTrust(a.score); reviewTrust += a.score; }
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
                Supervisor(tryNextLoopLines);
                yield return Quiet();
                // This try doesn't count: next loop, you start the review again from where you were.
                if (reviewTrust != 0) PrintAndPhoneTask.AddTrust(-reviewTrust);
                StandUp(true);
                state = State.Retry;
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
                StandUp(true);   // the lights go out, and when they come back he's gone
            }
        }

        /// <summary>His office lights go red when he turns on you.</summary>
        void TurnRed()
        {
            if (office == null) return;
            foreach (var l in office.GetComponentsInChildren<Light>())
            {
                l.color = new Color(1f, 0.15f, 0.1f);
                l.intensity *= 2.5f;   // (the lights are down for the review: this makes them a dim red glow)
            }
        }

        void StandUp(bool bossLeaves = false)
        {
            var pivot = fpc.cameraPivot;
            if (pivot != null) { pivot.localPosition = pivotRest; pivot.localRotation = Quaternion.identity; }
            StartCoroutine(Dim(false, bossLeaves));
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
