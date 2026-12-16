using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Simple first-person controller: WASD to move, mouse to look, Space to jump,
    /// Esc to release the cursor (click to grab it again).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("Movement")]
        public float walkSpeed = 3.0f;
        public float jumpHeight = 0.9f;
        public float gravity = -18f;
        [Tooltip("How quickly the player can change direction while in the air (0 = none, 1 = full).")]
        [Range(0f, 1f)] public float airControl = 0.35f;

        [Header("Look")]
        public Transform cameraPivot;
        public float mouseSensitivity = 2.0f;
        public float maxLookAngle = 85f;

        [Header("Head bob")]
        public float bobAmount = 0.025f;
        public float bobFrequency = 8.5f;

        [Header("Crosshair")]
        [Tooltip("Dot diameter as a fraction of screen height.")]
        public float dotSize = 0.0075f;
        public Color dotColor = new Color(1f, 1f, 1f, 0.9f);

        /// <summary>Set to true to freeze the player (e.g. while typing on a keypad). The mouse cursor is left alone.</summary>
        public static bool InputBlocked = false;

        /// <summary>A footstep lands (walking on the ground only, in time with the head bob). Used for footstep sounds.</summary>
        public static event System.Action Stepped;

        CharacterController controller;
        Vector3 velocity;          // world-space velocity (horizontal + vertical)
        float pitch;
        float bobTimer;
        Vector3 pivotRestLocalPos;
        bool jumpQueued;
        Texture2D dotTexture;

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            InputBlocked = false;
            if (cameraPivot == null && Camera.main != null) cameraPivot = Camera.main.transform;
            if (cameraPivot != null) pivotRestLocalPos = cameraPivot.localPosition;
            dotTexture = MakeDotTexture(64);
        }

        void Start() => LockCursor(true);

        /// <summary>Stops all movement, falling included (used when the player is put somewhere).</summary>
        public void Halt() => velocity = Vector3.zero;

        /// <summary>Looks straight ahead again (used after waking up on the floor).</summary>
        public void ResetLook()
        {
            pitch = 0f;
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.identity;
        }

        void OnDestroy()
        {
            if (dotTexture != null) Destroy(dotTexture);
        }

        void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            if (InputBlocked || MainMenu.Showing) return;
            // (Esc opens the pause menu, which frees the mouse.)
            if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) LockCursor(true);

            Look();
            Move();
        }

        void Look()
        {
            if (Cursor.lockState != CursorLockMode.Locked || cameraPivot == null) return;

            float sens = GameSettings.MouseSensitivity;   // from Settings
            float mx = Input.GetAxis("Mouse X") * sens;
            float my = Input.GetAxis("Mouse Y") * sens;

            transform.Rotate(0f, mx, 0f);
            pitch = Mathf.Clamp(pitch - my, -maxLookAngle, maxLookAngle);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        void Move()
        {
            bool grounded = controller.isGrounded;

            Vector2 input = GameSettings.Move();
            if (input.sqrMagnitude > 1f) input.Normalize();
            Vector3 wish = (transform.right * input.x + transform.forward * input.y) * walkSpeed;

            Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
            if (grounded)
            {
                horizontal = wish;
                if (velocity.y < 0f) velocity.y = -2f; // keep snapped to the floor
            }
            else
            {
                horizontal = Vector3.Lerp(horizontal, wish, airControl * 8f * Time.deltaTime);
            }

            if (Input.GetKeyDown(GameSettings.Jump)) jumpQueued = true;
            if (jumpQueued && grounded)
            {
                velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }
            jumpQueued = false;

            velocity.y += gravity * Time.deltaTime;
            velocity.x = horizontal.x;
            velocity.z = horizontal.z;

            CollisionFlags flags = controller.Move(velocity * Time.deltaTime);
            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f; // bonk head on ceiling

            HeadBob(grounded, horizontal.magnitude);
        }

        void HeadBob(bool grounded, float speed)
        {
            if (cameraPivot == null) return;
            Vector3 target = pivotRestLocalPos;
            if (grounded && speed > 0.1f)
            {
                float before = bobTimer;
                bobTimer += Time.deltaTime * bobFrequency;
                // One step at each low point of the bob (every half turn).
                if (Mathf.Floor((before + Mathf.PI * 0.5f) / Mathf.PI) != Mathf.Floor((bobTimer + Mathf.PI * 0.5f) / Mathf.PI)) Stepped?.Invoke();
                target.y += Mathf.Sin(bobTimer) * bobAmount;
                target.x += Mathf.Cos(bobTimer * 0.5f) * bobAmount * 0.5f;
            }
            cameraPivot.localPosition = Vector3.Lerp(cameraPivot.localPosition, target, 12f * Time.deltaTime);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || dotTexture == null || MainMenu.Showing || FalseExitEnding.Playing || RealityCollapse.Playing || FreedomEnding.Playing || RealityEssenceQuest.Cinematic) return;
            float s = Mathf.Max(6f, Screen.height * dotSize);
            var prev = GUI.color;
            GUI.color = dotColor;
            GUI.DrawTexture(new Rect(Screen.width * 0.5f - s * 0.5f, Screen.height * 0.5f - s * 0.5f, s, s), dotTexture);
            GUI.color = prev;
        }

        /// <summary>A smooth, anti-aliased white dot with a soft dark rim so it reads on any background.</summary>
        static Texture2D MakeDotTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            float c = (size - 1) * 0.5f;
            float outer = size * 0.5f;          // edge of the dark rim
            float inner = size * 0.34f;         // edge of the white centre
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                float fill = Mathf.Clamp01(inner - d + 0.5f);                 // anti-aliased white core
                float rim = Mathf.Clamp01(outer - d - 0.5f) * 0.35f;          // soft translucent outline
                float a = Mathf.Max(fill, rim);
                float v = a > 0f ? fill / a : 0f;                              // white in core, dark in rim
                px[y * size + x] = new Color(v * 1f + (1 - v) * 0.1f, v * 1f + (1 - v) * 0.1f, v * 1f + (1 - v) * 0.12f, a);
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }
    }
}
