using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A wall panel that's secretly a door. Until loop <see cref="firstLoop"/> it is perfectly flush with the
    /// wall and does nothing. From then on it sits a few degrees ajar (a thin dark crack down one edge) and
    /// you can push it open with E. It swings shut to its ajar position again once you've left it behind.
    ///
    /// Put this on the hinge; the panel (with a collider) is a child of it. In the automatic "next loop" copy
    /// of the level it just shows how the panel will look on the next loop, so the loop jump stays invisible.
    /// </summary>
    public class SecretDoor : MonoBehaviour
    {
        [Tooltip("The loop (1 = the first time through) from which the panel is loose and can be opened.")]
        public int firstLoop = 3;
        public KeyCode key = KeyCode.E;
        [Tooltip("How far away you can push the panel from.")]
        public float reach = 2.2f;
        [Tooltip("How far the panel hangs open when it's loose. Small = hard to spot.")]
        public float ajarAngle = 3.5f;
        [Tooltip("How far it swings open. Keep under 90 so it doesn't hit the passage wall.")]
        public float openAngle = 88f;
        [Tooltip("+1 or -1: which way round the hinge turns to swing the panel into the secret passage.")]
        public float swingSign = -1f;
        [Tooltip("Direction into the secret passage, in the parent's space.")]
        public Vector3 intoPassage = Vector3.right;
        [Tooltip("Swings back to ajar once you're this far away, back on the corridor side.")]
        public float closeDistance = 5f;
        public float openSpeed = 0.8f;    // fraction of the swing per second
        public float closeSpeed = 0.6f;

        float amount;   // 0 = resting (flush or ajar), 1 = fully open
        int target;
        Quaternion closedRot;
        Vector3 closedCenter;
        bool initialised, isCopy, lookedAt;
        float promptPop;
        Camera cam;
        Transform player;
        static Texture2D keyIcon;

        /// <summary>True once the panel is loose (on this loop, or on the next loop for the loop copy).</summary>
        public bool Loose => LevelLoop.LoopNumber + (isCopy ? 1 : 0) >= firstLoop;

        void Awake() => Init();

        void Init()
        {
            if (initialised) return;
            initialised = true;
            closedRot = transform.localRotation;
            var r = GetComponentInChildren<Renderer>(true);   // the panel may be hidden until its loop (LoopReveal)
            closedCenter = r != null ? r.bounds.center : transform.position;
            isCopy = GetComponentInParent<LevelLoopCopy>() != null;
        }

        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        // The loop jump happens in LateUpdate, after this door's Update: refresh right away so the
        // very next frame already shows the right state.
        void OnLooped(int count)
        {
            if (!isCopy && amount > 0f)
            {
                amount = 0f;
                target = 0;
            }
            Apply();
        }

        void Start()
        {
            var fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null) player = fpc.transform;
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");
            Apply();
        }

        void Update()
        {
            if (cam == null) cam = Camera.main;
            lookedAt = false;

            if (!isCopy && player != null && Loose)
            {
                if (target == 0 && amount <= 0.001f)
                {
                    lookedAt = IsLookedAt();
                    if (lookedAt && Input.GetKeyDown(GameSettings.Interact) && !Dialogue.IsOpen)
                    {
                        target = 1;
                        GameAudio.Door(transform, GameAudio.DoorSound.Open);
                    }
                }
                else if (target == 1 && amount >= 1f)
                {
                    Vector3 into = transform.parent != null ? transform.parent.TransformDirection(intoPassage) : intoPassage;
                    Vector3 flat = player.position - closedCenter;
                    flat.y = 0f;
                    bool inCorridor = Vector3.Dot(flat, into) < 0f;
                    if (inCorridor && flat.magnitude > closeDistance)
                    {
                        target = 0;
                        GameAudio.Door(transform, GameAudio.DoorSound.Close);
                    }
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
            Init();
            float rest = Loose ? ajarAngle : 0f;
            // Heavy panel: slow to start, then it gives.
            float eased = amount * amount * (3f - 2f * amount);
            float angle = Mathf.Lerp(rest, openAngle, eased);
            transform.localRotation = closedRot * Quaternion.Euler(0f, angle * swingSign, 0f);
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
    }
}
