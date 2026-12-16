using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A door you open with E. Look at it from close by and an E key icon appears under the
    /// crosshair; press E and it swings open away from you. It closes again by itself once
    /// you've walked through (or walked away). Put this on the hinge object; the door panel
    /// (with a collider) is a child of it.
    /// </summary>
    public class ExitDoor : MonoBehaviour
    {
        public Transform player;
        public KeyCode key = KeyCode.E;
        [Tooltip("How far away you can open the door from.")]
        public float reach = 2.3f;
        [Tooltip("Closes once you're this far away on the far side of the door.")]
        public float closeBehindDistance = 1.6f;
        [Tooltip("Closes once you're this far away on either side.")]
        public float closeDistance = 4.5f;
        [Tooltip("Door width, used to find the middle of the door from the hinge.")]
        public float width = 1.1f;
        public float openAngle = -95f;
        public float openSpeed = 1.6f;   // fraction of the swing per second
        public float closeSpeed = 1.1f;
        [Tooltip("Stays locked until the lever in the private rooms has been pulled.")]
        public bool lockedUntilLever = false;
        [Tooltip("Stays locked until the right code has been typed into a keypad.")]
        public bool lockedUntilCode = false;
        public string lockedMessage = "It seems to be locked.";

        /// <summary>Opened for you by its owner (the Supervisor): no locks apply any more.</summary>
        public bool UnlockedByOwner { get; private set; }
        public bool IsLocked => !UnlockedByOwner && ((lockedUntilLever && !Lever.IsPulled) || (lockedUntilCode && !Keypad.Unlocks(this)) || DoorLock.AnyLocked(this));

        /// <summary>The locked message, plus what's still needed if the door has locks (keys, a keycard...).</summary>
        string LockedText() => DoorLock.HasLocks(this) ? lockedMessage + " " + StillNeeds() : lockedMessage;

        /// <summary>E.g. "Still locked: the code, the gold key."</summary>
        public string StillNeeds()
        {
            var need = DoorLock.Missing(this);
            if (lockedUntilCode && !Keypad.Unlocks(this)) need.Insert(0, "the code");
            if (lockedUntilLever && !Lever.IsPulled) need.Insert(0, "something else");
            return need.Count == 0 ? "" : "Still locked: " + string.Join(", ", need) + ".";
        }

        float amount;   // 0 = closed, 1 = fully open
        int target;     // 0 or 1
        float swingSign = 1f;
        Quaternion closedRot;
        Vector3 closedCenter;
        bool initialised;
        bool lookedAt;
        float promptPop;
        Camera cam;

        static Texture2D keyIcon;

        public bool IsClosed => amount <= 0.0001f && target == 0;
        public Vector3 ClosedCenter { get { Init(); return closedCenter; } }

        /// <summary>The hinge's forward direction when the door is shut.</summary>
        public Vector3 ClosedForward
        {
            get
            {
                Init();
                return (transform.parent != null ? transform.parent.rotation : Quaternion.identity) * closedRot * Vector3.forward;
            }
        }

        bool isCopy;
        public bool IsCopy => isCopy;

        /// <summary>
        /// When set, gets first say on E at a closed door (the real one, not the loop copy's). Return true to
        /// take over (the door then does nothing by itself). Used by the white door at the end.
        /// </summary>
        public static System.Func<ExitDoor, bool> Intercept;

        void Awake()
        {
            Init();
            isCopy = GetComponentInParent<LevelLoopCopy>() != null;
        }

        /// <summary>Starts the door opening (1) or closing (0), with its sound, only when that's a change.</summary>
        void SetTarget(int to)
        {
            if (to == target) return;
            target = to;
            if (!isCopy) GameAudio.Door(transform, to == 1 ? GameAudio.DoorSound.Open : GameAudio.DoorSound.Close);
        }

        void Init()
        {
            if (initialised) return;
            initialised = true;
            closedRot = transform.localRotation;
            closedCenter = transform.position + transform.right * (width * 0.5f) + Vector3.up * 1.1f;
        }

        void Start()
        {
            if (player == null)
            {
                var fpc = FindObjectOfType<FirstPersonController>();
                if (fpc != null) player = fpc.transform;
            }
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");
        }

        void Update()
        {
            if (cam == null) cam = Camera.main;
            lookedAt = false;

            if (player != null)
            {
                float side = Vector3.Dot(player.position - closedCenter, ClosedForward);
                Vector3 flat = player.position - closedCenter;
                flat.y = 0f;
                float dist = flat.magnitude;

                if (amount <= 0.001f && target == 0)
                {
                    lookedAt = IsLookedAt();
                    if (lookedAt && Input.GetKeyDown(GameSettings.Interact) && !Dialogue.IsOpen &&
                        !(Intercept != null && !isCopy && Intercept(this)))
                    {
                        string unlocked = IsLocked ? DoorLock.TryAll(this) : null;   // try what you're holding
                        if (IsLocked)
                        {
                            if (unlocked != null) GameAudio.Door(transform, GameAudio.DoorSound.Unlock);   // one lock opened
                            Dialogue.Say(unlocked != null ? unlocked + " " + StillNeeds() : LockedText());
                        }
                        else
                        {
                            if (unlocked != null) { Dialogue.Say(unlocked); GameAudio.Door(transform, GameAudio.DoorSound.Unlock); }
                            SetTarget(1);
                            swingSign = side < 0f ? 1f : -1f;   // swing away from the player
                        }
                    }
                }
                else if (target == 1 && amount >= 1f)
                {
                    bool passedThrough = Mathf.Sign(side) == swingSign; // now on the side the door swung towards
                    if ((passedThrough && dist > closeBehindDistance) || dist > closeDistance) SetTarget(0);
                }
            }

            float speed = target == 1 ? openSpeed : closeSpeed;
            float next = Mathf.MoveTowards(amount, target, speed * Time.deltaTime);
            if (!Mathf.Approximately(next, amount))
            {
                amount = next;
                Apply();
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

        void Apply()
        {
            float eased = amount * amount * (3f - 2f * amount); // smooth ease in/out
            transform.localRotation = closedRot * Quaternion.Euler(0f, openAngle * swingSign * eased, 0f);
        }

        void OnGUI()
        {
            if (promptPop <= 0f || keyIcon == null || Event.current.type != EventType.Repaint) return;
            float t = promptPop;
            float s = Screen.height * 0.06f * (0.8f + 0.2f * t);
            var r = new Rect(Screen.width * 0.5f - s * 0.5f, Screen.height * 0.5f + Screen.height * 0.035f, s, s);
            var prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, t);
            GameSettings.DrawKeyPrompt(r, keyIcon);
            GUI.color = prev;
        }

        /// <summary>Swing the door open away from the player (used by the keypad).</summary>
        public void Open()
        {
            if (target == 1 || IsLocked) return;
            float side = player != null ? Vector3.Dot(player.position - ClosedCenter, ClosedForward) : 1f;
            SetTarget(1);
            swingSign = side < 0f ? 1f : -1f;
        }

        /// <summary>The Supervisor unlocks his own door and swings it open for you.</summary>
        public void LetIn()
        {
            if (!UnlockedByOwner && !isCopy) GameAudio.Door(transform, GameAudio.DoorSound.Unlock);
            UnlockedByOwner = true;
            Open();
        }

        /// <summary>Snap the door shut instantly.</summary>
        public void ResetClosed()
        {
            Init();
            amount = 0f;
            target = 0;
            Apply();
        }
    }
}
