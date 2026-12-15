using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Once you've opened the conference room (the lever in Nick's office) and walked into it, the Supervisor
    /// finishes telling you you shouldn't be in there, then a few seconds later decides that since you've found it
    /// you might as well get it ready for a meeting:
    ///  • arrange the chairs: they've been pushed about; press E on each one to tuck it back in,
    ///  • turn on the projector: press E on it,
    ///  • clean up: press E on each coffee stain and crumpled paper.
    /// When it's all done he's very pleased (trust +2). The chairs go back exactly where they were in the scene.
    /// </summary>
    public class ConferencePrepTask : MonoBehaviour
    {
        public static ConferencePrepTask Instance { get; private set; }

        [Tooltip("The conference room in the real level (not the loop copy).")]
        public Transform room;
        public Transform projector;
        [Tooltip("The picture on the whiteboard and the projector's light (hidden until it's switched on).")]
        public GameObject projection;
        [Tooltip("The coffee stains and crumpled paper (hidden until he asks).")]
        public GameObject mess;

        [Tooltip("Seconds after he's finished his \"you shouldn't be in here\" speech before he gives you the job.")]
        public float delayAfterEntering = 4f;

        [TextArea] public string[] askLinesInRoom =
        {
            "...Actually. Since you've found it anyway, you might as well make yourself useful.",
            "There's a very important meeting soon, and I need this room ready.",
            "Arrange the chairs properly, turn on the projector, and clean up that mess. It's a disgrace in here."
        };
        [TextArea] public string[] doneLines =
        {
            "Look at that. Chairs straight, projector on, not a crumb in sight.",
            "You've really outdone yourself, employee. I'm very, very pleased with you."
        };

        enum State { Waiting, Asked, Done }
        State state = State.Waiting;
        bool starting;
        readonly List<ConferenceChair> chairs = new List<ConferenceChair>();
        int messTotal;
        GUIStyle style;

        public bool Active => state == State.Asked;
        /// <summary>You're in the room and he's about to give you the job.</summary>
        public bool Starting => starting && state == State.Waiting;
        public bool IsDone => state == State.Done;
        public bool ProjectorOn { get; private set; }

        void Awake() => Instance = this;

        void Update()
        {
            if (state == State.Waiting && !starting && Lever.IsPulled) StartCoroutine(Ask());
        }

        IEnumerator Ask()
        {
            starting = true;
            // Nothing happens until you've actually walked into the conference room.
            var player = FindObjectOfType<FirstPersonController>();
            var floors = room != null ? AreaTalk.FloorBounds(room, "") : new List<Bounds>();
            yield return new WaitUntil(() => player == null || floors.Count == 0 || floors.Any(b => b.Contains(player.transform.position)));

            // Let him finish "you've found the conference room... you shouldn't be here" first.
            yield return null;
            var talk = AreaTalk.For(room);
            yield return new WaitUntil(() => talk == null || talk.EnterSpeechDone);
            yield return Quiet();
            yield return new WaitForSeconds(delayAfterEntering);
            // ...and anything else that's going on (the phone call, The Interloper...).
            yield return Quiet();
            MessUpRoom();
            state = State.Asked;
            Dialogue.TriggerSay(askLinesInRoom, "", true);
        }

        void MessUpRoom()
        {
            if (room == null) return;
            var floors = room.GetComponentsInChildren<Renderer>().Where(r => r.name.Contains("Floor")).ToList();
            var table = room.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Conference table");
            Vector3 middle = table != null ? Bounds(table).center : room.position;
            Bounds inside = floors.Count > 0 ? floors[0].bounds : new Bounds(middle, Vector3.one * 100f);
            foreach (var f in floors) inside.Encapsulate(f.bounds);
            inside.Expand(new Vector3(-1f, 0f, -1f));

            var rnd = new System.Random();
            foreach (var t in room.GetComponentsInChildren<Transform>())
            {
                if (t.name != "office_chair" && t.name != "standard_office_chair_1") continue;
                var chair = t.gameObject.AddComponent<ConferenceChair>();
                // Pushed out from the table, slid sideways and turned, but still inside the room.
                Vector3 away = t.position - middle;
                away.y = 0f;
                away = away.sqrMagnitude > 0.001f ? away.normalized : Vector3.forward;
                Vector3 side = Vector3.Cross(Vector3.up, away);
                Vector3 to = t.position + away * (0.35f + (float)rnd.NextDouble() * 0.3f) + side * ((float)rnd.NextDouble() - 0.5f) * 0.5f;
                to.x = Mathf.Clamp(to.x, inside.min.x, inside.max.x);
                to.z = Mathf.Clamp(to.z, inside.min.z, inside.max.z);
                float turn = (35f + (float)rnd.NextDouble() * 80f) * (rnd.Next(2) == 0 ? -1f : 1f);
                chair.MessUp(to, Quaternion.Euler(0f, turn, 0f) * t.rotation);
                chairs.Add(chair);
            }

            if (mess != null)
            {
                mess.SetActive(true);
                messTotal = mess.GetComponentsInChildren<ConferenceMess>().Length;
            }
            if (projector != null && projector.GetComponent<ConferenceProjector>() == null)
                projector.gameObject.AddComponent<ConferenceProjector>();
        }

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        int ChairsDone => chairs.Count(c => c.Tidy);
        int MessLeft => mess != null ? mess.GetComponentsInChildren<ConferenceMess>().Length : 0;

        public void TurnOnProjector()
        {
            ProjectorOn = true;
            if (projection != null) projection.SetActive(true);
            Changed();
        }

        /// <summary>Called whenever a chair is tucked in, something is cleaned or the projector goes on.</summary>
        public void Changed()
        {
            if (state != State.Asked) return;
            if (ChairsDone < chairs.Count || MessLeft > 0 || !ProjectorOn) return;
            state = State.Done;
            StartCoroutine(Finished());
        }

        static IEnumerator Quiet()
        {
            yield return new WaitUntil(() => !Dialogue.IsOpen && !Choice.IsOpen && !HelperComputer.Chatting &&
                                             (PrintAndPhoneTask.Instance == null || !PrintAndPhoneTask.Instance.Busy));
        }

        IEnumerator Finished()
        {
            yield return new WaitForSeconds(1f);
            yield return new WaitUntil(() => !Dialogue.IsOpen && !Choice.IsOpen);
            PrintAndPhoneTask.AddTrust(2);
            Dialogue.TriggerSay(doneLines, "", true);
        }

        // The checklist at the top left of the screen (under the trash counter).
        void OnGUI()
        {
            if (state != State.Asked || Event.current.type != EventType.Repaint) return;
            if (style == null) style = new GUIStyle(GUI.skin.label) { font = Resources.Load<Font>("Fonts/MAIN FONT"), alignment = TextAnchor.MiddleLeft };
            float s = Screen.height / 720f;
            style.fontSize = Mathf.RoundToInt(18 * s);
            var box = new Rect(20 * s, 68 * s, 230 * s, 112 * s);
            GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.06f, 0.065f, 0.075f, 0.62f), 0f, 6 * s);
            string[] lines =
            {
                "Conference room",
                Tick(ChairsDone >= chairs.Count) + "Chairs  " + ChairsDone + " / " + chairs.Count,
                Tick(ProjectorOn) + "Projector  " + (ProjectorOn ? "on" : "off"),
                Tick(MessLeft == 0) + "Mess  " + (messTotal - MessLeft) + " / " + messTotal,
            };
            for (int i = 0; i < lines.Length; i++)
            {
                style.normal.textColor = i == 0 ? new Color(0.7f, 0.68f, 0.62f) : new Color(0.92f, 0.9f, 0.84f);
                GUI.Label(new Rect(box.x + 12 * s, box.y + 6 * s + i * 25 * s, box.width, 25 * s), lines[i], style);
            }
        }

        static string Tick(bool done) => done ? "[x] " : "[  ] ";
    }
}
