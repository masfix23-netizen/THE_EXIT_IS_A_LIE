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
        static bool Online => !PoweredOff && (PrintAndPhoneTask.Instance == null || PrintAndPhoneTask.Instance.CallOver);

        /// <summary>Switched off (when you take the Master Key the power to it dies; it's back on next loop).</summary>
        public static bool PoweredOff { get; set; }
        /// <summary>You've talked to The Interloper at least once.</summary>
        public static bool Met => metInterloper;
        /// <summary>The computer is on and hasn't been reported: The Interloper can get a message to you.</summary>
        public static bool Available => Online && !Reported;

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
        static void ResetStatics() { Chatting = false; Reported = false; PoweredOff = false; metInterloper = false; unlocked = 0; seen = 0; askedOnLoop = -1; }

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
            if (PoweredOff) { Dialogue.Say("It won't turn on. The screen stays black."); return; }
            if (!Online) { Dialogue.Say("An old computer. It's switched off."); return; }
            StartCoroutine(Talk());
        }

        IEnumerator Talk()
        {
            busy = true;
            Chatting = true;
            GameAudio.Notification(transform.position);   // a new message from The Interloper

            // Something important (the Reality Essence): that's all he says this time.
            var urgent = RealityEssenceQuest.TakeUrgentMessage();
            if (urgent != null)
            {
                metInterloper = true;
                Interloper(urgent);
                yield return Quiet();
                Chatting = false;
                busy = false;
                yield break;
            }

            // You've got the Reality Essence: no more questions. Only what to do with it, or goodbye.
            if (RealityEssenceQuest.HoldingEssenceStep)
            {
                metInterloper = true;
                if (RealityEssenceQuest.Current == RealityEssenceQuest.Step.Instructed) Interloper(new[] { "You're still here? The door. Go." });
                while (true)
                {
                    yield return Quiet();
                    int choice = -1;
                    Choice.Ask("Ask The Interloper...", new[] { "What do I do with the Reality Essence?", "Goodbye." }, p => choice = p);
                    yield return new WaitUntil(() => choice >= 0);
                    if (choice == 1) { Interloper(byeLines); break; }
                    Interloper(RealityEssenceQuest.TakeInstructions());
                    yield return Quiet();
                    RealityEssenceQuest.AfterInstructions();
                }
                yield return Quiet();
                Chatting = false;
                busy = false;
                yield break;
            }

            Interloper(metInterloper ? againLines : introductionLines);
            metInterloper = true;

            if (unlocked < 1) unlocked = Mathf.Min(1, hints.Length);
            seen = unlocked;

            while (true)
            {
                yield return Quiet();
                // Only the questions that still matter: nothing about what you've already found or opened.
                var open = new System.Collections.Generic.List<int>();
                for (int i = 0; i < Mathf.Clamp(unlocked, 0, hints.Length); i++)
                    if (!HintDone(hints[i].question)) open.Add(i);
                int count = open.Count;
                var options = new string[count + 2];
                for (int i = 0; i < count; i++) options[i] = hints[open[i]].question;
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
                    Interloper(hints[open[picked]].answer);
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
            bool urgent = RealityEssenceQuest.HasUrgentMessage;
            if (Online && (HasNews || urgent) && !Reported && !IsCopy && cam != null && Time.time >= nextPing &&
                Vector3.Distance(cam.transform.position, transform.position) < (urgent ? 14f : 9f))
            {
                nextPing = Time.time + (urgent ? Random.Range(9f, 12f) : Random.Range(20f, 30f));
                GameAudio.Notification(transform.position);
            }

            // Off until the call is over, then flashing while there's something new to ask, then a slow glow; black once reported.
            if (Online && unlocked == 0 && !IsCopy && hints != null && hints.Length > 0) unlocked = 1;
            float level;
            bool off = Reported || !Online;
            if (off) level = 0f;
            else if (urgent) level = 0.55f + 0.45f * Mathf.Sin(Time.time * 2.2f);   // a slow, steady pulse
            else if (HasNews) level = Mathf.Repeat(Time.time, 0.9f) < 0.45f ? 1f : 0.15f;
            else level = 0.6f + 0.25f * Mathf.Sin(Time.time * 2f);

            Color c = off ? new Color(0.02f, 0.02f, 0.02f) : Color.Lerp(new Color(0.02f, 0.08f, 0.03f), urgent ? new Color(0.75f, 1f, 0.95f) : green, level);
            screen.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_EmissionColor", c * (off ? 0f : 1.6f));
            screen.SetPropertyBlock(block);
            if (glow != null) glow.intensity = off ? 0f : level * (urgent ? 1.1f : 0.8f);
        }

        /// <summary>
        /// Whether a hint is out of date: you've already done what it's about. Matched by its question, so it still
        /// works with the questions as they're set in the Inspector.
        /// </summary>
        static bool HintDone(string question)
        {
            string q = (question ?? "").ToLowerInvariant();
            bool T(string id) => Inventory.IsTaken(id);
            if (q.Contains("master key")) return T("master_key");
            if (q.Contains("supervisor")) return T("master_key") || DoorLock.All.Exists(d => d != null && d.IsOpen && (d.requiredItem == "gold_key" || d.requiredItem == "silver_key"));
            if (q.Contains("silver") || q.Contains("gold")) return T("silver_key") && T("gold_key");
            if (q.Contains("keycard")) return T("keycard");
            if (q.Contains("lewy")) return T("lewy_key");
            if (q.Contains("conference")) return Lever.IsPulled;
            if (q.Contains("private office")) return Keypad.Solved;
            return false;
        }

        void Interloper(string[] lines)
        {
            // Once the Master Key is gone from his desk, the Supervisor is pressing down on everything. Even this line.
            float amount = 0f;
            if (MasterKeyEvent.KeyTaken && !RealityEssenceQuest.HoldingEssenceStep)
                amount = RealityEssenceQuest.Current >= RealityEssenceQuest.Step.DoorOpen ? 0.05f : 0.08f + 0.04f * Mathf.Max(0, RealityDistortion.Stage);
            else if (RealityEssenceQuest.HoldingEssenceStep)
                amount = 0.05f;   // the Essence is pulling things apart: he's breaking up, but you can still follow him
            if (amount > 0f)
            {
                lines = Corrupt(lines, amount);
                GameAudio.Static(transform.position, 0.6f, 0.25f);
            }
            Dialogue.TriggerSay(lines, speakerName, false);
        }

        static readonly string Glitch = "#%&*/\\|=+?";
        static readonly string[] Keep = { "door", "three", "essence", "key", "maintenance", "exit", "times" };

        /// <summary>His words breaking up: letters scrambled, words cut off or stuttered. The important ones always get through.</summary>
        static string[] Corrupt(string[] lines, float amount)
        {
            var result = new string[lines.Length];
            for (int l = 0; l < lines.Length; l++)
            {
                var words = lines[l].Split(' ');
                for (int w = 0; w < words.Length; w++)
                {
                    string word = words[w];
                    string lower = word.ToLowerInvariant();
                    bool keep = word.Length < 3;
                    foreach (var k in Keep) if (lower.Contains(k)) keep = true;
                    if (keep || Random.value > amount) continue;
                    float kind = Random.value;
                    if (kind < 0.45f)
                    {
                        var c = word.ToCharArray();
                        int n = Mathf.Max(1, c.Length / 3);
                        for (int i = 0; i < n; i++) { int at = Random.Range(0, c.Length); if (char.IsLetter(c[at])) c[at] = Glitch[Random.Range(0, Glitch.Length)]; }
                        words[w] = new string(c);
                    }
                    else if (kind < 0.75f) words[w] = word.Substring(0, 1) + "-" + word.Substring(0, 1) + "-" + word;
                    else words[w] = "--";
                }
                result[l] = string.Join(" ", words);
            }
            return result;
        }

        static IEnumerator Quiet()
        {
            yield return new WaitUntil(() => !Dialogue.IsOpen && !Choice.IsOpen);
        }
    }
}
