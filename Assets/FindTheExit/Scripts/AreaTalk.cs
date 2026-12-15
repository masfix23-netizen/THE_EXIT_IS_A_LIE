using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The Supervisor talks when you walk into an area, now and then when you mess with things in it,
    /// and (optionally) if you hang around in it too long. The area is wherever its floors are.
    /// Added automatically when the game starts to the abandoned department, the private (senior staff)
    /// offices and the conference room; edit the lines on those objects in Play mode or add your own.
    /// </summary>
    public class AreaTalk : MonoBehaviour
    {
        [TextArea] public string[] enterLines;
        [Tooltip("Said one at a time, now and then, when you use or pick up things in here.")]
        [TextArea] public string[] touchLines;
        [Tooltip("Said once if you're still in here this many seconds after walking in (0 = never).")]
        public float lingerSeconds = 0f;
        [TextArea] public string[] lingerLines;
        [Tooltip("Floors under a child with this name belong to a different area.")]
        public string notUnder = "";

        readonly List<Bounds> floors = new List<Bounds>();
        readonly Queue<string[]> toSay = new Queue<string[]>();
        Transform player;
        bool entered, lingered;
        float enteredAt, lastTouchTalk = -999f;
        int touchIndex;
        static bool lingerSaid;   // the "go back to work" speech only happens once, wherever you linger

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => lingerSaid = false;

        // ------------------------------------------------------------------ the areas and what he says

        static readonly string[] GoBackToWork =
        {
            "Maybe you should go back to work, employee.",
            "I promise to give you a raise if you do.",
            "Maybe even let you feel the soothing feeling of grass, if you're lucky."
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoAdd()
        {
            Add("Abandoned Department", "Private Offices",
                new[]
                {
                    "You just keep finding things you're not supposed to, don't you?",
                    "Though this is nothing more than an abandoned department.",
                    "It just wasn't working well, so I decided to just... block it."
                },
                new[]
                {
                    "Must you touch everything? That belonged to people who... no longer work here.",
                    "I'd leave that alone. Nobody has cleaned in here for years.",
                    "Snooping, are we? I'll be noting that in your performance review."
                }, 0f, null);

            Add("Private Offices", "",
                new[]
                {
                    "Ah... I see you've found our senior staff offices.",
                    "Those belong to some of our most valuable employees.",
                    "Now please leave them be, as they are very busy and have much to do...",
                    "...none of which involves speaking with any low level staff."
                },
                new[]
                {
                    "Put that down. That is senior staff property.",
                    "Do you have any idea how important that is? No. Of course you don't."
                }, 30f, GoBackToWork);

            Add("Conference Room", "",
                new[]
                {
                    "You've made it to the conference room, where most big decisions get made.",
                    "Unfortunately, you're not a high enough rank to be able to be here, so you need to leave.",
                    "You wouldn't want to get fired now, would you?"
                },
                new[]
                {
                    "Please don't fiddle with the furniture. Decisions were made in that chair.",
                    "Every second you spend in here is a second you're not working."
                }, 30f, GoBackToWork);

            Add("Observation Room", "",
                new[]
                {
                    "...oh. You found the observation room.",
                    "This is where I keep an eye on everyone. For safety. And productivity. Mostly productivity.",
                    "Don't touch the monitors, employee. And whatever you see on them... is perfectly normal."
                },
                new[]
                {
                    "Those buttons are not toys. Well... most of them aren't.",
                    "Stop looking at the cameras. The cameras look at you, not the other way round.",
                    "Yes, that one is you. Wave if you like. I'm watching."
                }, 30f, GoBackToWork);

            Add("Supervisor's Office", "",
                new[]
                {
                    "...",
                    "So. You've made it all the way to my office.",
                    "I'll admit, I didn't think you would. Most employees just... keep working.",
                    "Leave my office, do not touch anything."
                },
                new[]
                {
                    "That's mine.",
                    "Put that back exactly where you found it.",
                    "Careful. Everything in here is worth more than your salary."
                }, 0f, null);
        }

        static void Add(string rootName, string notUnder, string[] enter, string[] touch, float linger, string[] lingerLines)
        {
            foreach (var t in FindObjectsOfType<Transform>())
            {
                if (t.name != rootName || t.GetComponentInParent<LevelLoopCopy>() != null || t.GetComponent<AreaTalk>() != null) continue;
                var a = t.gameObject.AddComponent<AreaTalk>();
                a.enterLines = enter; a.touchLines = touch; a.lingerSeconds = linger; a.lingerLines = lingerLines; a.notUnder = notUnder;
                return;
            }
        }

        // ------------------------------------------------------------------ running

        void Start()
        {
            var fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null) player = fpc.transform;

            floors.AddRange(FloorBounds(transform, notUnder));
        }

        /// <summary>
        /// The space above an area's floors (the floors under root, except those under its child called notUnder).
        /// Also used by the game's audio to know which area you're in.
        /// </summary>
        public static List<Bounds> FloorBounds(Transform root, string notUnder)
        {
            var list = new List<Bounds>();
            Transform skip = string.IsNullOrEmpty(notUnder) ? null : root.Find(notUnder);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))   // (true): rooms that appear later are hidden at first
            {
                if (!r.name.Contains("Floor") || (skip != null && r.transform.IsChildOf(skip))) continue;
                var b = r.bounds;
                var mf = r.GetComponent<MeshFilter>();
                if (b.size == Vector3.zero && mf != null && mf.sharedMesh != null)   // hidden objects report no bounds
                {
                    var mb = mf.sharedMesh.bounds;
                    b = new Bounds(r.transform.TransformPoint(mb.center), Vector3.zero);
                    for (int i = 0; i < 8; i++)
                        b.Encapsulate(r.transform.TransformPoint(mb.center + Vector3.Scale(mb.extents,
                            new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                }
                b.SetMinMax(b.min - Vector3.up * 0.5f, new Vector3(b.max.x, b.max.y + 3f, b.max.z));
                list.Add(b);
            }
            return list;
        }

        void OnEnable()
        {
            Interactable.Used += OnTouched;
            Inventory.PickedUp += OnPickedUp;
        }

        void OnDisable()
        {
            Interactable.Used -= OnTouched;
            Inventory.PickedUp -= OnPickedUp;
        }

        void OnTouched(Interactable thing) => Touched(thing.transform.position);
        void OnPickedUp(Pickup thing) => Touched(thing.transform.position);

        /// <summary>The phone is ringing, you're on it, or he's still asking about it: hold everything until it's over.</summary>
        static bool PhoneBusy => PrintAndPhoneTask.Instance != null && PrintAndPhoneTask.Instance.Busy;
        /// <summary>He asked you to get the conference room ready, so no telling you off for being in there or touching the chairs.</summary>
        bool PrepJobHere => ConferencePrepTask.Instance != null && ConferencePrepTask.Instance.room == transform &&
                            (ConferencePrepTask.Instance.Active || ConferencePrepTask.Instance.Starting);

        /// <summary>You've walked into this area and everything he says when you do has been said.</summary>
        public bool EnterSpeechDone => entered && toSay.Count == 0 && !Dialogue.IsOpen;

        /// <summary>The area talk on this object (the real level, not the loop copy), if there is one.</summary>
        public static AreaTalk For(Transform root) => root != null ? root.GetComponent<AreaTalk>() : null;

        void Touched(Vector3 where)
        {
            if (PrintAndPhoneTask.OnTheCall || PhoneBusy || HelperComputer.Chatting || PrepJobHere) return;   // he doesn't know about these
            if (!entered || touchLines == null || touchIndex >= touchLines.Length) return;
            if (!Inside(where) && !Inside(player.position)) return;
            if (Time.time - lastTouchTalk < 25f) return;   // not every single time
            lastTouchTalk = Time.time;
            toSay.Enqueue(new[] { touchLines[touchIndex++] });
        }

        void Update()
        {
            if (player == null || floors.Count == 0 || Apartment.Active || PrintAndPhoneTask.OnTheCall || HelperComputer.Chatting || EndingCutscene.Playing) return;
            bool phoneBusy = PhoneBusy;   // still notice you walking in and hanging about, but say it once the call is over

            if (!entered && Inside(player.position))
            {
                entered = true;
                enteredAt = Time.time;
                lastTouchTalk = Time.time;
                if (enterLines != null && enterLines.Length > 0) toSay.Enqueue(enterLines);
            }

            if (entered && !lingered && !lingerSaid && lingerSeconds > 0f && lingerLines != null &&
                Time.time - enteredAt > lingerSeconds && Inside(player.position) && !PrepJobHere)
            {
                lingered = lingerSaid = true;
                toSay.Enqueue(lingerLines);
            }

            // One speech at a time.
            if (toSay.Count > 0 && !phoneBusy && !Dialogue.IsOpen && !Choice.IsOpen) Dialogue.TriggerSay(toSay.Dequeue(), "", true);
        }

        bool Inside(Vector3 p)
        {
            foreach (var b in floors) if (b.Contains(p)) return true;
            return false;
        }
    }
}
