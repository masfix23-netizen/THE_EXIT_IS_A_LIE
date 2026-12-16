using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// ENDING 03 — FREEDOM. The white door at the end of the white room, with the Reality Essence: this time it
    /// really opens. Sunlight floods in, there's open ground and sky beyond, and you walk out.
    /// Self-contained: hooked onto <see cref="FinalRoom.OpenedWithEssence"/>; separate from the False Exit.
    /// </summary>
    public class FreedomEnding : MonoBehaviour
    {
        public static bool Playing { get; private set; }

        public const string EndingTitle = "EMPLOYMENT ENDED";
        public const string EndingNumber = "ENDING: 3/3";
        public const string EndingName = "FREEDOM";
        public const string EndingKind = "Good Ending";
        bool handedOver;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Playing = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook() => FinalRoom.OpenedWithEssence += Play;

        public static void Play(FinalRoom room)
        {
            if (Playing || room == null) return;
            Playing = true;
            new GameObject("Freedom Ending").AddComponent<FreedomEnding>().room = room;
        }

        FinalRoom room;
        Transform rig;
        Camera cine, main;
        float white, endTime = -1f;
        GUIStyle titleStyle, nameStyle, buttonStyle;

        void Start() => StartCoroutine(Run());

        IEnumerator Run()
        {
            FirstPersonController.InputBlocked = true;
            Dialogue.NoSkip = true;
            main = Camera.main;
            rig = FxKit.CineRig(out cine);
            cine.farClipPlane = 600f;

            Transform door = room.Door;
            Vector3 doorCenter = door.position;
            Vector3 view = doorCenter + Vector3.back * 1.5f + Vector3.up * 0.5f;

            // To the door.
            Vector3 p0 = rig.position; Quaternion r0 = rig.rotation;
            Quaternion atDoor = Quaternion.LookRotation(doorCenter + Vector3.up * 0.1f - view);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.8f)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                rig.SetPositionAndRotation(Vector3.Lerp(p0, view, e), Quaternion.Slerp(r0, atDoor, e));
                yield return null;
            }

            // The handle turns. It isn't locked.
            var handle = room.DoorHandle;
            Quaternion rest = handle.localRotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.4f) { handle.localRotation = rest * Quaternion.Euler(0f, 0f, -35f * t); yield return null; }
            if (GameAudio.I != null) GameAudio.Play2D(GameAudio.I.doorUnlock, 0.8f, GameAudio.Channel.SFX);
            yield return new WaitForSeconds(0.5f);

            // It opens. Light pours in.
            if (GameAudio.I != null) GameAudio.Play2D(GameAudio.I.doorOpen, 0.9f, GameAudio.Channel.SFX);
            var wind = FxKit.Source(gameObject, FxKit.Loop(true), 0f, true, GameAudio.Channel.Ambience);
            wind.pitch = 0.7f;
            var music = FxKit.Source(gameObject, GameAudio.I != null ? GameAudio.I.endingMusic : null, 0f, true, GameAudio.Channel.Music);
            if (room.Sun != null) room.Sun.enabled = true;
            Vector3 hinge = doorCenter + Vector3.left * (door.localScale.x * 0.5f);
            float swung = 0f;
            Color fog0 = RenderSettings.fogColor, sky = new Color(0.62f, 0.78f, 0.95f);
            float dens0 = RenderSettings.fogDensity;
            cine.clearFlags = CameraClearFlags.SolidColor;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 2.6f)
            {
                float e = 1f - Mathf.Pow(1f - t, 3f);
                float angle = -100f * e;   // swings outwards, away from you
                door.RotateAround(hinge, Vector3.up, angle - swung);
                swung = angle;
                RenderSettings.fogColor = Color.Lerp(fog0, sky, t);
                RenderSettings.fogDensity = Mathf.Lerp(dens0, 0.004f, t);
                cine.backgroundColor = Color.Lerp(fog0, sky, t);
                if (room.Sun != null) room.Sun.intensity = Mathf.Lerp(0f, 1.4f, t);
                wind.volume = 0.25f * t;
                music.volume = 0.45f * t;
                yield return null;
            }

            // Out.
            yield return new WaitForSeconds(0.8f);
            Vector3 from = rig.position;
            Vector3 outside = doorCenter + Vector3.forward * 9f + Vector3.up * 0.55f;
            Quaternion lookOut = rig.rotation;
            Quaternion skyward = Quaternion.LookRotation(Vector3.forward + Vector3.up * 0.25f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 6f)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                rig.position = Vector3.Lerp(from, outside, e) + Vector3.up * Mathf.Sin(t * 30f) * 0.01f * (1f - e);   // walking
                rig.rotation = Quaternion.Slerp(lookOut, skyward, Mathf.SmoothStep(0f, 1f, (t - 0.4f) / 0.6f));
                white = Mathf.Clamp01((t - 0.65f) / 0.35f);
                yield return null;
            }
            white = 1f;
            yield return new WaitForSeconds(0.8f);

            // The ending screen, the same as the others (but white), then the credits.
            EndingCutscene.PlayCard(EndingNumber, EndingName, EndingKind, new Color(0.2f, 0.55f, 0.5f), true, false);
            handedOver = true;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 4f) { wind.volume = 0.25f * (1f - t); yield return null; }
            wind.Stop();
        }

        // ------------------------------------------------------------------ the ending card

        void OnGUI()
        {
            if (handedOver) return;   // the ending screen is up
            if (Event.current.type != EventType.Repaint && endTime < 0f) return;
            var full = new Rect(0, 0, Screen.width, Screen.height);
            var paper = new Color(0.96f, 0.95f, 0.92f);
            GUI.depth = -2500;
            if (Event.current.type == EventType.Repaint && white > 0.001f)
                GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(paper.r, paper.g, paper.b, white), 0f, 0f);
            if (endTime < 0f) return;

            MakeStyles();
            float s = Screen.height / 720f;
            float t = Time.time - endTime;
            titleStyle.fontSize = Mathf.RoundToInt(54 * s);
            nameStyle.fontSize = Mathf.RoundToInt(24 * s);
            int letters = Mathf.Clamp(Mathf.FloorToInt(t * 12f), 0, EndingTitle.Length);
            Label(new Rect(0, Screen.height * 0.38f, Screen.width, 80 * s), EndingTitle.Substring(0, letters), titleStyle, new Color(0.12f, 0.12f, 0.13f), 1f);
            Label(new Rect(0, Screen.height * 0.38f + 85 * s, Screen.width, 40 * s), EndingName, nameStyle, new Color(0.25f, 0.5f, 0.55f), Mathf.Clamp01((t - 2.2f) / 1.5f));
            if (t > 4.5f)
            {
                float a = Mathf.Clamp01((t - 4.5f) / 1f);
                if (Button(new Rect(Screen.width / 2f - 232 * s, Screen.height * 0.7f, 220 * s, 54 * s), "Main Menu", s, a)) GameReset.ToMainMenu();
                if (WebPlatform.CanQuit && Button(new Rect(Screen.width / 2f + 12 * s, Screen.height * 0.7f, 220 * s, 54 * s), "Quit", s, a)) Quit();
            }
        }

        bool Button(Rect r, string text, float s, float alpha)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                                hover ? new Color(0.8f, 0.8f, 0.78f, alpha) : new Color(0.88f, 0.87f, 0.84f, alpha), 0f, 6 * s);
                if (hover) GUI.DrawTexture(new Rect(r.x, r.y, 4 * s, r.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.25f, 0.5f, 0.55f, alpha), 0f, 0f);
                buttonStyle.fontSize = Mathf.RoundToInt(22 * s);
                Label(r, text, buttonStyle, new Color(0.15f, 0.15f, 0.16f), alpha);
            }
            return alpha > 0.5f && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void Label(Rect r, string text, GUIStyle st, Color c, float alpha)
        {
            if (alpha <= 0f || string.IsNullOrEmpty(text)) return;
            GameSettings.Paint(st, new Color(c.r, c.g, c.b, alpha));
            GUI.Label(r, text, st);
        }

        void MakeStyles()
        {
            if (titleStyle != null) return;
            var font = Resources.Load<Font>("Fonts/MAIN FONT");
            titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, font = font };
            nameStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false, font = font };
            buttonStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, font = font };
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
