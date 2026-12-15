using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A locked door that opens with a key from the <see cref="Inventory"/>. Without the key, E rattles it.
    /// With it, E unlocks it (the key is used up) and swings it open; after that E opens and closes it.
    /// Put this on the hinge: its local +X points from the hinge to the door's free edge, and the door
    /// (with a collider) is a child. Inert in the "next loop" copy.
    /// </summary>
    public class KeyDoor : MonoBehaviour
    {
        public KeyCode key = KeyCode.E;
        [Tooltip("Item id of the key that opens it (see Pickup).")]
        public string requiredItem = "old_key";
        public float reach = 2.3f;
        [Tooltip("World direction the door swings towards (into the room behind it).")]
        public Vector3 openTowards = Vector3.left;
        public float openAngle = 100f;
        public float openSpeed = 0.75f;
        public float closeSpeed = 0.9f;
        [Tooltip("Swings shut once you're this far away.")]
        public float closeDistance = 9f;
        public string lockedMessage = "It seems to be locked.";
        public string unlockMessage = "The key turns.";

        static bool unlocked;   // shared with the copy of this door, and kept for the rest of the game

        /// <summary>The loop number the door was unlocked on (0 = not unlocked yet).</summary>
        public static int UnlockedOnLoop { get; private set; }

        Quaternion closedRot;
        Vector3 closedCenter;
        float amount, rattle, promptPop, sign = 1f;
        int target;
        bool isCopy, lookedAt;
        Camera cam;
        Transform player;
        static Texture2D keyIcon;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            unlocked = false;
            UnlockedOnLoop = 0;
        }

        void Awake()
        {
            closedRot = transform.localRotation;
            isCopy = GetComponentInParent<LevelLoopCopy>() != null;
            var r = GetComponentInChildren<Renderer>(true);
            closedCenter = r != null ? r.bounds.center : transform.position;
            // Turning the hinge by a positive angle moves the free edge towards -forward.
            sign = Vector3.Dot(-transform.forward, openTowards) > 0f ? 1f : -1f;
        }

        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        void OnLooped(int count)
        {
            amount = 0f;
            target = 0;
            Apply();
        }

        /// <summary>Starts opening (1) or closing (0), with its sound, only when that's a change.</summary>
        void SetTarget(int to)
        {
            if (to == target) return;
            target = to;
            GameAudio.Door(transform, to == 1 ? GameAudio.DoorSound.Open : GameAudio.DoorSound.Close);
        }

        void Start()
        {
            var fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null) player = fpc.transform;
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");
        }

        void Update()
        {
            if (isCopy) return;
            if (cam == null) cam = Camera.main;

            bool settled = amount <= 0.001f || amount >= 0.999f;
            lookedAt = settled && IsLookedAt();
            if (lookedAt && Input.GetKeyDown(GameSettings.Interact) && !Dialogue.IsOpen)
            {
                if (unlocked) SetTarget(target == 1 ? 0 : 1);
                else if (Inventory.Instance != null && Inventory.Instance.Consume(requiredItem))
                {
                    unlocked = true;
                    UnlockedOnLoop = LevelLoop.LoopNumber;
                    GameAudio.Door(transform, GameAudio.DoorSound.Unlock);
                    SetTarget(1);
                    Inventory.ShowMessage(unlockMessage);
                }
                else
                {
                    rattle = 1f;
                    Inventory.ShowMessage(lockedMessage);
                }
            }

            if (target == 1 && amount >= 1f && player != null)
            {
                Vector3 flat = player.position - closedCenter;
                flat.y = 0f;
                if (flat.magnitude > closeDistance) SetTarget(0);
            }

            float speed = target == 1 ? openSpeed : closeSpeed;
            amount = Mathf.MoveTowards(amount, target, speed * Time.deltaTime);
            rattle = Mathf.MoveTowards(rattle, 0f, Time.deltaTime * 2.2f);
            Apply();
            promptPop = Mathf.MoveTowards(promptPop, lookedAt ? 1f : 0f, Time.deltaTime * 8f);
        }

        void Apply()
        {
            float eased = amount * amount * (3f - 2f * amount);
            float shake = Mathf.Abs(Mathf.Sin(Time.time * 42f)) * 1.2f * rattle;
            transform.localRotation = closedRot * Quaternion.Euler(0f, sign * (openAngle * eased + shake), 0f);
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
            float s = Screen.height * 0.06f * (0.8f + 0.2f * promptPop);
            var r = new Rect(Screen.width * 0.5f - s * 0.5f, Screen.height * 0.5f + Screen.height * 0.035f, s, s);
            var prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, promptPop);
            GameSettings.DrawKeyPrompt(r, keyIcon);
            GUI.color = prev;
        }
    }
}
