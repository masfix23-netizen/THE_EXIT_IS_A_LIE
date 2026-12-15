using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The old computer on the little blue desk in the starting office. It stays off until the phone call is over;
    /// then its screen flashes green: The Interloper, who got stuck in the loop before you, talks to you through it
    /// (the Supervisor doesn't know).
    /// Press E to talk. You can ask for hints (where something is, how to get it, or how to unlock something),
    /// or report the computer to the Supervisor: he's pleased (trust +2) and switches it off for good.
    /// The hints come in order, one new question every loop (the old ones stay), and you can only ask
    /// one question per loop: any longer on the line and he'd notice.
    /// </summary>
    public class HelperComputer : Interactable
    {
        [System.Serializable]
        public class Hint
        {
            public string question;
            [TextArea] public string[] answer;
        }

        public Renderer screen;
        public Light glow;
        public Color green = new Color(0.25f, 1f, 0.35f);
        public string speakerName = "THE INTERLOPER";

        [TextArea] public string[] introductionLines =
        {
            "...Hello? You can see this? Oh, thank god. Finally.",
            "Don't panic. Call me The Interloper. That empty office in the private offices, with the phone? That was mine.",
            "I got stuck in this loop like you. Now what's left of me is stuck in the office computers.",
            "He doesn't know I can talk through this one. I want to help you get out of here.",
            "Ask me anything. Just... keep it quiet."
        };
        [TextArea] public string[] againLines = { "You're back. What do you need?" };
        [TextArea] public string[] byeLines = { "Be careful out there. He's always watching." };
        [TextArea] public string[] onceALoopLines =
        {
            "Not now. I've already been on too long, he'll notice.",
            "Come back after the next loop. I'll have something new for you."
        };

        public Hint[] hints =
        {
            new Hint { question = "How do I get into the private offices?", answer = new[] {
                "That keypad's older than both of us, and everyone wrote the code down on a sticky note. Of course they did.",
                "Most of the notes out in the old department are old codes. The right one is on a desk at the far end, nearest the private offices." } },
            new Hint { question = "How do I open the conference room?", answer = new[] {
                "No key for that one. There's a lever in Nick's office that pulls the bolt. His name's on his door, in the private offices." } },
            new Hint { question = "Where's the key to Lewy's office?", answer = new[] {
                "In the conference room. Not on the table, though. Look on the floor, by the filing cabinet in the corner." } },
            new Hint { question = "Where's Lewy's keycard?", answer = new[] {
                "Lewy left it lying out in his office. Typical. You'll need his key to get in there first.",
                "It opens the observation room: hold it in your hand and use the card reader by the door." } },
            new Hint { question = "Where are the silver and gold keys?", answer = new[] {
                "The silver one is in the observation room, where he watches you from. He keeps it in the filing cabinet. Check every drawer.",
                "The gold one... it's closer than you think. It's in the room you woke up in, on a desk." } },
            new Hint { question = "How do I get into the Supervisor's office?", answer = new[] {
                "It's behind the windows of the room you woke up in. The door has four locks: a code, the keycard, the silver key and the gold key.",
                "He wrote the code on a sticky note in the observation room. He trusts himself far too much." } },
            new Hint { question = "Where is the Master Key?", answer = new[] {
                "On his desk, in his office. Once you have it, every door here is yours. Even the real way out." } },
        };

        [TextArea] public string[] reportLine = { "I'm telling the Supervisor about this." };
        [TextArea] public string[] betrayedLines = { "What? No, wait, please, he'll-" };
        [TextArea] public string[] supervisorHappyLines =
        {
            "You came straight to me about that computer? Good. Very good, employee.",
            "That thing has been a nuisance for a long time. I'll switch it off. For good.",
            "Loyalty like that doesn't go unnoticed."
        };

        /// <summary>True while you're talking to The Interloper (the Supervisor doesn't know, so he keeps quiet).</summary>
        public static bool Chatting { get; private set; }
        /// <summary>It only comes on once the phone call is over (straight away if there's no phone job).</summary>
        static bool Online => PrintAndPhoneTask.Instance == null || PrintAndPhoneTask.Instance.CallOver;

        /// <summary>You've reported it: the screen is off for good.</summary>
        public static bool Reported { get; private set; }
        static bool metInterloper;
        /// <summary>How many of the hints you can ask about (one more every loop once it's on).</summary>
        static int unlocked;
        /// <summary>How many of them you've seen in the list (a new one makes the screen flash again).</summary>
        static int seen;
        /// <summary>The loop you last asked a question on (one question per loop).</summary>
        static int askedOnLoop = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Chatting = false; Reported = false; metInterloper = false; unlocked = 0; seen = 0; askedOnLoop = -1; }

        static bool AskedThisLoop => askedOnLoop == LevelLoop.LoopNumber;
        bool HasNews => !metInterloper || (unlocked > seen && !AskedThisLoop);

        void OnEnable() { if (!IsCopy) LevelLoop.Looped += OnLooped; }
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        void OnLooped(int loops)
        {
            if (unlocked > 0 && hints != null) unlocked = Mathf.Min(unlocked + 1, hints.Length);
        }

        // The monitor, keyboard and mouse together (forgiving to aim at: a small screen on a low desk).
        Bounds aimBox;
        bool aimBoxMade;

        protected override bool IsLookedAt()
        {
            if (base.IsLookedAt()) return true;
            var cam = Camera.main;
            if (cam == null) return false;
            if (!aimBoxMade) MakeAimBox();
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            if (!aimBox.IntersectRay(ray, out float d) || d > reach + 0.5f) return false;
            // Something else in the way (a wall, a door)? Then you're not looking at it.
            var hit = LookHit(d + 0.05f, QueryTriggerInteraction.Ignore);
            return !hit.HasValue || hit.Value.distance >= d - 0.05f || aimBox.Contains(hit.Value.point);
        }

        void MakeAimBox()
        {
            aimBoxMade = true;
            var group = transform.parent != null && transform.parent.name.Contains("Computer") ? transform.parent : transform;
            var rs = group.GetComponentsInChildren<Renderer>();
            aimBox = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in rs)
            {
                if (r is ParticleSystemRenderer) continue;
                if (!any) { aimBox = r.bounds; any = true; }
                else aimBox.Encapsulate(r.bounds);
            }
            aimBox.Expand(new Vector3(0.3f, 0.25f, 0.3f));
        }

        MaterialPropertyBlock block;
        bool busy;
        float nextPing;

        protected override bool SupervisorNotices => false;

        protected override void Use()
        {
            if (busy) return;
            if (Reported) { Dialogue.Say("The screen's dead. Whoever that was, they're gone."); return; }
            if (!Online) { Dialogue.Say("An old computer. It's switched off."); return; }
            StartCoroutine(Talk());
        }

        IEnumerator Talk()
        {
            busy = true;
            Chatting = true;
            GameAudio.Notification(transform.position);   // a new message from The Interloper
            Interloper(metInterloper ? againLines : introductionLines);
            metInterloper = true;

            if (unlocked < 1) unlocked = Mathf.Min(1, hints.Length);
            seen = unlocked;

            while (true)
            {
                yield return Quiet();
                int count = Mathf.Clamp(unlocked, 0, hints.Length);
                var options = new string[count + 2];
                for (int i = 0; i < count; i++) options[i] = hints[i].question;
                options[count] = "Report this computer to the Supervisor.";
                options[count + 1] = "Goodbye.";
                int picked = -1;
                Choice.Ask(AskedThisLoop ? "Ask The Interloper... (come back next loop)" : "Ask The Interloper... (one question per loop)",
                           options, p => picked = p);
                yield return new WaitUntil(() => picked >= 0);

                if (picked < count)
                {
                    if (AskedThisLoop) { Interloper(onceALoopLines); continue; }
                    askedOnLoop = LevelLoop.LoopNumber;
                    Interloper(hints[picked].answer);
                    continue;
                }
                if (picked == count + 1) { Interloper(byeLines); break; }

                // Reporting it.
                Dialogue.TriggerSay(reportLine, "YOU", false);
                yield return Quiet();
                Interloper(betrayedLines);
                yield return Quiet();
                Reported = true;
                Chatting = false;
                yield return new WaitForSeconds(1.2f);
                Dialogue.TriggerSay(supervisorHappyLines, "", true);
                PrintAndPhoneTask.AddTrust(2);
                break;
            }
            yield return Quiet();
            Chatting = false;
            busy = false;
        }

        protected override void Update()
        {
            base.Update();
            if (screen == null) return;
            if (block == null) block = new MaterialPropertyBlock();

            // An unread message: it pings now and then while you're close enough to hear it.
            var cam = Camera.main;
            if (Online && HasNews && !Reported && !IsCopy && cam != null && Time.time >= nextPing &&
                Vector3.Distance(cam.transform.position, transform.position) < 9f)
            {
                nextPing = Time.time + Random.Range(20f, 30f);
                GameAudio.Notification(transform.position);
            }

            // Off until the call is over, then flashing while there's something new to ask, then a slow glow; black once reported.
            if (Online && unlocked == 0 && !IsCopy && hints != null && hints.Length > 0) unlocked = 1;
            float level;
            bool off = Reported || !Online;
            if (off) level = 0f;
            else if (HasNews) level = Mathf.Repeat(Time.time, 0.9f) < 0.45f ? 1f : 0.15f;
            else level = 0.6f + 0.25f * Mathf.Sin(Time.time * 2f);

            Color c = off ? new Color(0.02f, 0.02f, 0.02f) : Color.Lerp(new Color(0.02f, 0.08f, 0.03f), green, level);
            screen.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_EmissionColor", c * (off ? 0f : 1.6f));
            screen.SetPropertyBlock(block);
            if (glow != null) glow.intensity = off ? 0f : level * 0.8f;
        }

        void Interloper(string[] lines) => Dialogue.TriggerSay(lines, speakerName, false);

        static IEnumerator Quiet()
        {
            yield return new WaitUntil(() => !Dialogue.IsOpen && !Choice.IsOpen);
        }
    }
}
