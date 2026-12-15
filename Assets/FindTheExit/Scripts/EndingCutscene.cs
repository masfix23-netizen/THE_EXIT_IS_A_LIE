using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// ENDING 1/3, The Perfect Employee. You accepted the Supervisor's offer: the screen fades out and you're
    /// at your desk in the office, working, day after day. The camera drifts back over the office, the screen fades
    /// to black and the ending's name comes up. Press Continue (the mouse is free again) and the credits roll.
    /// </summary>
    public class EndingCutscene : MonoBehaviour
    {
        public static bool Playing { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Playing = false;

        public string endingNumber = "ENDING: 1/3";
        public string endingName = "The Perfect Employee";
        public string endingKind = "Bad Ending";
        public string gameTitle = "EXIT IS A LIE";

        /// <summary>The credits: a heading, then the names under it.</summary>
        public string[] credits =
        {
            "#Code", "Nikita Ivanovs",
            "#Unity", "Nikita Ivanovs",
            "#Concept Art, Dialogues, Character Designs", "Martyn Forbes",
            "#Map Layout, Models and Research", "Lewis Tanner",
            "#Sound Design", "Nikita Ivanovs",
            "#Textures and Models", "Kenney (itch.io)",
            "#Low-poly Models", "KayKit (itch.io)",
            "#Music", "pixabay.com",
            "#Sounds Effects", "opengameart.org",
        };

        Transform desk, chair;
        Transform pivot;
        Vector3 camPos;
        Quaternion camRot;
        bool driveCamera;
        float fade;
        string caption;
        float titleTime = -1f, creditsTime = -1f;
        bool showContinue;
        GUIStyle big, mid, small, heading, nameStyle, captionStyle, button;

        public static void Play(Transform desk, Transform chair)
        {
            if (Playing) return;
            var e = new GameObject("Ending: The Perfect Employee").AddComponent<EndingCutscene>();
            e.desk = desk;
            e.chair = chair;
            e.StartCoroutine(e.Run());
        }

        IEnumerator Run()
        {
            Playing = true;
            FirstPersonController.InputBlocked = true;
            var fpc = FindObjectOfType<FirstPersonController>();
            pivot = fpc != null ? fpc.cameraPivot : (Camera.main != null ? Camera.main.transform : null);

            GameAudio.PlayEndingMusic();   // the ending / credits music, faded in over whatever was playing

            yield return Fade(0f, 1f, 2f);

            // At your desk, looking at your screen.
            Vector3 deskTop = desk != null ? Top(desk) : (pivot != null ? pivot.position + pivot.forward : Vector3.zero);
            Vector3 seat = chair != null ? chair.position : deskTop - Vector3.forward * 0.8f;
            Vector3 toDesk = deskTop - seat;
            toDesk.y = 0f;
            toDesk = toDesk.sqrMagnitude > 0.001f ? toDesk.normalized : Vector3.forward;
            Vector3 eye = new Vector3(seat.x, seat.y + 1.15f, seat.z) + toDesk * 0.15f;
            Vector3 screenAt = deskTop + Vector3.up * 0.3f;
            camPos = eye;
            camRot = Quaternion.LookRotation(screenAt - eye);
            driveCamera = true;

            caption = "DAY 1";
            yield return Fade(1f, 0f, 1.5f);
            Supervisor("Good morning, employee. Your desk is ready. It always will be.");
            yield return new WaitForSeconds(4.5f);

            yield return Fade(0f, 1f, 0.8f);
            caption = "DAY 214";
            camRot = Quaternion.LookRotation(screenAt + Vector3.down * 0.25f - eye);   // head down, working
            yield return Fade(1f, 0f, 0.8f);
            yield return new WaitForSeconds(3f);

            yield return Fade(0f, 1f, 0.8f);
            caption = "DAY 3,650";
            camRot = Quaternion.LookRotation(screenAt - eye);
            yield return Fade(1f, 0f, 0.8f);
            Supervisor("Same time tomorrow, employee. And the day after that. And the day after that.");
            yield return new WaitForSeconds(2.5f);
            caption = null;

            // Drift back and up over the office: just you, at your desk, forever.
            Vector3 from = camPos;
            Vector3 to = DriftTarget(eye, toDesk);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 9f)
            {
                camPos = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                camRot = Quaternion.Slerp(camRot, Quaternion.LookRotation(eye + Vector3.down * 0.4f - camPos), Time.deltaTime * 2f);
                yield return null;
            }
            yield return new WaitUntil(() => !Dialogue.IsOpen);
            yield return Fade(0f, 1f, 3f);
            driveCamera = false;

            // The ending's name, then Continue.
            titleTime = Time.time;
            yield return new WaitForSeconds(4f);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            showContinue = true;
        }

        void LateUpdate()
        {
            if (driveCamera && pivot != null) pivot.SetPositionAndRotation(camPos, camRot);
        }

        IEnumerator Fade(float a, float b, float seconds)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                fade = Mathf.Lerp(a, b, t);
                yield return null;
            }
            fade = b;
        }

        /// <summary>
        /// Where the camera drifts back to: behind you and a little up and to one side, but never through a wall or
        /// the ceiling. It tries a few directions and takes the one with the most room, stopping short of anything solid.
        /// </summary>
        Vector3 DriftTarget(Vector3 eye, Vector3 toDesk)
        {
            const float Want = 4.5f, Margin = 0.45f, Radius = 0.25f;
            Vector3 side = Vector3.Cross(Vector3.up, toDesk);
            Vector3[] tries =
            {
                (-toDesk * 4.5f + Vector3.up * 1.6f + side * 1.5f).normalized,
                (-toDesk * 4.5f + Vector3.up * 1.6f - side * 1.5f).normalized,
                (-toDesk * 4.5f + Vector3.up * 1.2f).normalized,
                (-toDesk * 2.5f + Vector3.up * 1.2f + side * 2.5f).normalized,
                (-toDesk * 2.5f + Vector3.up * 1.2f - side * 2.5f).normalized,
            };
            Vector3 best = eye;
            float bestRoom = -1f;
            foreach (var dir in tries)
            {
                float room = Want;
                foreach (var h in Physics.SphereCastAll(eye, Radius, dir, Want + Margin, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.distance <= 0f) continue;   // already touching it at the start (the desk, the chair)
                    if (h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
                    if (desk != null && h.collider.transform.IsChildOf(desk)) continue;
                    if (chair != null && h.collider.transform.IsChildOf(chair)) continue;
                    room = Mathf.Min(room, h.distance - Margin);
                }
                room = Mathf.Max(0.3f, room);
                if (room > bestRoom + 0.25f) { bestRoom = room; best = eye + dir * room; }   // the first (nicest) one wins a tie
            }
            return best;
        }

        static void Supervisor(string line) => Dialogue.TriggerSay(new[] { line }, "", true);

        static Vector3 Top(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return t.position;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return new Vector3(b.center.x, b.max.y, b.center.z);
        }

        // ------------------------------------------------------------------ the screens

        void OnGUI()
        {
            if (!Playing) return;
            GUI.depth = -2000;   // on top of everything
            MakeStyles();
            float s = Screen.height / 720f;
            var full = new Rect(0, 0, Screen.width, Screen.height);

            if (fade > 0f) GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, fade), 0f, 0f);

            if (caption != null)
            {
                captionStyle.fontSize = Mathf.RoundToInt(30 * s);
                Shadowed(new Rect(40 * s, Screen.height - 90 * s, 400 * s, 50 * s), caption, captionStyle, 1f);
            }

            if (titleTime >= 0f && creditsTime < 0f)
            {
                float t = Time.time - titleTime;
                big.fontSize = Mathf.RoundToInt(26 * s);
                mid.fontSize = Mathf.RoundToInt(48 * s);
                small.fontSize = Mathf.RoundToInt(24 * s);
                Label(new Rect(0, Screen.height * 0.32f, Screen.width, 40 * s), endingNumber, big, new Color(0.75f, 0.75f, 0.75f), Mathf.Clamp01(t / 1.2f));
                Label(new Rect(0, Screen.height * 0.32f + 45 * s, Screen.width, 70 * s), endingName, mid, Color.white, Mathf.Clamp01((t - 1f) / 1.2f));
                Label(new Rect(0, Screen.height * 0.32f + 120 * s, Screen.width, 40 * s), endingKind, small, new Color(0.85f, 0.2f, 0.18f), Mathf.Clamp01((t - 2.2f) / 1.2f));
                if (showContinue && Button(new Rect((Screen.width - 220 * s) / 2, Screen.height * 0.72f, 220 * s, 54 * s), "Continue", s))
                    creditsTime = Time.time;
            }

            if (creditsTime >= 0f) Credits(s);
        }

        void Credits(float s)
        {
            heading.fontSize = Mathf.RoundToInt(20 * s);
            nameStyle.fontSize = Mathf.RoundToInt(36 * s);
            mid.fontSize = Mathf.RoundToInt(56 * s);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.black, 0f, 0f);

            float speed = 55f * s;
            float y = Screen.height - (Time.time - creditsTime) * speed;
            Label(new Rect(0, y, Screen.width, 80 * s), gameTitle, mid, Color.white, 1f);
            y += 160 * s;
            foreach (var line in credits)
            {
                bool isHeading = line.StartsWith("#");
                if (isHeading) y += 40 * s;
                Label(new Rect(0, y, Screen.width, 50 * s), isHeading ? line.Substring(1).ToUpper() : line, isHeading ? heading : nameStyle,
                      isHeading ? new Color(0.6f, 0.6f, 0.62f) : Color.white, 1f);
                y += isHeading ? 32 * s : 50 * s;
            }
            y += 140 * s;
            float thanksY = Mathf.Max(y, Screen.height * 0.42f);   // it stops in the middle of the screen
            Label(new Rect(0, thanksY, Screen.width, 50 * s), "Thank you for playing.", nameStyle, new Color(0.9f, 0.9f, 0.85f), 1f);
            if (y <= Screen.height * 0.42f)
            {
                if (Button(new Rect((Screen.width - 220 * s) / 2, thanksY + 90 * s, 220 * s, 54 * s), "Quit", s)) Quit();
            }
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Label(Rect r, string text, GUIStyle st, Color c, float alpha)
        {
            if (alpha <= 0f) return;
            st.normal.textColor = new Color(c.r, c.g, c.b, alpha);
            GUI.Label(r, text, st);
        }

        void Shadowed(Rect r, string text, GUIStyle st, float alpha)
        {
            st.normal.textColor = new Color(0f, 0f, 0f, 0.6f * alpha);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, st);
            st.normal.textColor = new Color(1f, 1f, 1f, alpha);
            GUI.Label(r, text, st);
        }

        bool Button(Rect r, string text, float s)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, hover ? new Color(0.9f, 0.9f, 0.88f) : new Color(0.75f, 0.75f, 0.73f), 0f, 8 * s);
            button.fontSize = Mathf.RoundToInt(24 * s);
            button.normal.textColor = new Color(0.1f, 0.1f, 0.12f);
            GUI.Label(r, text, button);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void MakeStyles()
        {
            if (big != null) return;
            var font = Resources.Load<Font>("Fonts/MAIN FONT");
            GUIStyle Make(FontStyle fs, TextAnchor a) => new GUIStyle(GUI.skin.label) { font = font, fontStyle = fs, alignment = a, wordWrap = true };
            big = Make(FontStyle.Normal, TextAnchor.MiddleCenter);
            mid = Make(FontStyle.Bold, TextAnchor.MiddleCenter);
            small = Make(FontStyle.Bold, TextAnchor.MiddleCenter);
            heading = Make(FontStyle.Normal, TextAnchor.MiddleCenter);
            nameStyle = Make(FontStyle.Bold, TextAnchor.MiddleCenter);
            captionStyle = Make(FontStyle.Bold, TextAnchor.MiddleLeft);
            button = Make(FontStyle.Bold, TextAnchor.MiddleCenter);
        }
    }
}
