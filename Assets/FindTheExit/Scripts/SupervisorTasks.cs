using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A simple version of the Supervisor's tasks (a plan / prototype, not in the scene yet).
    ///
    /// 1. PRINTING: the Supervisor asks you to print a document. Find the printer, hold some paper,
    ///    press E on the printer to load it, then press E to print 3 pages. The Supervisor is happy.
    /// 2. THE PHONE: a phone rings in Mart's office. Answer it. A stranger asks if you want to escape.
    ///      1 = Yes -> they tell you about the Master Key in the Supervisor's office. The Supervisor is unhappy.
    ///      2 = No  -> you hang up. The Supervisor is happy.
    /// 3. THE QUESTION: the Supervisor asks who was on the phone.
    ///      1 = Tell the truth -> trust goes up a lot. He cuts off the caller.
    ///      2 = Lie ("Nobody") -> he knows you're lying. Trust goes down.
    ///
    /// "trust" is a number that goes up when the Supervisor is happy and down when he isn't.
    /// </summary>
    public class SupervisorTasks : MonoBehaviour
    {
        [Header("Things in the level")]
        public Transform printer;
        public Transform phone;              // the telephone in Mart's office
        public AudioSource ringSound;        // optional: the ringing

        [Header("Settings")]
        public string paperItemId = "paper"; // the item you have to be holding
        public int pagesToPrint = 3;

        [Header("How much the Supervisor trusts you")]
        public int trust = 0;

        // Which part of the task we're on.
        enum Step { FindPrinter, Printing, PhoneRinging, EscapeQuestion, WhoWasIt, Done }
        Step step = Step.FindPrinter;
        int pagesPrinted = 0;

        void Start()
        {
            Supervisor("Employee! I need this document printed.",
                       "Find the printer, load some paper, and print it. Chop chop.");
        }

        void Update()
        {
            if (Dialogue.IsOpen) return;   // wait for whoever is talking to finish
            bool pressedE = Input.GetKeyDown(KeyCode.E);
            bool pressed1 = Input.GetKeyDown(KeyCode.Alpha1);
            bool pressed2 = Input.GetKeyDown(KeyCode.Alpha2);

            switch (step)
            {
                case Step.FindPrinter:
                    if (pressedE && LookingAt(printer)) LoadPaper();
                    break;

                case Step.Printing:
                    if (pressedE && LookingAt(printer)) PrintPage();
                    break;

                case Step.PhoneRinging:
                    if (pressedE && LookingAt(phone)) AnswerPhone();
                    break;

                case Step.EscapeQuestion:
                    if (pressed1) StartCoroutine(SaidYes());
                    if (pressed2) StartCoroutine(SaidNo());
                    break;

                case Step.WhoWasIt:
                    if (pressed1) StartCoroutine(ToldTheTruth());
                    if (pressed2) StartCoroutine(Lied());
                    break;
            }
        }

        // ------------------------------------------------------------------ 1. printing

        void LoadPaper()
        {
            if (Inventory.Instance != null && Inventory.Instance.Has(paperItemId))
            {
                Inventory.Instance.Consume(paperItemId);
                You("I put the paper in the printer.");
                step = Step.Printing;
            }
            else
            {
                You("The printer is empty. I need to find some paper.");
            }
        }

        void PrintPage()
        {
            pagesPrinted++;
            You("*whirr* Page " + pagesPrinted + " of " + pagesToPrint + ".");
            if (pagesPrinted < pagesToPrint) return;

            trust += 1;
            Supervisor("Excellent work! See? You can be useful.",
                       "...Is that a phone ringing? It's coming from Mart's office.",
                       "Well? Go and answer it.");
            step = Step.PhoneRinging;
            if (ringSound != null) ringSound.Play();
        }

        // ------------------------------------------------------------------ 2. the phone call

        void AnswerPhone()
        {
            if (ringSound != null) ringSound.Stop();
            Caller("Hello? Can you hear me? Listen, I don't have long.",
                   "You're stuck in there, aren't you? Same as I was.",
                   "Do you want to get out?   [1] Yes   [2] No");
            step = Step.EscapeQuestion;
        }

        IEnumerator SaidYes()
        {
            step = Step.Done;   // (stops the keys being pressed twice)
            trust -= 1;
            Caller("Then listen carefully.",
                   "Get into the Supervisor's office. He keeps a Master Key in there.",
                   "That key opens the way out. Don't let him know I called.");
            yield return new WaitUntil(() => !Dialogue.IsOpen);
            Supervisor("You were on that phone for a long time, employee.",
                       "I don't like it when you take so long. I don't like it at all.");
            yield return AskWhoItWas();
        }

        IEnumerator SaidNo()
        {
            step = Step.Done;
            trust += 1;
            You("No. I'm hanging up.");
            yield return new WaitUntil(() => !Dialogue.IsOpen);
            Supervisor("Good. Phones are a distraction. Back to work.");
            yield return AskWhoItWas();
        }

        // ------------------------------------------------------------------ 3. who was it?

        IEnumerator AskWhoItWas()
        {
            yield return new WaitUntil(() => !Dialogue.IsOpen);
            Supervisor("Oh, and before you go... who was on the phone?   [1] Tell the truth   [2] \"Nobody.\"");
            step = Step.WhoWasIt;
        }

        IEnumerator ToldTheTruth()
        {
            step = Step.Done;
            trust += 2;
            You("Someone who said they used to work here. They wanted me to escape.");
            yield return new WaitUntil(() => !Dialogue.IsOpen);
            Supervisor("Thank you for your honesty, employee. That's what I like to see.",
                       "Don't worry. I'll cut all connection with this person.");
        }

        IEnumerator Lied()
        {
            step = Step.Done;
            trust -= 1;
            You("Nobody. Wrong number.");
            yield return new WaitUntil(() => !Dialogue.IsOpen);
            Supervisor("Nobody?",
                       "...I know when you're lying to me, employee.",
                       "I'm very disappointed.");
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Is the player looking at this object (close enough to use it)?</summary>
        bool LookingAt(Transform thing)
        {
            if (thing == null) return false;
            var hit = Interactable.LookHit(2.3f, QueryTriggerInteraction.Collide);
            return hit.HasValue && hit.Value.collider.transform.IsChildOf(thing);
        }

        void Supervisor(params string[] lines) => Dialogue.EntitySay(lines);
        void You(params string[] lines) => Dialogue.Say(lines, "YOU");
        void Caller(params string[] lines) => Dialogue.Say(lines, "VOICE ON THE PHONE");
    }
}
