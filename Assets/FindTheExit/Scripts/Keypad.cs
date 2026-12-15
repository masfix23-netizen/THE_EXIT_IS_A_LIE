using UnityEngine;

namespace FindTheExit
{
    public class Keypad : Interactable
    {
        public string code = "1406";
        [Tooltip("Pick a new random 4 digit code every time the game starts (written on a random sticky note).")]
        public bool randomCode = true;
        public ExitDoor door;
        [Tooltip("Optional: the sticky note this keypad's code is always written on. Empty = a random sticky note.")]
        public Transform codeNote;
        public Renderer statusLight;

        [Tooltip("What you think when you first walk up to (or use) the keypad.")]
        public string hintLine = "A 4 digit code... There might be a code nearby...";
        public float hintDistance = 2.8f;
        bool hinted = false;

        /// <summary>True once any keypad has been solved.</summary>
        public static bool Solved = false;
        /// <summary>This keypad's own code has been typed in.</summary>
        public bool IsSolved { get; private set; }

        /// <summary>Is the door's keypad solved? (Doors without a keypad of their own go by any keypad.)</summary>
        public static bool Unlocks(ExitDoor d)
        {
            foreach (var k in All)
                if (k.door == d && !k.IsCopy) return k.IsSolved;
            return Solved;
        }

        public static readonly System.Collections.Generic.List<Keypad> All = new System.Collections.Generic.List<Keypad>();
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        bool open = false;
        string typed = "";
        float wrongTimer = 0f;
        int openedFrame = -1;

        AudioSource audioSource;
        AudioClip beep;
        GUIStyle buttonStyle, screenStyle;

        string[] buttons = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "C", "0", "OK" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Solved = false;
            Dialogue.Paused = false;
        }

        void Start()
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 1f;
            GameAudio.Route(audioSource, GameAudio.Channel.UI);
            beep = MakeBeep();
        }

        protected override void Use()
        {
            if (IsSolved)
            {
                Dialogue.TriggerSay(new[] { "The keypad light is green now." }, "YOU", false);
                return;
            }
            if (!hinted)
            {
                SayHint();
                return;   // press E again to start typing
            }

            open = true;
            Dialogue.Paused = true;   // no talking while you're typing
            openedFrame = Time.frameCount;
            typed = "";
            FirstPersonController.InputBlocked = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void SayHint()
        {
            hinted = true;
            Dialogue.TriggerSay(new[] { hintLine }, "YOU", false);
        }

        void Close()
        {
            open = false;
            Dialogue.Paused = false;
            FirstPersonController.InputBlocked = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        protected override void Update()
        {
            base.Update();

            if (statusLight != null)
                statusLight.material.color = IsSolved ? Color.green : (wrongTimer > 0f ? Color.red : new Color(0.4f, 0.05f, 0.05f));

            if (wrongTimer > 0f) wrongTimer -= Time.deltaTime;

            // Walking up to the keypad for the first time.
            Camera cam = Camera.main;
            if (!hinted && !IsSolved && !IsCopy && cam != null && !Dialogue.IsOpen && (door == null || !door.UnlockedByOwner) &&
                Vector3.Distance(cam.transform.position, transform.position) < hintDistance)
                SayHint();

            if (!open) return;

            for (int i = 0; i <= 9; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha0 + i) || Input.GetKeyDown(KeyCode.Keypad0 + i))
                    Press(i.ToString());
            }
            if (Input.GetKeyDown(KeyCode.Backspace)) Press("C");
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Press("OK");
            if (Input.GetKeyDown(GameSettings.Interact) && Time.frameCount != openedFrame) Close();
        }

        void Press(string button)
        {
            audioSource.pitch = button == "OK" ? 1.5f : 1f;
            audioSource.PlayOneShot(beep);

            if (button == "C")
                typed = "";
            else if (button == "OK")
                CheckCode();
            else if (typed.Length < code.Length)
                typed += button;
        }

        void CheckCode()
        {
            if (typed == code)
            {
                Solved = true;
                IsSolved = true;
                Close();
                Notebook.Clear();   // the noted codes have done their job
                GameAudio.Door(door != null ? door.transform : transform, GameAudio.DoorSound.Unlock);
                if (door != null && door.IsLocked)
                    Inventory.ShowMessage("The light turns green... but the door is still locked. " + door.StillNeeds());
                else if (door != null) door.Open();
            }
            else
            {
                typed = "";
                wrongTimer = 1f;
            }
        }

        protected override void OnGUI()
        {
            base.OnGUI();
            if (!open) return;
            if (buttonStyle == null) MakeStyles();

            float s = Screen.height / 720f;
            float buttonSize = 70 * s;
            float gap = 10 * s;
            float width = buttonSize * 3 + gap * 4;
            float height = 90 * s + buttonSize * 4 + gap * 5;
            Rect box = new Rect((Screen.width - width) / 2, (Screen.height - height) / 2, width, height);

            GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.42f, 0.42f, 0.44f), 0f, 8 * s);
            Rect inside = new Rect(box.x + 3 * s, box.y + 3 * s, box.width - 6 * s, box.height - 6 * s);
            GUI.DrawTexture(inside, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.86f, 0.86f, 0.86f), 0f, 6 * s);

            Rect screen = new Rect(box.x + gap, box.y + gap, width - gap * 2, 60 * s);
            GUI.DrawTexture(screen, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.1f, 0.12f, 0.1f), 0f, 4 * s);

            string shown = typed.PadRight(code.Length, '_');
            if (wrongTimer > 0f) shown = "WRONG";
            screenStyle.fontSize = Mathf.RoundToInt(34 * s);
            screenStyle.normal.textColor = wrongTimer > 0f ? new Color(1f, 0.3f, 0.3f) : new Color(0.4f, 1f, 0.5f);
            GUI.Label(screen, shown, screenStyle);

            buttonStyle.fontSize = Mathf.RoundToInt(26 * s);
            for (int i = 0; i < buttons.Length; i++)
            {
                int column = i % 3;
                int row = i / 3;
                Rect r = new Rect(box.x + gap + column * (buttonSize + gap), box.y + 80 * s + gap + row * (buttonSize + gap), buttonSize, buttonSize);
                if (GUI.Button(r, buttons[i], buttonStyle)) Press(buttons[i]);
            }

            screenStyle.fontSize = Mathf.RoundToInt(14 * s);
            screenStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(box.x, box.yMax + 6 * s, width, 24 * s), "Press " + GameSettings.Name(GameSettings.Interact) + " to step away", screenStyle);
        }

        void MakeStyles()
        {
            Font font = Resources.Load<Font>("Fonts/MAIN FONT");

            buttonStyle = new GUIStyle(GUI.skin.button);
            buttonStyle.font = font;

            screenStyle = new GUIStyle(GUI.skin.label);
            screenStyle.font = font;
            screenStyle.alignment = TextAnchor.MiddleCenter;
        }

        AudioClip MakeBeep()
        {
            int sampleRate = 44100;
            int length = sampleRate / 12;
            float[] samples = new float[length];

            for (int i = 0; i < length; i++)
            {
                float time = (float)i / sampleRate;
                float fade = 1f - (float)i / length;
                samples[i] = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 1200f * time)) * fade * 0.08f;
            }

            AudioClip clip = AudioClip.Create("Beep", length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
