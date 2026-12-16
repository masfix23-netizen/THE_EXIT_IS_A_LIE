using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    public class EntityIntro : MonoBehaviour
    {
        [TextArea]
        public string[] welcomeLines =
        {
            "Greetings, and welcome to your new and improved position at my company!",
            "Please, do make yourself at home. After all, you won't be leaving until I say so.",
            "Which, of course, will be whenever I feel you've done enough work.",
            "So, go on. Get to it!"
        };

        [TextArea]
        public string[] salaryLines =
        {
            "Oh! Right, I almost forgot.",
            "You humans only seem to function when there's some sort of monetary incentive involved.",
            "Well, luckily for you, I managed to recover some of your belongings when I picked you up.",
            "Consider it your starting salary.",
            "Now, shall we get down to business?"
        };

        [TextArea]
        public string[] doorLines =
        {
            "Wonderful! Now that we've got that out of the way, please make your way through that door over there.",
            "Yes, that one.",
            "Although, I suppose it doesn't particularly matter which one you choose.",
            "I can decide where they lead, after all."
        };

        [TextArea]
        public string[] firstLoopLines =
        {
            "...",
            "Whoops.",
            "I suppose I forgot to mention that your job is, well... this!",
            "Go on, keep trying those lovely doors.",
            "Who knows? Perhaps you'll find something interesting."
        };

        public float silenceTime = 4f;
        public float practiceTime = 15f;

        bool started = false;
        bool showControls = false;
        float controlsAlpha = 0f;
        GUIStyle titleStyle, controlStyle;

        /// <summary>The controls, with whatever keys you've set in Settings.</summary>
        static string[] Controls()
        {
            string move = GameSettings.Name(GameSettings.Action.Forward) + " " + GameSettings.Name(GameSettings.Action.Left) + " " +
                          GameSettings.Name(GameSettings.Action.Back) + " " + GameSettings.Name(GameSettings.Action.Right);
            return new[]
            {
                move + "  -  Move",
                "Mouse  -  Look around",
                GameSettings.Name(GameSettings.Action.Jump) + "  -  Jump",
                GameSettings.Name(GameSettings.Action.Interact) + "  -  Interact / pick up",
                GameSettings.Name(GameSettings.Action.Drop) + "  -  Drop item",
                "Esc  -  Pause / settings"
            };
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AddToPlayer()
        {
            FirstPersonController player = FindObjectOfType<FirstPersonController>();
            if (player != null && player.GetComponent<EntityIntro>() == null)
                player.gameObject.AddComponent<EntityIntro>();
        }

        static EntityIntro instance;
        float controlsUntil = -1f;

        void Awake() => instance = this;

        /// <summary>Shows the controls box for a while (used at home, before the office).</summary>
        public static void ShowControlsFor(float seconds)
        {
            if (instance != null) instance.controlsUntil = Time.time + seconds;
        }

        void Update()
        {
            if (Apartment.Active)   // still at home: the office (and its welcome) comes after you've slept
            {
                controlsAlpha = Mathf.MoveTowards(controlsAlpha, Time.time < controlsUntil ? 1f : 0f, Time.deltaTime);
                return;
            }
            if (!started)
            {
                bool moving = GameSettings.Move() != Vector2.zero;
                if (moving && !Dialogue.IsOpen)   // let your own lines finish first
                {
                    started = true;
                    StartCoroutine(PlayIntro());
                }
            }

            float target = showControls || Time.time < controlsUntil ? 1f : 0f;
            controlsAlpha = Mathf.MoveTowards(controlsAlpha, target, Time.deltaTime);
        }

        IEnumerator PlayIntro()
        {
            // Straight to it: the welcome, the controls, then the doors.
            showControls = true;
            Dialogue.EntitySay(welcomeLines);
            yield return new WaitUntil(() => !Dialogue.IsOpen);

            yield return new WaitForSeconds(2f);
            Dialogue.EntitySay(doorLines);
            yield return new WaitUntil(() => !Dialogue.IsOpen);

            yield return new WaitForSeconds(6f);
            showControls = false;
        }

        void OnEnable()
        {
            LevelLoop.Looped += OnLooped;
        }

        void OnDisable()
        {
            LevelLoop.Looped -= OnLooped;
        }

        void OnLooped(int loopCount)
        {
            if (loopCount != 1) return;

            StopAllCoroutines();
            started = true;
            showControls = false;
            Dialogue.EntitySay(firstLoopLines);
        }

        void OnGUI()
        {
            if (controlsAlpha <= 0f) return;

            if (titleStyle == null)
            {
                Font font = Resources.Load<Font>("Fonts/MAIN FONT");
                titleStyle = new GUIStyle(GUI.skin.label);
                titleStyle.font = font;
                titleStyle.fontStyle = FontStyle.Bold;
                controlStyle = new GUIStyle(GUI.skin.label);
                controlStyle.font = font;
            }

            float s = Screen.height / 720f;
            titleStyle.fontSize = Mathf.RoundToInt(20 * s);
            controlStyle.fontSize = Mathf.RoundToInt(16 * s);
            titleStyle.normal.textColor = new Color(0.33f, 0.33f, 0.35f, controlsAlpha);
            controlStyle.normal.textColor = new Color(0.12f, 0.12f, 0.13f, controlsAlpha);

            var controls = Controls();
            float lineHeight = 26 * s;
            Rect box = new Rect(30 * s, 30 * s, 290 * s, 60 * s + controls.Length * lineHeight);

            GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.42f, 0.42f, 0.44f, controlsAlpha), 0f, 8 * s);
            Rect inside = new Rect(box.x + 3 * s, box.y + 3 * s, box.width - 6 * s, box.height - 6 * s);
            GUI.DrawTexture(inside, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.86f, 0.86f, 0.86f, controlsAlpha), 0f, 6 * s);

            GUI.Label(new Rect(inside.x + 18 * s, inside.y + 12 * s, inside.width, 28 * s), "CONTROLS", titleStyle);
            for (int i = 0; i < controls.Length; i++)
                GUI.Label(new Rect(inside.x + 18 * s, inside.y + 46 * s + i * lineHeight, inside.width, lineHeight), controls[i], controlStyle);
        }
    }
}
