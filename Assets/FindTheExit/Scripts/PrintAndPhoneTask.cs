using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The Supervisor's next jobs, on the loop after the trash job is over:
    ///
    /// 1. PRINTING. He wants a document printed. Find the printer, hold the printer paper and press E on the
    ///    printer to load it, then print the pages. He's pleased (trust +1).
    /// 2. THE PHONE. Once the lever in Nick's office has been pulled (or 10 seconds after the private offices are
    ///    open, if you leave the lever alone), a phone rings in Mart's office and he tells you to answer it. He can't hear the call.
    ///    A stranger asks if you want to escape:
    ///      Yes -> they tell you about the Master Key in the Supervisor's office. He's unhappy you took so long (trust -1).
    ///      No  -> you hang up. He's pleased (trust +1).
    /// 3. WHO WAS IT? He asks who was on the phone:
    ///      The truth -> he trusts you more (trust +2) and cuts the line.
    ///      "Nobody"  -> he knows you're lying (trust -1).
    /// </summary>
    public class PrintAndPhoneTask : MonoBehaviour
    {
        public static PrintAndPhoneTask Instance { get; private set; }

        /// <summary>How much the Supervisor trusts you (goes up when he's happy with you, down when he isn't).</summary>
        public static int Trust { get; private set; }

        /// <summary>True during the phone call: the Supervisor doesn't know about it, so he stays quiet.</summary>
        public static bool OnTheCall { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Trust = 0; OnTheCall = false; }

        public Printer printer;
        public Telephone phone;
        [Tooltip("If there's no trash job, he asks on this loop instead.")]
        public int fallbackLoop = 5;
        [Tooltip("Seconds the phone rings before he tells you off for ignoring it.")]
        public float phonePatience = 90f;
        [Tooltip("The phone rings once you've pulled the lever, or spent this many seconds in the private offices.")]
        public float privateOfficeSeconds = 15f;

        [TextArea] public string[] askLines =
        {
            "Employee. I have a very important document that needs printing.",
            "There's a printer around here somewhere. It'll need paper, of course. Find some.",
            "Three copies. Don't keep me waiting."
        };
        [TextArea] public string[] printedLines =
        {
            "Three copies, neatly printed. Wonderful.",
            "You see? Do as you're told and everyone stays happy."
        };
        [TextArea] public string[] phoneLines =
        {
            "...Is that a phone ringing?",
            "It's coming from Mart's office, in the private offices.",
            "Well? Don't just stand there. Answer it."
        };
        [TextArea] public string[] ignoredPhoneLines = { "That phone is still ringing, employee. I said answer it." };
        [TextArea] public string[] callerLines =
        {
            "Hello? Hello, can you hear me? Thank god.",
            "Listen, I don't have long. Don't say my name, he might be listening.",
            "You're stuck in there, aren't you? Going round and round. Same as I was."
        };
        [TextArea] public string[] escapeHintLines =
        {
            "Then listen carefully.",
            "His office. It's right behind the windows of the room you woke up in. You'll see it, sooner or later.",
            "He keeps a Master Key in there. It opens every door in that place. Even the real way out.",
            "Find it. And whatever you do, don't tell him I called.",
            "*click*"
        };
        [TextArea] public string[] hungUpLines = { "No. I'm not doing this. *click*" };
        [TextArea] public string[] unhappyLines =
        {
            "That was a very long phone call, employee.",
            "I asked you to answer the phone, not to chat. I expected you to handle that better."
        };
        [TextArea] public string[] happyLines =
        {
            "Short and sweet. Good.",
            "Phones are a distraction. You handled that perfectly."
        };
        [TextArea] public string[] whoLines = { "Oh, and before you go back to work... who was on the phone?" };
        [TextArea] public string[] truthLines = { "Someone who said they used to work here. They told me I could escape." };
        [TextArea] public string[] trustLines =
        {
            "...Thank you for your honesty, employee. That's exactly what I like to see.",
            "Don't worry about them. I'll cut all connection with this person.",
            "They won't be bothering you again."
        };
        [TextArea] public string[] lieLines = { "Nobody. Wrong number." };
        [TextArea] public string[] liarLines =
        {
            "Nobody?",
            "...I know when you're lying to me, employee.",
            "I'm very, very disappointed in you."
        };

        enum State { Waiting, Printing, PhoneRinging, OnThePhone, Done }
        State state = State.Waiting;
        float ringTimer;
        bool nagged;

        public bool WantsPrinting => state == State.Printing;
        /// <summary>The phone call (and his questions after it) is over.</summary>
        public bool CallOver => state == State.Done;
        /// <summary>The phone is ringing or you're in the middle of the call and its questions.</summary>
        public bool Busy => state == State.PhoneRinging && phone != null && phone.Ringing || state == State.OnThePhone;

        /// <summary>Makes the Supervisor trust you more (or less, with a minus number).</summary>
        public static void AddTrust(int amount)
        {
            Trust += amount;
            Debug.Log("[Find The Exit] The Supervisor's trust in you is now " + Trust + ".");
        }
        public bool LineCut { get; private set; }
        /// <summary>You told him the truth about who was on the phone (which means you did the printing and took the call too).</summary>
        public bool ToldTruth => LineCut;

        void Awake() => Instance = this;
        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        void OnLooped(int loops)
        {
            if (state != State.Waiting) return;
            var trash = TrashTask.Instance;
            bool ready = trash != null ? trash.IsFinished : LevelLoop.LoopNumber >= fallbackLoop;
            if (ready) StartCoroutine(AskToPrint());
        }

        IEnumerator AskToPrint()
        {
            state = State.Printing;
            yield return new WaitForSeconds(2f);
            yield return Quiet();
            Supervisor(askLines);
        }

        /// <summary>Called by the printer when the last page is out.</summary>
        public void PrintingDone()
        {
            if (state == State.Printing) StartCoroutine(PhoneRings(true));
        }

        /// <summary>Seconds you've spent inside the private offices (all game).</summary>
        float inPrivateOffices;
        System.Collections.Generic.List<Bounds> privateFloors;
        FirstPersonController you;

        /// <summary>The phone's cue: the lever's been pulled, or you've been in the private offices a while.</summary>
        bool TimeToRing => Lever.IsPulled || inPrivateOffices >= privateOfficeSeconds;

        void TrackPrivateOffices()
        {
            if (privateFloors == null)
            {
                privateFloors = new System.Collections.Generic.List<Bounds>();
                var loop = FindObjectOfType<LevelLoop>();
                var root = loop != null && loop.level != null ? loop.level.Find("Private Offices") : null;
                if (root != null) privateFloors = AreaTalk.FloorBounds(root, "");
            }
            if (you == null) you = FindObjectOfType<FirstPersonController>();
            if (you == null || FirstPersonController.InputBlocked) return;
            var fpc = you;
            foreach (var b in privateFloors)
                if (b.Contains(fpc.transform.position)) { inPrivateOffices += Time.deltaTime; return; }
        }

        IEnumerator PhoneRings(bool printed)
        {
            state = State.PhoneRinging;
            if (printed)
            {
                Trust += 1;
                yield return Quiet();
                Supervisor(printedLines);
                yield return Quiet();
            }
            // The phone rings once the lever has been pulled (straight away if it already has), or once you've been
            // in the private offices for a while.
            while (!TimeToRing) yield return null;
            yield return new WaitForSeconds(1.5f);
            yield return Quiet();
            if (phone != null) phone.StartRinging();
            yield return new WaitForSeconds(1.2f);
            Supervisor(phoneLines);
            ringTimer = 0f;
        }

        void Update()
        {
            TrackPrivateOffices();
            // The cue can come before the printing's done: the phone rings anyway.
            if ((state == State.Waiting || state == State.Printing) && TimeToRing) StartCoroutine(PhoneRings(false));
            if (state != State.PhoneRinging || phone == null || !phone.Ringing || Dialogue.IsOpen) return;
            ringTimer += Time.deltaTime;
            if (!nagged && ringTimer > phonePatience)
            {
                nagged = true;
                Supervisor(ignoredPhoneLines);
            }
        }

        /// <summary>Called by the telephone when you pick it up.</summary>
        public void PhoneAnswered()
        {
            if (state == State.PhoneRinging) StartCoroutine(TheCall());
        }

        IEnumerator TheCall()
        {
            state = State.OnThePhone;
            OnTheCall = true;

            // The stranger. He can't hear any of this.
            Caller(callerLines);
            int escape = -1;
            yield return Quiet();
            Choice.Ask("Do you want to escape?", "Yes. Get me out of here.", "No. (Hang up.)", picked => escape = picked);
            yield return new WaitUntil(() => escape >= 0);

            if (escape == 0)
            {
                Trust -= 1;
                Caller(escapeHintLines);
                yield return Quiet();
                OnTheCall = false;
                yield return new WaitForSeconds(1f);
                Supervisor(unhappyLines);
            }
            else
            {
                Trust += 1;
                You(hungUpLines);
                yield return Quiet();
                OnTheCall = false;
                yield return new WaitForSeconds(1f);
                Supervisor(happyLines);
            }

            // Who was it?
            yield return Quiet();
            Supervisor(whoLines);
            int answer = -1;
            yield return Quiet();
            Choice.Ask("Who was on the phone?", "Tell him the truth.", "\"Nobody.\" (Lie.)", picked => answer = picked);
            yield return new WaitUntil(() => answer >= 0);

            if (answer == 0)
            {
                Trust += 2;
                You(truthLines);
                yield return Quiet();
                Supervisor(trustLines);
                LineCut = true;
            }
            else
            {
                Trust -= 1;
                You(lieLines);
                yield return Quiet();
                Supervisor(liarLines);
            }
            state = State.Done;
            Debug.Log("[Find The Exit] The Supervisor's trust in you is now " + Trust + ".");
        }

        /// <summary>The private offices' keypad has been solved (the door to them is open).</summary>
        static bool PrivateOfficesOpen()
        {
            foreach (var k in Keypad.All)
                if (k != null && k.IsSolved && k.door != null && k.door.name.StartsWith("Private offices door") && !GameAudio.InCopy(k.door))
                    return true;
            return false;
        }

        static IEnumerator Quiet()
        {
            yield return new WaitUntil(() => !Dialogue.IsOpen && !Choice.IsOpen);
        }

        static void Supervisor(string[] lines) => Dialogue.TriggerSay(lines, "", true);
        static void You(string[] lines) => Dialogue.TriggerSay(lines, "YOU", false);
        static void Caller(string[] lines) => Dialogue.TriggerSay(lines, "VOICE ON THE PHONE", false);
    }
}
