using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The player's settings, saved between games: mouse sensitivity and the keys for every action.
    /// Everything in the game reads its keys from here, so changing them in Settings changes them everywhere.
    /// </summary>
    public static class GameSettings
    {
        public enum Action { Forward, Back, Left, Right, Jump, Interact, Drop }

        public static readonly Action[] Actions = { Action.Forward, Action.Back, Action.Left, Action.Right, Action.Jump, Action.Interact, Action.Drop };

        static readonly KeyCode[] Defaults = { KeyCode.W, KeyCode.S, KeyCode.A, KeyCode.D, KeyCode.Space, KeyCode.E, KeyCode.G };
        const string KeyPrefix = "FindTheExit.Key.";
        const string SensitivityKey = "FindTheExit.MouseSensitivity";
        public const float DefaultSensitivity = 2f;

        static KeyCode[] keys;

        public static string Label(Action a)
        {
            switch (a)
            {
                case Action.Forward: return "Move forward";
                case Action.Back: return "Move back";
                case Action.Left: return "Move left";
                case Action.Right: return "Move right";
                case Action.Jump: return "Jump";
                case Action.Interact: return "Interact / pick up";
                case Action.Drop: return "Drop item";
            }
            return a.ToString();
        }

        static void Load()
        {
            if (keys != null) return;
            keys = new KeyCode[Defaults.Length];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = (KeyCode)PlayerPrefs.GetInt(KeyPrefix + (Action)i, (int)Defaults[i]);
        }

        public static KeyCode Key(Action a)
        {
            Load();
            return keys[(int)a];
        }

        /// <summary>Binds a key to an action. If another action had that key, the two swap.</summary>
        public static void SetKey(Action a, KeyCode k)
        {
            Load();
            for (int i = 0; i < keys.Length; i++)
                if (i != (int)a && keys[i] == k)
                {
                    keys[i] = keys[(int)a];
                    PlayerPrefs.SetInt(KeyPrefix + (Action)i, (int)keys[i]);
                }
            keys[(int)a] = k;
            PlayerPrefs.SetInt(KeyPrefix + a, (int)k);
            PlayerPrefs.Save();
        }

        public static void ResetKeys()
        {
            Load();
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = Defaults[i];
                PlayerPrefs.DeleteKey(KeyPrefix + (Action)i);
            }
            PlayerPrefs.Save();
        }

        public static KeyCode Interact => Key(Action.Interact);
        public static KeyCode Drop => Key(Action.Drop);
        public static KeyCode Jump => Key(Action.Jump);

        public static float MouseSensitivity
        {
            get => PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity);
            set { PlayerPrefs.SetFloat(SensitivityKey, Mathf.Clamp(value, 0.1f, 10f)); PlayerPrefs.Save(); }
        }

        /// <summary>Walking input from the movement keys (the arrow keys work too).</summary>
        public static Vector2 Move()
        {
            float x = 0f, y = 0f;
            if (Input.GetKey(Key(Action.Right)) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
            if (Input.GetKey(Key(Action.Left)) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
            if (Input.GetKey(Key(Action.Forward)) || Input.GetKey(KeyCode.UpArrow)) y += 1f;
            if (Input.GetKey(Key(Action.Back)) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
            return new Vector2(x, y);
        }

        /// <summary>A key's name as players know it ("E", "Space", "Left Shift", "Mouse 4"...).</summary>
        public static string Name(KeyCode k)
        {
            if (k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9) return ((int)(k - KeyCode.Alpha0)).ToString();
            if (k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6) return "Mouse " + ((int)(k - KeyCode.Mouse0) + 1);
            switch (k)
            {
                case KeyCode.LeftShift: return "Left Shift";
                case KeyCode.RightShift: return "Right Shift";
                case KeyCode.LeftControl: return "Left Ctrl";
                case KeyCode.RightControl: return "Right Ctrl";
                case KeyCode.LeftAlt: return "Left Alt";
                case KeyCode.RightAlt: return "Right Alt";
                case KeyCode.Return: return "Enter";
                case KeyCode.UpArrow: return "Up";
                case KeyCode.DownArrow: return "Down";
                case KeyCode.LeftArrow: return "Left";
                case KeyCode.RightArrow: return "Right";
            }
            return k.ToString();
        }

        public static string Name(Action a) => Name(Key(a));

        static GUIStyle capStyle;

        /// <summary>
        /// The "press this key" prompt under the crosshair: the E key picture while Interact is E, otherwise a
        /// key cap with the key's name on it.
        /// </summary>
        /// <summary>Sets a style's text colour for every state (so it doesn't change when the mouse is over it).</summary>
        public static void Paint(GUIStyle st, Color c)
        {
            foreach (var state in new[] { st.normal, st.hover, st.active, st.focused, st.onNormal, st.onHover, st.onActive, st.onFocused })
            {
                state.textColor = c;
                state.background = null;
            }
        }

        /// <summary>Makes a style look the same in every state (no hover colour or background).</summary>
        public static void Steady(GUIStyle st) => Paint(st, st.normal.textColor);

        public static void DrawKeyPrompt(Rect r, Texture2D eIcon)
        {
            if (Interact == KeyCode.E && eIcon != null)
            {
                GUI.DrawTexture(r, eIcon, ScaleMode.ScaleToFit, true);
                return;
            }
            if (capStyle == null)
                capStyle = new GUIStyle(GUI.skin.label) { font = Resources.Load<Font>("Fonts/MAIN FONT"), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            string text = Name(Interact);
            capStyle.fontSize = Mathf.RoundToInt(r.height * (text.Length > 2 ? 0.32f : 0.5f));
            float w = Mathf.Max(r.height, capStyle.CalcSize(new GUIContent(text)).x + r.height * 0.4f);
            var cap = new Rect(r.center.x - w / 2f, r.y, w, r.height);
            var a = GUI.color.a;
            GUI.DrawTexture(cap, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.08f, 0.08f, 0.09f, 0.85f * a), 0f, r.height * 0.18f);
            GUI.DrawTexture(new Rect(cap.x + 2, cap.y + 2, cap.width - 4, cap.height - 6), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.92f, 0.92f, 0.9f, a), 0f, r.height * 0.15f);
            capStyle.normal.textColor = new Color(0.1f, 0.1f, 0.12f, a);
            GUI.Label(new Rect(cap.x, cap.y - 2, cap.width, cap.height), text, capStyle);
        }
    }
}
