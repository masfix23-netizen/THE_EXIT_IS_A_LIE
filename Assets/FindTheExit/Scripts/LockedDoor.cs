using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A door that won't open. Look at it from close by and the E prompt appears; press E and it rattles
    /// in its frame and a line of dialogue shows. Put this on the hinge; the panel (with a collider) is a child.
    /// </summary>
    public class LockedDoor : MonoBehaviour
    {
        public KeyCode key = KeyCode.E;
        [Tooltip("How far away you can try the door from.")]
        public float reach = 2.3f;
        [Tooltip("World direction from the door into the room it's seen from (it rattles towards that side).")]
        public Vector3 roomSide = Vector3.forward;
        public string message = "It seems to be locked.";

        Quaternion closedRot;
        float rattle, promptPop, sign = 1f;
        bool lookedAt, isCopy;
        Camera cam;
        static Texture2D keyIcon;

        void Awake()
        {
            closedRot = transform.localRotation;
            isCopy = GetComponentInParent<LevelLoopCopy>() != null;
            // A positive turn of the hinge moves the free edge towards -forward.
            sign = Vector3.Dot(-transform.forward, roomSide) > 0f ? 1f : -1f;
        }

        void Start()
        {
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");
        }

        void Update()
        {
            if (isCopy) return;
            if (cam == null) cam = Camera.main;

            lookedAt = IsLookedAt();
            if (lookedAt && Input.GetKeyDown(GameSettings.Interact) && !Dialogue.IsOpen)
            {
                rattle = 1f;
                Dialogue.Say(message);
            }

            if (rattle > 0f)
            {
                rattle = Mathf.MoveTowards(rattle, 0f, Time.deltaTime * 2.2f);
                float angle = sign * Mathf.Abs(Mathf.Sin(Time.time * 42f)) * 1.4f * rattle;
                transform.localRotation = closedRot * Quaternion.Euler(0f, angle, 0f);
            }
            promptPop = Mathf.MoveTowards(promptPop, lookedAt ? 1f : 0f, Time.deltaTime * 8f);
        }

        bool IsLookedAt()
        {
            if (cam == null) return false;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            if (Physics.Raycast(ray, out var hit, reach, ~0, QueryTriggerInteraction.Ignore))
                return hit.collider.transform.IsChildOf(transform);
            return false;
        }

        void OnGUI()
        {
            if (promptPop <= 0f || keyIcon == null || Event.current.type != EventType.Repaint) return;
            var prev = GUI.color;
            float s = Screen.height * 0.06f * (0.8f + 0.2f * promptPop);
            var r = new Rect(Screen.width * 0.5f - s * 0.5f, Screen.height * 0.5f + Screen.height * 0.035f, s, s);
            GUI.color = new Color(1f, 1f, 1f, promptPop);
            GameSettings.DrawKeyPrompt(r, keyIcon);
            GUI.color = prev;
        }
    }
}
