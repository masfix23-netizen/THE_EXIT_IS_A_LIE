using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The main menu, shown when the game starts: a lone office desk under a flickering bulb in the dark, with an
    /// EXIT sign glowing somewhere far off. Play, Settings (mouse sensitivity and keybinds) and Exit.
    /// In the game, Esc pauses and opens the same settings.
    ///
    /// The little scene is built in code, far below the level, out of the props in Resources/MainMenu, and is
    /// removed once you press Play. Nothing in the level is touched.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        public const string Title = "THE EXIT IS A LIE";
        public const string Tagline = "Another day at the office.";

        enum Mode { Main, Settings, Pause, Hidden }

        static MainMenu instance;

        /// <summary>The main menu or the pause menu is up (the game waits).</summary>
        public static bool Showing => instance != null && instance.mode != Mode.Hidden;
        /// <summary>The main menu (not the pause menu) is up: the game hasn't started yet.</summary>
        public static bool AtStart => instance != null && instance.atStart;

        Mode mode = Mode.Main;
        Mode settingsReturn = Mode.Main;
        bool atStart = true;
        float fade;          // 0 = clear, 1 = black (drawn over everything)
        bool leaving;
        GameSettings.Action? rebinding;

        // The scene
        static readonly Vector3 SetOrigin = new Vector3(0f, -400f, 0f);
        Transform set;
        Camera cam;
        Light bulb, screenGlow, exitGlow, lampLight;
        Transform bulbPivot;
        TextMesh exitSign;
        float bulbBase, lampBase, exitBase;
        AudioSource music;
        const float MusicVolume = 0.55f;

        // What we changed and put back
        readonly List<Light> sunsOff = new List<Light>();
        Color ambientLight, ambientSky, ambientEquator, ambientGround;
        float ambientIntensity;
        bool fogWas;
        Color fogColorWas;
        FogMode fogModeWas;
        float fogStartWas, fogEndWas;
        CursorLockMode cursorWas;
        bool cursorVisibleWas, blockedWas;

        GUIStyle titleStyle, taglineStyle, buttonStyle, labelStyle, smallStyle, headingStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindObjectOfType<FirstPersonController>() == null) return;   // not the game scene
            instance = new GameObject("Main Menu").AddComponent<MainMenu>();
        }

        // ------------------------------------------------------------------ opening and closing

        void Start()
        {
            Time.timeScale = 0f;
            FirstPersonController.InputBlocked = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            BuildSet();
            StartCoroutine(FadeTo(0f, 1.5f, 1f));
            StartCoroutine(MenuMusic());
        }

        /// <summary>The menu music: a second of silence, then it slowly fades in.</summary>
        IEnumerator MenuMusic()
        {
            var clip = GameAudio.I != null ? GameAudio.I.menuMusic : null;
            if (clip == null) yield break;
            music = gameObject.AddComponent<AudioSource>();
            music.clip = clip;
            music.loop = true;
            music.spatialBlend = 0f;
            music.volume = 0f;
            music.ignoreListenerPause = true;
            music.playOnAwake = false;
            GameAudio.Route(music, GameAudio.Channel.Music);
            // A browser won't play any sound until the player has clicked or pressed something on the page.
            if (WebPlatform.Active)
            {
                if (Disclaimer)
                    while (Disclaimer) yield return null;   // its Continue click lets the sound in
                else
                {
                    waitingForClick = true;
                    while (!(Input.anyKeyDown || Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1))) yield return null;
                    waitingForClick = false;
                }
            }
            yield return new WaitForSecondsRealtime(1f);
            if (!atStart || leaving) yield break;
            music.Play();
            for (float t = 0f; t < 1f && !leaving; t += Time.unscaledDeltaTime / 6f)
            {
                music.volume = MusicVolume * t * t;
                yield return null;
            }
            if (!leaving) music.volume = MusicVolume;
        }

        IEnumerator FadeMusicOut(float seconds)
        {
            if (music == null) yield break;
            float v = music.volume;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                music.volume = v * (1f - t);
                yield return null;
            }
            music.Stop();
            Destroy(music);
            music = null;
        }

        IEnumerator Play()
        {
            leaving = true;
            StartCoroutine(FadeMusicOut(1.6f));
            yield return FadeTo(1f, 0.9f);
            TearDownSet();
            mode = Mode.Hidden;
            atStart = false;
            Time.timeScale = 1f;
            FirstPersonController.InputBlocked = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            leaving = false;
            // The apartment fades in from black by itself; anywhere else, fade back in here.
            if (Apartment.Instance != null && Apartment.Active) fade = 0f;
            else yield return FadeTo(0f, 1f);
        }

        void Pause()
        {
            mode = Mode.Pause;
            cursorWas = Cursor.lockState;
            cursorVisibleWas = Cursor.visible;
            blockedWas = FirstPersonController.InputBlocked;
            FirstPersonController.InputBlocked = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Resume()
        {
            mode = Mode.Hidden;
            rebinding = null;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            FirstPersonController.InputBlocked = blockedWas;
            // You only pause while walking about, so the mouse goes back to looking around.
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        bool waitingForClick, hadLock;

        /// <summary>
        /// The browser version opens on a short notice (headphones; the download is the better way to play). Shown once
        /// per visit; its Continue click is also the click a browser needs before it lets the game make sound.
        /// </summary>
        static bool disclaimerSeen;
        bool Disclaimer => WebPlatform.Active && !disclaimerSeen;

        void Update()
        {
            if (rebinding == null)
            {
                // Escape always backs out of Settings. Pausing: Escape on Windows; P or Tab in the browser, where Escape
                // belongs to the browser (it lets go of the mouse, and that pauses the game too: see below).
                if (Input.GetKeyDown(KeyCode.Escape) && mode == Mode.Settings) mode = settingsReturn;
                else if (WebPlatform.PauseKeyDown)
                {
                    if (mode == Mode.Pause) Resume();
                    else if (mode == Mode.Hidden && !FirstPersonController.InputBlocked && !EndingCutscene.Playing) Pause();
                }
            }
            if (WebPlatform.FullscreenKeyDown && rebinding == null) WebPlatform.ToggleFullscreen();
            if (WebPlatform.Active) BrowserMouse();
            if (set != null) AnimateSet();
            if (Showing && !leaving)
            {
                // (The player locks the mouse when the game starts; the menu needs it.)
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                FirstPersonController.InputBlocked = true;
                if (Time.timeScale != 0f) Time.timeScale = 0f;
            }
        }

        bool Playing => mode == Mode.Hidden && !atStart && !leaving && !FirstPersonController.InputBlocked && !EndingCutscene.Playing && Time.timeScale > 0f;

        /// <summary>
        /// In the browser, the mouse is let go whenever the player presses Escape (or switches away). If that happens while
        /// walking about, the game pauses, so the two never fight; clicking Resume (then in the game) takes the mouse back.
        /// </summary>
        void BrowserMouse()
        {
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            // Switching fullscreen can let go of the mouse for a moment: that isn't the player leaving (click to carry on).
            bool switching = Time.unscaledTime - WebPlatform.FullscreenChangedAt < 1.5f;
            if (Playing && hadLock && !locked && !switching) Pause();
            hadLock = locked && Playing;
        }

        void OnApplicationFocus(bool focused)
        {
            if (!WebPlatform.Active) return;
            // A browser tab in the background barely runs: pause the game rather than let it drift, and hush the menu music.
            if (!focused && Playing) Pause();
            if (music != null && atStart) { if (focused) music.UnPause(); else music.Pause(); }
        }

        IEnumerator FadeTo(float to, float seconds, float delay = 0f)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            float from = fade;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                fade = Mathf.Lerp(from, to, t);
                yield return null;
            }
            fade = to;
        }

        // ------------------------------------------------------------------ the little scene

        void BuildSet()
        {
            fade = 1f;
            set = new GameObject("Main menu scene").transform;
            set.position = SetOrigin;

            // Darkness: no sun, almost no ambient light, black fog.
            foreach (var l in FindObjectsOfType<Light>())
                if (l.type == LightType.Directional && l.enabled) { l.enabled = false; sunsOff.Add(l); }
            ambientLight = RenderSettings.ambientLight; ambientSky = RenderSettings.ambientSkyColor;
            ambientEquator = RenderSettings.ambientEquatorColor; ambientGround = RenderSettings.ambientGroundColor;
            ambientIntensity = RenderSettings.ambientIntensity;
            fogWas = RenderSettings.fog; fogColorWas = RenderSettings.fogColor; fogModeWas = RenderSettings.fogMode;
            fogStartWas = RenderSettings.fogStartDistance; fogEndWas = RenderSettings.fogEndDistance;
            var dark = new Color(0.025f, 0.025f, 0.03f);
            RenderSettings.ambientLight = dark; RenderSettings.ambientSkyColor = dark;
            RenderSettings.ambientEquatorColor = dark; RenderSettings.ambientGroundColor = dark * 0.5f;
            RenderSettings.ambientIntensity = 0.3f;
            RenderSettings.fog = true; RenderSettings.fogColor = Color.black; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 3f; RenderSettings.fogEndDistance = 13f;

            // The floor: the office carpet, if we can find it.
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            Destroy(floor.GetComponent<Collider>());
            floor.transform.SetParent(set, false);
            floor.transform.localScale = new Vector3(2.4f, 1f, 2.4f);
            var floorMat = FloorMaterial();
            if (floorMat != null)
            {
                var m = new Material(floorMat);
                m.mainTextureScale = new Vector2(12f, 12f);
                floor.GetComponent<Renderer>().sharedMaterial = m;
            }
            else floor.GetComponent<Renderer>().sharedMaterial = FxKit.Mat(new Color(0.18f, 0.18f, 0.19f), 0.15f);

            // The desk, with an old computer on it, and an empty chair pushed back from it.
            var desk = Prop("Desk", Vector3.zero, 0f);
            Bounds db = desk != null ? Bounds(desk) : new Bounds(SetOrigin + Vector3.up * 0.37f, new Vector3(1.4f, 0.74f, 0.7f));
            if (desk != null && db.size.z > db.size.x) { desk.Rotate(0f, 90f, 0f, Space.World); db = Bounds(desk); Sit(desk, Vector3.zero); db = Bounds(desk); }
            float top = TopOf(desk, db);
            Vector3 deskTop = new Vector3(0f, top - SetOrigin.y, 0f);
            float back = db.extents.z * 0.45f;
            var monitor = Prop("Monitor", deskTop + new Vector3(-0.1f, 0f, back), 180f);
            Prop("Keyboard", deskTop + new Vector3(-0.1f, 0f, -back * 0.6f), 180f);
            Prop("Paper", deskTop + new Vector3(db.extents.x * 0.55f, 0f, -0.05f), 160f);
            var lamp = Prop("Lamp", deskTop + new Vector3(-db.extents.x * 0.7f, 0f, back * 0.8f), 200f);
            Prop("Chair", new Vector3(0.35f, 0f, -db.extents.z - 0.55f), 25f);
            Prop("Cabinet", new Vector3(db.extents.x + 0.9f, 0f, 0.6f), 190f);
            foreach (var c in set.GetComponentsInChildren<Collider>()) Destroy(c);

            if (lamp != null)
            {
                lampLight = lamp.GetComponentInChildren<Light>();
                if (lampLight != null) { lampLight.color = new Color(1f, 0.78f, 0.55f); lampLight.intensity = 0.5f; lampLight.range = 2.5f; lampBase = 0.5f; }
            }

            // The computer screen's cold glow.
            Vector3 screenAt = monitor != null ? Bounds(monitor).center : SetOrigin + deskTop + Vector3.up * 0.25f;
            screenGlow = MakeLight("Screen glow", screenAt + new Vector3(0f, 0f, -0.35f), new Color(0.45f, 0.75f, 0.7f), 0.7f, 2.2f, LightShadows.None);

            // A bare bulb hanging over the desk, swinging a little, flickering.
            bulbPivot = new GameObject("Bulb").transform;
            bulbPivot.SetParent(set, false);
            bulbPivot.localPosition = new Vector3(0.1f, 3.2f, 0.05f);
            var cord = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(cord.GetComponent<Collider>());
            cord.transform.SetParent(bulbPivot, false);
            cord.transform.localPosition = new Vector3(0f, -0.45f, 0f);
            cord.transform.localScale = new Vector3(0.01f, 0.45f, 0.01f);
            // (Proper URP materials: a primitive's own default material draws purple in a build.)
            cord.GetComponent<Renderer>().sharedMaterial = FxKit.Mat(new Color(0.05f, 0.05f, 0.05f), 0.3f);
            var glass = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(glass.GetComponent<Collider>());
            glass.transform.SetParent(bulbPivot, false);
            glass.transform.localPosition = new Vector3(0f, -0.95f, 0f);
            glass.transform.localScale = Vector3.one * 0.09f;
            glass.GetComponent<Renderer>().sharedMaterial = FxKit.Mat(new Color(1f, 0.9f, 0.7f), 0.8f, new Color(1f, 0.8f, 0.55f) * 3f);
            glass.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bulb = MakeLight("Bulb light", Vector3.zero, new Color(1f, 0.82f, 0.6f), 1.6f, 6f, LightShadows.Soft);
            bulb.transform.SetParent(bulbPivot, false);
            bulb.transform.localPosition = new Vector3(0f, -1.0f, 0f);
            bulbBase = 1.6f;

            // Far away in the dark: an EXIT sign.
            var signGo = new GameObject("EXIT sign");
            signGo.transform.SetParent(set, false);
            signGo.transform.localPosition = new Vector3(-3.2f, 2.3f, 8.5f);
            signGo.transform.localRotation = Quaternion.Euler(0f, -15f, 0f);
            exitSign = signGo.AddComponent<TextMesh>();
            exitSign.text = "EXIT";
            exitSign.anchor = TextAnchor.MiddleCenter;
            exitSign.characterSize = 0.06f;
            exitSign.fontSize = 64;
            exitSign.color = new Color(0.35f, 1f, 0.45f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null)
            {
                exitSign.font = font;
                signGo.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
            exitGlow = MakeLight("EXIT glow", signGo.transform.position + Vector3.back * 0.3f, new Color(0.3f, 1f, 0.4f), 0.5f, 2.5f, LightShadows.None);
            exitBase = 0.5f;

            // The camera, looking at the desk from the dark.
            cam = new GameObject("Main menu camera").AddComponent<Camera>();
            cam.transform.SetParent(set, false);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 30f;
            cam.fieldOfView = 50f;
            cam.depth = 100f;   // over the game's own camera
            AnimateSet();
        }

        Transform Prop(string name, Vector3 bottomCenter, float yaw)
        {
            var prefab = Resources.Load<GameObject>("MainMenu/" + name);
            if (prefab == null) return null;
            var t = Instantiate(prefab, set).transform;
            t.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Sit(t, bottomCenter);
            return t;
        }

        /// <summary>Moves something so the middle of its bottom is at bottomCenter (relative to the set).</summary>
        void Sit(Transform t, Vector3 bottomCenter)
        {
            t.position = SetOrigin + bottomCenter;
            var b = Bounds(t);
            Vector3 want = SetOrigin + bottomCenter;
            t.position += new Vector3(want.x - b.center.x, want.y - b.min.y + 0.002f, want.z - b.center.z);
        }

        static float TopOf(Transform desk, Bounds b)
        {
            if (desk == null) return b.max.y;
            // The desk top is the highest flat part: in case of a hutch, the box's top is a fair guess anyway.
            return b.max.y;
        }

        Light MakeLight(string name, Vector3 worldPos, Color c, float intensity, float range, LightShadows shadows)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(set, true);
            l.transform.position = worldPos;
            l.type = LightType.Point;
            l.color = c;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows;
            return l;
        }

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static Material FloorMaterial()
        {
            foreach (var r in FindObjectsOfType<MeshRenderer>())
                if (r.name.Contains("Floor") && r.sharedMaterial != null && r.sharedMaterial.mainTexture != null &&
                    r.GetComponentInParent<LevelLoopCopy>() == null && r.GetComponentInParent<Apartment>() == null)
                    return r.sharedMaterial;
            return null;
        }

        void AnimateSet()
        {
            float t = Time.unscaledTime;
            // The camera drifts slowly around the desk.
            float ang = Mathf.Sin(t * 0.07f) * 14f + 35f;
            Vector3 orbit = Quaternion.Euler(0f, ang, 0f) * new Vector3(0f, 0f, -3.4f);
            cam.transform.position = SetOrigin + orbit + new Vector3(0f, 1.55f + Mathf.Sin(t * 0.23f) * 0.04f, 0f);
            cam.transform.LookAt(SetOrigin + new Vector3(0.25f, 0.85f, 0.4f));

            // The bulb sways on its cord and flickers now and then.
            bulbPivot.localRotation = Quaternion.Euler(Mathf.Sin(t * 0.9f) * 3f, 0f, Mathf.Sin(t * 0.6f + 1f) * 4f);
            float flick = Flicker(t, 7.3f);
            bulb.intensity = bulbBase * flick;
            if (lampLight != null) lampLight.intensity = lampBase * (0.9f + 0.1f * Mathf.PerlinNoise(t * 3f, 0.5f));
            screenGlow.intensity = 0.6f + 0.1f * Mathf.PerlinNoise(t * 6f, 2f);
            float exitOn = Flicker(t + 3.1f, 11.7f) > 0.5f ? 1f : 0.05f;
            exitGlow.intensity = exitBase * exitOn;
            exitSign.color = new Color(0.35f, 1f, 0.45f, exitOn > 0.5f ? 1f : 0.15f);
        }

        /// <summary>Mostly on, with a burst of flickering every period seconds.</summary>
        static float Flicker(float t, float period)
        {
            float phase = Mathf.Repeat(t, period);
            if (phase > 0.9f) return 0.85f + 0.15f * Mathf.PerlinNoise(t * 2f, 0f);
            return Mathf.PerlinNoise(t * 40f, 1f) > 0.45f ? 1f : 0.08f;
        }

        void TearDownSet()
        {
            if (set != null) Destroy(set.gameObject);
            set = null;
            foreach (var l in sunsOff) if (l != null) l.enabled = true;
            sunsOff.Clear();
            RenderSettings.ambientLight = ambientLight; RenderSettings.ambientSkyColor = ambientSky;
            RenderSettings.ambientEquatorColor = ambientEquator; RenderSettings.ambientGroundColor = ambientGround;
            RenderSettings.ambientIntensity = ambientIntensity;
            RenderSettings.fog = fogWas; RenderSettings.fogColor = fogColorWas; RenderSettings.fogMode = fogModeWas;
            RenderSettings.fogStartDistance = fogStartWas; RenderSettings.fogEndDistance = fogEndWas;
        }

        // ------------------------------------------------------------------ the menus

        void MakeStyles()
        {
            if (titleStyle != null) return;
            var font = Resources.Load<Font>("Fonts/MAIN FONT");
            GUIStyle Make(FontStyle fs, TextAnchor a) => new GUIStyle(GUI.skin.label) { font = font, fontStyle = fs, alignment = a, wordWrap = false };
            titleStyle = Make(FontStyle.Bold, TextAnchor.MiddleLeft);
            taglineStyle = Make(FontStyle.Normal, TextAnchor.MiddleLeft);
            buttonStyle = Make(FontStyle.Bold, TextAnchor.MiddleLeft);
            labelStyle = Make(FontStyle.Normal, TextAnchor.MiddleLeft);
            smallStyle = Make(FontStyle.Normal, TextAnchor.MiddleCenter);
            headingStyle = Make(FontStyle.Bold, TextAnchor.MiddleLeft);
        }

        void OnGUI()
        {
            if (mode == Mode.Hidden && fade <= 0.001f) return;
            GUI.depth = -3000;   // over everything, the game's own fades included
            MakeStyles();
            float s = Screen.height / 720f;
            var full = new Rect(0, 0, Screen.width, Screen.height);

            if (mode == Mode.Settings) CatchKey();

            if (mode == Mode.Pause || (mode == Mode.Settings && settingsReturn == Mode.Pause))
                GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, 0.72f), 0f, 0f);
            else if (mode != Mode.Hidden)
            {
                // A soft dark band on the left, under the menu.
                for (int i = 0; i < 12; i++)
                    GUI.DrawTexture(new Rect(0, 0, Screen.width * (0.55f - i * 0.03f), Screen.height), Texture2D.whiteTexture,
                                    ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, 0.07f), 0f, 0f);
            }

            if (Disclaimer && mode == Mode.Main && !leaving)
            {
                DisclaimerPage(s);
                return;
            }

            if (!leaving)
            {
                if (mode == Mode.Main) MainPage(s);
                else if (mode == Mode.Pause) PausePage(s);
                else if (mode == Mode.Settings) SettingsPage(s);
            }

            if (fade > 0.001f)
                GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, fade), 0f, 0f);
        }

        void DisclaimerPage(float s)
        {
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.02f, 0.02f, 0.025f, 1f), 0f, 0f);
            float w = Mathf.Min(720 * s, Screen.width - 40 * s), x = (Screen.width - w) / 2f, y = Screen.height * 0.2f;

            var head = new GUIStyle(titleStyle) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(44 * s) };
            Shadowed(new Rect(x, y, w, 60 * s), "DISCLAIMER", head, new Color(0.8f, 0.22f, 0.18f));
            y += 84 * s;

            var body = new GUIStyle(taglineStyle) { alignment = TextAnchor.UpperCenter, wordWrap = true, fontSize = Mathf.RoundToInt(20 * s) };
            GameSettings.Paint(body, new Color(0.88f, 0.86f, 0.8f));
            GUI.Label(new Rect(x, y, w, 34 * s), "Headphones are recommended. Sound matters in this game.", body);
            y += 54 * s;
            body.fontSize = Mathf.RoundToInt(17 * s);
            GameSettings.Paint(body, new Color(0.7f, 0.69f, 0.65f));
            GUI.Label(new Rect(x, y, w, 70 * s),
                "You're playing the browser version. It's fine to play here, but the official download (Windows .exe) " +
                "is the recommended way to play: smoother, with better lighting and sound.", body);
            y += 84 * s;
            body.fontSize = Mathf.RoundToInt(15 * s);
            GameSettings.Paint(body, new Color(0.55f, 0.55f, 0.53f));
            GUI.Label(new Rect(x, y, w, 50 * s), "Graphics start on Low (change it in Settings). Press F for fullscreen, P or Tab to pause.", body);
            y += 70 * s;

            if (Button(new Rect((Screen.width - 240 * s) / 2f, y, 240 * s, 50 * s), "Continue", s, false, true))
                disclaimerSeen = true;
        }

        void MainPage(float s)
        {
            float x = 80 * s, y = Screen.height * 0.3f;
            titleStyle.fontSize = Mathf.RoundToInt(58 * s);
            Shadowed(new Rect(x, y, Screen.width, 70 * s), Title, titleStyle, new Color(0.92f, 0.9f, 0.84f));
            taglineStyle.fontSize = Mathf.RoundToInt(18 * s);
            Shadowed(new Rect(x + 4 * s, y + 66 * s, Screen.width, 30 * s), Tagline, taglineStyle, new Color(0.6f, 0.6f, 0.58f));

            y += 150 * s;
            if (Button(new Rect(x, y, 260 * s, 50 * s), "Play", s)) StartCoroutine(Play());
            if (Button(new Rect(x, y + 62 * s, 260 * s, 50 * s), "Settings", s)) { settingsReturn = Mode.Main; mode = Mode.Settings; }
            if (WebPlatform.CanQuit && Button(new Rect(x, y + 124 * s, 260 * s, 50 * s), "Exit", s)) Quit();
            if (waitingForClick)
            {
                taglineStyle.fontSize = Mathf.RoundToInt(16 * s);
                Shadowed(new Rect(x + 4 * s, Screen.height - 60 * s, Screen.width, 30 * s), "Click anywhere to turn on sound", taglineStyle,
                         new Color(0.6f, 0.6f, 0.58f, 0.5f + 0.4f * Mathf.Sin(Time.unscaledTime * 3f)));
            }
        }

        void PausePage(float s)
        {
            float x = (Screen.width - 260 * s) / 2f, y = Screen.height * 0.32f;
            titleStyle.fontSize = Mathf.RoundToInt(40 * s);
            var c = new GUIStyle(titleStyle) { alignment = TextAnchor.MiddleCenter };
            Shadowed(new Rect(0, y - 70 * s, Screen.width, 60 * s), "PAUSED", c, new Color(0.92f, 0.9f, 0.84f));
            if (Button(new Rect(x, y, 260 * s, 50 * s), "Resume", s)) Resume();
            if (Button(new Rect(x, y + 62 * s, 260 * s, 50 * s), "Settings", s)) { settingsReturn = Mode.Pause; mode = Mode.Settings; }
            if (WebPlatform.CanQuit)
            {
                if (Button(new Rect(x, y + 124 * s, 260 * s, 50 * s), "Exit game", s)) Quit();
            }
            else
            {
                // The browser can't close the game: back to the main menu instead.
                if (Button(new Rect(x, y + 124 * s, 260 * s, 50 * s), "Main Menu", s)) GameReset.ToMainMenu();
                taglineStyle.fontSize = Mathf.RoundToInt(15 * s);
                var hint = new GUIStyle(taglineStyle) { alignment = TextAnchor.MiddleCenter };
                Shadowed(new Rect(0, y + 190 * s, Screen.width, 26 * s), "P or Tab pauses. After Resume, click in the game to look around.", hint, new Color(0.6f, 0.6f, 0.58f));
            }
        }

        void SettingsPage(float s)
        {
            float w = 560 * s;
            var box = new Rect(settingsReturn == Mode.Main ? 70 * s : (Screen.width - w) / 2f, Screen.height * 0.1f, w, Screen.height * 0.8f);
            GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.06f, 0.06f, 0.07f, 0.88f), 0f, 10 * s);
            float x = box.x + 28 * s, y = box.y + 20 * s, inner = box.width - 56 * s;

            headingStyle.fontSize = Mathf.RoundToInt(30 * s);
            GameSettings.Paint(headingStyle, new Color(0.92f, 0.9f, 0.84f));
            GUI.Label(new Rect(x, y, inner, 40 * s), "SETTINGS", headingStyle);
            y += 56 * s;

            // Mouse sensitivity
            labelStyle.fontSize = Mathf.RoundToInt(18 * s);
            GameSettings.Paint(labelStyle, new Color(0.85f, 0.84f, 0.8f));
            float sens = GameSettings.MouseSensitivity;
            GUI.Label(new Rect(x, y, inner, 26 * s), "Mouse sensitivity", labelStyle);
            GUI.Label(new Rect(x + inner - 60 * s, y, 60 * s, 26 * s), sens.ToString("0.0"), labelStyle);
            y += 30 * s;
            float newSens = GUI.HorizontalSlider(new Rect(x, y + 6 * s, inner, 20 * s), sens, 0.2f, 8f);
            if (Mathf.Abs(newSens - sens) > 0.001f) GameSettings.MouseSensitivity = Mathf.Round(newSens * 10f) / 10f;
            y += 40 * s;

            // Graphics quality
            GUI.Label(new Rect(x, y + 4 * s, inner * 0.3f, 26 * s), "Graphics", labelStyle);
            float gx = x + inner * 0.3f, gw = (inner * 0.7f - 16 * s) / 3f;
            for (int i = 0; i < 3; i++)
            {
                var tier = (GraphicsTier)i;
                if (Button(new Rect(gx + i * (gw + 8 * s), y, gw, 34 * s), GraphicsQuality.Labels[i], s, GraphicsQuality.Current == tier, true))
                    GraphicsQuality.Set(tier);
            }
            y += 46 * s;

            // Keybinds
            headingStyle.fontSize = Mathf.RoundToInt(20 * s);
            GUI.Label(new Rect(x, y, inner, 30 * s), "KEYBINDS", headingStyle);
            y += 36 * s;
            float row = 34 * s;
            foreach (var a in GameSettings.Actions)
            {
                GUI.Label(new Rect(x, y, inner * 0.6f, row - 6 * s), GameSettings.Label(a), labelStyle);
                bool waiting = rebinding == a;
                string key = waiting ? "Press a key..." : GameSettings.Name(a);
                if (Button(new Rect(x + inner * 0.55f, y, inner * 0.45f, row - 6 * s), key, s, waiting, true))
                    rebinding = waiting ? (GameSettings.Action?)null : a;
                y += row;
            }
            smallStyle.fontSize = Mathf.RoundToInt(13 * s);
            GameSettings.Paint(smallStyle, new Color(0.55f, 0.55f, 0.53f));
            GUI.Label(new Rect(x, y, inner, 22 * s), rebinding != null ? "Press the new key (Esc to cancel)." : (WebPlatform.Active ? "Click a key to change it. P or Tab pauses the game, F is fullscreen." : "Click a key to change it. Esc pauses the game."), smallStyle);
            y += 32 * s;

            float bw = (inner - 24 * s) / 3f;
            // Fullscreen switches on the press itself (a browser only allows it during the click).
            var full = new Rect(x, box.yMax - 66 * s, bw, 46 * s);
            if (Event.current.type == EventType.MouseDown && full.Contains(Event.current.mousePosition))
            {
                WebPlatform.ToggleFullscreen();
                Event.current.Use();
            }
            Button(full, Screen.fullScreen ? "Fullscreen: On" : "Fullscreen: Off", s, false, true);
            if (Button(new Rect(x + bw + 12 * s, box.yMax - 66 * s, bw, 46 * s), "Reset keys", s, false, true)) { GameSettings.ResetKeys(); rebinding = null; }
            if (Button(new Rect(x + 2 * (bw + 12 * s), box.yMax - 66 * s, bw, 46 * s), "Back", s, false, true)) { rebinding = null; mode = settingsReturn; }
        }

        /// <summary>While a keybind is waiting, the next key pressed becomes its key.</summary>
        void CatchKey()
        {
            if (rebinding == null) return;
            var e = Event.current;
            if (e.type != EventType.KeyDown || e.keyCode == KeyCode.None) return;
            if (e.keyCode != KeyCode.Escape) GameSettings.SetKey(rebinding.Value, e.keyCode);
            rebinding = null;
            e.Use();
        }

        bool Button(Rect r, string text, float s, bool highlighted = false, bool centred = false)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint)
            {
                // Under the mouse the box lightens a touch and a red bar shows; the text itself never changes.
                var bg = highlighted ? new Color(0.75f, 0.2f, 0.18f, 0.9f) : hover ? new Color(0.25f, 0.24f, 0.24f, 0.92f) : new Color(0.15f, 0.15f, 0.16f, 0.82f);
                GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, bg, 0f, 6 * s);
                if (hover && !highlighted)
                    GUI.DrawTexture(new Rect(r.x, r.y + 6 * s, 4 * s, r.height - 12 * s), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.78f, 0.2f, 0.17f, 1f), 0f, 0f);
                buttonStyle.fontSize = Mathf.RoundToInt((centred ? 17 : 22) * s);
                buttonStyle.alignment = centred ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
                GameSettings.Paint(buttonStyle, new Color(0.92f, 0.9f, 0.84f));
                GUI.Label(centred ? r : new Rect(r.x + 18 * s, r.y, r.width - 18 * s, r.height), text, buttonStyle);
            }
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        static void Shadowed(Rect r, string text, GUIStyle st, Color c)
        {
            GameSettings.Paint(st, new Color(0f, 0f, 0f, 0.6f));
            GUI.Label(new Rect(r.x + 3, r.y + 3, r.width, r.height), text, st);
            GameSettings.Paint(st, c);
            GUI.Label(r, text, st);
        }
    }
}
