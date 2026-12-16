using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FindTheExit
{
    /// <summary>
    /// ENDING 02 — THE FALSE EXIT. You reach the white door in the final room without the Reality Essence.
    /// The Supervisor congratulates you... the door shakes, cracks with light, and bursts into pieces that fly
    /// past you. A white flash, then darkness, and you're falling through an endless void with the door, the
    /// walls and the office tumbling past, while he tells you what you are. Then: EMPLOYMENT TERMINATED.
    ///
    /// Self-contained: <see cref="FinalRoom"/> starts it with <see cref="Play"/>; it builds everything it needs
    /// (cinematic camera, shards, the void, sounds) and never gives control back.
    /// </summary>
    public class FalseExitEnding : MonoBehaviour
    {
        public static bool Playing { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Playing = false;

        // The Supervisor's lines (with the pause after each, in seconds).
        static readonly (string line, float pause)[] Before =
        {
            ("Ah. There it is. I was wondering when you'd find it.", 0.9f),
            ("Go on. You've earned it.", 0.5f),
        };
        static readonly (string line, float pause)[] Cracking =
        {
            ("...Oh.", 1.1f),
            ("You don't have it, do you?", 0.4f),
        };
        static readonly (string line, float pause)[] Falling =
        {
            ("Did you really think it would be that easy?", 1.6f),
            ("You were never supposed to leave.", 1.8f),
            ("Everything you've seen. Everything you've touched. I made it.", 2.2f),
            ("And you... you were just another employee.", 2.6f),
        };

        public const string EndingTitle = "EMPLOYMENT TERMINATED";
        public const string EndingName = "ENDING 02 — THE FALSE EXIT";

        FinalRoom room;
        Camera cine, mainCam;
        Transform rig;                      // moved by the sequence; the camera inside it only shakes
        float flashWhite, black;            // screen overlays (0..1)
        float endTime = -1f;                // when the ending card started
        float shake;                        // camera shake strength
        GUIStyle titleStyle, nameStyle, buttonStyle;

        public static void Play(FinalRoom room)
        {
            if (Playing || room == null) return;
            Playing = true;
            var go = new GameObject("False Exit Ending");
            var e = go.AddComponent<FalseExitEnding>();
            e.room = room;
        }

        void Start() => StartCoroutine(Run());

        // ------------------------------------------------------------------ the sequence

        IEnumerator Run()
        {
            FirstPersonController.InputBlocked = true;
            Dialogue.NoSkip = true;
            Dialogue.otherDialogueOn = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            // A camera of our own, starting exactly where your eyes are.
            mainCam = Camera.main;
            rig = new GameObject("Cinematic Rig").transform;
            var camGo = new GameObject("Cinematic Camera");
            camGo.transform.SetParent(rig, false);
            cine = camGo.AddComponent<Camera>();
            if (mainCam != null)
            {
                cine.CopyFrom(mainCam);
                cine.depth = mainCam.depth + 5;
                rig.SetPositionAndRotation(mainCam.transform.position, mainCam.transform.rotation);
                camGo.transform.localPosition = Vector3.zero;
                camGo.transform.localRotation = Quaternion.identity;
                mainCam.enabled = false;
            }
            cine.nearClipPlane = 0.03f;
            cine.farClipPlane = 250f;
            cine.clearFlags = CameraClearFlags.SolidColor;
            cine.backgroundColor = RenderSettings.fogColor;
            FxKit.PostFx(cine);

            Transform door = room.Door;
            var doorRenderer = door.GetComponent<MeshRenderer>();
            Vector3 doorCenter = door.position;
            Vector3 toCam = Vector3.back;   // the door faces down the hall, towards -Z
            Vector3 viewPos = doorCenter + toCam * 1.55f + Vector3.up * 0.48f;

            // 1. The camera settles in front of the door.
            yield return Move(viewPos, Quaternion.LookRotation(doorCenter + Vector3.up * 0.1f - viewPos), 2.2f);

            yield return Say(Before);

            // 2. You reach for the handle. It turns... and something's wrong.
            var handle = room.DoorHandle;
            Quaternion handleRest = handle.localRotation;
            StartCoroutine(Push(viewPos, viewPos + (doorCenter - viewPos).normalized * 0.25f, 1.2f, doorCenter));
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f) { handle.localRotation = handleRest * Quaternion.Euler(0f, 0f, -35f * t); yield return null; }
            if (GameAudio.I != null) { var s = GameAudio.Play2D(GameAudio.I.doorUnlock, 0.8f, GameAudio.Channel.SFX); if (s != null) s.pitch = 0.55f; }
            yield return new WaitForSeconds(0.6f);
            handle.localRotation = handleRest;
            viewPos += (doorCenter - viewPos).normalized * 0.25f;

            // 3. The door starts to shake, and cracks open with light behind them.
            var cracks = new FxKit.Cracks(128, 256, new Color(0.93f, 0.93f, 0.91f), Random.Range(0, 9999));
            var doorMat = FxKit.Mat(Color.white, 0.35f);
            doorMat.SetTexture("_BaseMap", cracks.baseTex);
            doorMat.mainTexture = cracks.baseTex;
            doorMat.EnableKeyword("_EMISSION");
            doorMat.SetTexture("_EmissionMap", cracks.glowTex);
            doorMat.SetColor("_EmissionColor", Color.black);
            doorRenderer.sharedMaterial = doorMat;

            var rumble = FxKit.Source(gameObject, FxKit.Loop(false), 0f, true);
            float crack = 0f, glow = 0f, tremble = 0f;
            Vector3 doorRest = door.position;
            bool shaking = true;
            float nextTick = 0f;
            IEnumerator Shaking()
            {
                while (shaking && door != null)
                {
                    door.position = doorRest + new Vector3(Random.Range(-1f, 1f), Random.Range(-0.4f, 0.4f), Random.Range(-1f, 1f)) * tremble;
                    door.localRotation = Quaternion.Euler(Random.Range(-1f, 1f) * tremble * 40f, 0f, Random.Range(-1f, 1f) * tremble * 40f);
                    cracks.Grow(crack);
                    doorMat.SetColor("_EmissionColor", new Color(1f, 0.96f, 0.88f) * glow);
                    rumble.volume = Mathf.Clamp01(tremble * 22f);
                    shake = tremble * 0.8f;
                    if (Time.time >= nextTick && crack > 0.02f)
                    {
                        nextTick = Time.time + Random.Range(0.25f, 0.9f) * (1.2f - crack);
                        FxKit.OneShot(FxKit.Crack(Random.Range(0, 4)), 0.5f + 0.5f * crack, Random.Range(0.8f, 1.2f));
                    }
                    // The lamp over it stutters.
                    if (room.DoorLight != null) room.DoorLight.intensity = 9f * (Random.value < tremble * 6f ? 0.25f : 1f);
                    yield return null;
                }
            }
            StartCoroutine(Shaking());
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.6f) { tremble = 0.004f * t; crack = 0.08f * t; glow = 0.3f * t; yield return null; }

            // "...Oh."
            var ramp = StartCoroutine(Ramp(v => { tremble = Mathf.Lerp(0.004f, 0.012f, v); crack = Mathf.Lerp(0.08f, 0.55f, v); glow = Mathf.Lerp(0.3f, 1.4f, v); }, 5f));
            yield return Say(Cracking);

            // 4. It's going to go.
            StopCoroutine(ramp);
            room.FadeAmbience(1.5f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.5f)
            {
                tremble = Mathf.Lerp(0.012f, 0.035f, t * t);
                crack = Mathf.Lerp(0.55f, 1f, t);
                glow = Mathf.Lerp(1.4f, 4f, t * t);
                yield return null;
            }

            // 5. It shatters.
            shaking = false;
            rumble.Stop();
            door.position = doorRest;
            door.gameObject.SetActive(false);
            var burstLight = new GameObject("Burst").AddComponent<Light>();
            burstLight.type = LightType.Point;
            burstLight.transform.position = doorCenter + Vector3.forward * 0.3f;
            burstLight.range = 30f;
            burstLight.color = new Color(1f, 0.97f, 0.9f);
            burstLight.intensity = 10f;
            FxKit.OneShot(FxKit.Shatter(true), 1f);
            FxKit.OneShot(FxKit.Boom(), 0.9f, 0.85f);
            if (GameAudio.I != null) { var s = GameAudio.Play2D(GameAudio.I.doorClose, 0.9f, GameAudio.Channel.SFX); if (s != null) s.pitch = 0.5f; }
            var shards = Shatter(door, doorRest, cine.transform.position);
            shake = 1f;

            // Slow motion as the pieces come at you and tumble past.
            float slow = 0.12f;
            Vector3 camFrom = rig.position;
            Quaternion lookFrom = rig.rotation;
            for (float t = 0f; t < 1.9f; t += Time.deltaTime)
            {
                float dt = Time.deltaTime * slow;
                slow = Mathf.MoveTowards(slow, 0.65f, Time.deltaTime * 0.3f);
                MoveShards(shards, dt, 4f);
                burstLight.intensity = Mathf.Lerp(10f, 4f, t / 1.9f);
                // Knocked back a step.
                rig.position = Vector3.Lerp(camFrom, camFrom + toCam * 0.5f + Vector3.up * 0.05f, 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 1.2f), 3f));
                cine.fieldOfView = Mathf.Lerp(cine.fieldOfView, 75f, Time.deltaTime * 2f);
                yield return null;
            }

            // 6. The floor gives way, and you fall with the pieces.
            FxKit.OneShot(FxKit.Boom(), 1f, 0.6f);
            FxKit.OneShot(FxKit.Crack(1), 1f, 0.6f);
            FxKit.OneShot(FxKit.Shatter(true), 0.7f, 0.7f);
            shake = 1f;
            shards.AddRange(BreakFloor(rig.position));
            shards.AddRange(ShardsAround(rig.position, 40));
            Vector3 vel = Vector3.zero;
            float fallFrom = rig.position.y;
            Quaternion lookDown = Quaternion.Euler(62f, rig.eulerAngles.y + 20f, 18f);
            lookFrom = rig.rotation;
            for (float t = 0f; t < 2.6f; t += Time.deltaTime)
            {
                float dt = Time.deltaTime;
                MoveShards(shards, dt * Mathf.Lerp(0.6f, 1f, t / 1.2f), 9.8f);
                if (t > 0.35f) vel += Vector3.down * 9.8f * dt * Mathf.Lerp(0.6f, 1f, t / 1.2f);
                rig.position += vel * dt;
                rig.rotation = Quaternion.Slerp(lookFrom, lookDown, Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 1.6f));
                cine.fieldOfView = Mathf.Lerp(cine.fieldOfView, 85f, dt);
                // Plunging into the light below... white.
                flashWhite = Mathf.Clamp01((t - 1.9f) / 0.7f);
                yield return null;
            }
            flashWhite = 1f;
            foreach (var sh in shards) if (sh.t != null) Destroy(sh.t.gameObject);
            Destroy(burstLight.gameObject);
            yield return new WaitForSeconds(0.3f);

            // 6. White... to darkness. And you're falling.
            yield return Fall();

            // 7. The ending screen, the same as the other endings, then the credits.
            FxKit.OneShot(FxKit.Boom(), 0.6f, 0.7f);
            EndingCutscene.PlayCard("ENDING: 2/3", "The False Exit", "Bad Ending", new Color(0.85f, 0.2f, 0.18f), false);
        }

        IEnumerator Say((string line, float pause)[] lines)
        {
            foreach (var (line, pause) in lines)
            {
                Dialogue.TriggerSay(new[] { line }, Dialogue.EntityName, true);
                yield return null;
                while (Dialogue.IsOpen) yield return null;
                yield return new WaitForSeconds(pause);
            }
        }

        IEnumerator Ramp(System.Action<float> set, float seconds)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds) { set(t); yield return null; }
            set(1f);
        }

        IEnumerator Move(Vector3 pos, Quaternion rot, float seconds)
        {
            Vector3 p0 = rig.position;
            Quaternion r0 = rig.rotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                rig.SetPositionAndRotation(Vector3.Lerp(p0, pos, e), Quaternion.Slerp(r0, rot, e));
                yield return null;
            }
            rig.SetPositionAndRotation(pos, rot);
        }

        IEnumerator Push(Vector3 from, Vector3 to, float seconds, Vector3 look)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                var p = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                rig.SetPositionAndRotation(p, Quaternion.LookRotation(look + Vector3.up * 0.1f - p));
                yield return null;
            }
        }

        void LateUpdate()
        {
            // Camera shake, on top of whatever the sequence is doing (not during the fall: that has its own).
            if (cine == null) return;
            if (falling) { cine.transform.localPosition = Vector3.zero; cine.transform.localRotation = Quaternion.identity; return; }
            float n1 = Mathf.PerlinNoise(Time.time * 25f, 0f) - 0.5f, n2 = Mathf.PerlinNoise(0f, Time.time * 25f) - 0.5f;
            cine.transform.localPosition = new Vector3(n1, n2, 0f) * 0.06f * shake;
            cine.transform.localRotation = Quaternion.Euler(n2 * 3f * shake, n1 * 3f * shake, n1 * 4f * shake);
            shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 0.6f);
        }

        // ------------------------------------------------------------------ shards

        struct Shard
        {
            public Transform t;
            public Vector3 v, spin;
            public float delay;   // seconds before it starts to move
        }

        Material whiteShard;
        Material WhiteShard => whiteShard != null ? whiteShard : (whiteShard = FxKit.Mat(new Color(0.94f, 0.94f, 0.92f), 0.45f, new Color(0.22f, 0.22f, 0.21f)));

        /// <summary>The floor in front of the door breaks into slabs that drop away, nearest you first.</summary>
        List<Shard> BreakFloor(Vector3 cam)
        {
            var list = new List<Shard>();
            var floor = room.BreakFloor;
            if (floor == null) return list;
            var mat = floor.GetComponent<MeshRenderer>().sharedMaterial;
            Vector3 c = floor.position, size = floor.localScale;
            floor.gameObject.SetActive(false);
            float cell = 1.3f;
            int nx = Mathf.CeilToInt(size.x / cell), nz = Mathf.CeilToInt(size.z / cell);
            for (int x = 0; x < nx; x++)
                for (int z = 0; z < nz; z++)
                {
                    Vector3 p = c + new Vector3((x + 0.5f) * size.x / nx - size.x * 0.5f, 0f, (z + 0.5f) * size.z / nz - size.z * 0.5f);
                    var go = FxKit.Box("Slab", null, p, new Vector3(size.x / nx * Random.Range(0.85f, 1.02f), size.y, size.z / nz * Random.Range(0.85f, 1.02f)), mat, false,
                                       Quaternion.Euler(Random.Range(-3f, 3f), Random.Range(-8f, 8f), Random.Range(-3f, 3f)));
                    go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                    float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(cam.x, cam.z));
                    list.Add(new Shard { t = go.transform, v = Vector3.down * Random.Range(0f, 1.5f), spin = Random.insideUnitSphere * Random.Range(15f, 90f), delay = d * 0.07f + Random.Range(0f, 0.15f) });
                }
            return list;
        }

        /// <summary>White fragments hanging all around you, falling with you.</summary>
        List<Shard> ShardsAround(Vector3 cam, int count)
        {
            var list = new List<Shard>();
            for (int i = 0; i < count; i++)
            {
                Vector3 p = cam + new Vector3(Random.Range(-3.5f, 3.5f), Random.Range(-2.5f, 1.5f), Random.Range(-3.5f, 3.5f));
                if ((p - cam).magnitude < 0.5f) p += (p - cam).normalized * 0.6f;
                var go = FxKit.Box("Fragment", null, p, new Vector3(Random.Range(0.04f, 0.3f), Random.Range(0.05f, 0.4f), Random.Range(0.015f, 0.04f)), WhiteShard, false, Random.rotation);
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                list.Add(new Shard { t = go.transform, v = Random.insideUnitSphere * 0.8f, spin = Random.insideUnitSphere * Random.Range(60f, 400f), delay = Random.Range(0f, 0.3f) });
            }
            return list;
        }

        /// <summary>The door in pieces: thin slabs of varied size flung at and past the camera. No physics bodies.</summary>
        List<Shard> Shatter(Transform door, Vector3 center, Vector3 cam)
        {
            var list = new List<Shard>();
            var shardMat = WhiteShard;
            var hotMat = FxKit.Mat(new Color(1f, 0.98f, 0.94f), 0.4f, new Color(1f, 0.95f, 0.85f) * 2.5f);
            Vector3 size = door.localScale;
            int cols = 6, rows = 11;
            for (int x = 0; x < cols; x++)
                for (int y = 0; y < rows; y++)
                {
                    if (Random.value < 0.1f) continue;
                    Vector3 p = center + new Vector3((x + 0.5f) / cols - 0.5f, (y + 0.5f) / rows - 0.5f, 0f).Scale2(size)
                                + new Vector3(Random.Range(-0.04f, 0.04f), Random.Range(-0.04f, 0.04f), 0f);
                    float w = size.x / cols * Random.Range(0.5f, 1.4f), h = size.y / rows * Random.Range(0.5f, 1.8f);
                    var go = FxKit.Box("Shard", null, p, new Vector3(w, h, Random.Range(0.02f, 0.05f)), Random.value < 0.15f ? hotMat : shardMat, false,
                                       Quaternion.Euler(0f, 0f, Random.Range(-40f, 40f)));
                    go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                    // Mostly at the camera; some straight past your head, some wide.
                    Vector3 aim = cam + Random.insideUnitSphere * (Random.value < 0.3f ? 0.35f : 1.8f);
                    Vector3 v = (aim - p).normalized * Random.Range(4f, 12f) + Random.insideUnitSphere * 1.5f + Vector3.up * Random.Range(0f, 1.5f);
                    list.Add(new Shard { t = go.transform, v = v, spin = Random.insideUnitSphere * Random.Range(200f, 900f) });
                }
            return list;
        }

        static void MoveShards(List<Shard> shards, float dt, float gravity)
        {
            for (int i = 0; i < shards.Count; i++)
            {
                var s = shards[i];
                if (s.t == null) continue;
                if (s.delay > 0f) { s.delay -= dt; shards[i] = s; continue; }
                s.v += Vector3.down * gravity * dt;
                s.t.position += s.v * dt;
                s.t.Rotate(s.spin * dt, Space.World);
                shards[i] = s;
            }
        }

        // ------------------------------------------------------------------ the void

        bool falling;

        class Debris
        {
            public Transform t;
            public float speed;     // how fast it rises past you (relative to the fall)
            public Vector3 drift, spin;
            public bool streak;
            public bool whooshed;
        }

        static readonly Vector3 VoidCenter = new Vector3(4000f, -4000f, 0f);

        IEnumerator Fall()
        {
            falling = true;
            // The void is far from everything else, black and foggy. Only what's near you is lit.
            var root = new GameObject("The Void").transform;
            root.position = VoidCenter;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.013f;
            RenderSettings.fogColor = Color.black;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.13f, 0.13f, 0.15f);
            cine.backgroundColor = Color.black;
            rig.SetPositionAndRotation(VoidCenter, Quaternion.Euler(80f, 0f, 0f));
            cine.fieldOfView = 70f;

            var near = new GameObject("Near Light").AddComponent<Light>();
            near.type = LightType.Point;
            near.range = 16f;
            near.intensity = 3f;
            near.color = new Color(0.75f, 0.8f, 0.95f);
            near.transform.SetParent(cine.transform, false);
            var below = new GameObject("Below Light").AddComponent<Light>();
            below.type = LightType.Directional;
            below.intensity = 0.45f;
            below.color = new Color(0.8f, 0.25f, 0.15f);
            below.transform.SetParent(root, false);
            below.transform.rotation = Quaternion.LookRotation(Vector3.up);

            // A cold light from above, the way you came: it catches everything that's falling with you.
            var above = new GameObject("Above Light").AddComponent<Light>();
            above.type = LightType.Directional;
            above.intensity = 0.7f;
            above.color = new Color(0.8f, 0.85f, 1f);
            above.transform.SetParent(root, false);
            above.transform.rotation = Quaternion.Euler(75f, 30f, 0f);

            var debris = BuildDebris(root);
            var company = FallingWithYou(root);

            // Sound: wind rising, the drone underneath.
            var wind = FxKit.Source(gameObject, FxKit.FallWind(), 0f, true);
            var drone = FxKit.Source(gameObject, GameAudio.I != null ? GameAudio.I.horrorDrone : null, 0f, true, GameAudio.Channel.Ambience);
            drone.pitch = 0.6f;

            // The fall itself runs alongside his lines; the lines decide how long it lasts.
            bool talking = true;
            float speed = 18f, roll = 0f, tumble = 0f;
            StartCoroutine(SpeakWhileFalling(() => talking = false));
            float t = 0f, endFade = -1f;
            while (true)
            {
                float dt = Time.deltaTime;
                t += dt;
                // White fades to black, then the black lifts on the void.
                if (t < 1.2f) { flashWhite = 1f - t / 1.2f; black = Mathf.Min(1f, t / 0.6f); }
                else { flashWhite = 0f; if (endFade < 0f) black = Mathf.Max(0f, 1f - (t - 1.2f) / 1.8f); }

                speed = Mathf.Min(speed + dt * 2.2f, 48f);
                wind.volume = Mathf.Min(0.28f, t * 0.08f) * (endFade < 0f ? 1f : Mathf.Max(0f, 1f - (Time.time - endFade) / 3f));
                wind.pitch = 0.85f + speed / 400f;
                drone.volume = Mathf.Min(0.4f, t * 0.1f) * (endFade < 0f ? 1f : Mathf.Max(0f, 1f - (Time.time - endFade) / 3f));

                // Looking down into it, rolling slowly, now and then lurching.
                roll += dt * (14f + 10f * Mathf.Sin(t * 0.3f));
                tumble = Mathf.Sin(t * 0.45f) * 18f + Mathf.Sin(t * 1.3f) * 4f;
                float jolt = Mathf.PerlinNoise(t * 3f, 7f) - 0.5f;
                rig.rotation = Quaternion.Euler(72f + tumble, roll * 0.6f, roll) * Quaternion.Euler(jolt * 3f, jolt * 2f, 0f);
                rig.position = VoidCenter + new Vector3(Mathf.PerlinNoise(t * 9f, 0f) - 0.5f, 0f, Mathf.PerlinNoise(0f, t * 9f) - 0.5f) * 0.08f * (speed / 30f);
                cine.fieldOfView = Mathf.Lerp(cine.fieldOfView, 70f + speed * 0.55f, dt * 0.8f);

                UpdateDebris(debris, speed, dt, endFade >= 0f);
                UpdateCompany(company, dt);

                if (!talking && endFade < 0f) endFade = Time.time;
                if (endFade >= 0f)
                {
                    black = Mathf.Clamp01((Time.time - endFade) / 2.5f);
                    if (Time.time - endFade > 3.5f) break;
                }
                yield return null;
            }
            black = 1f;
            wind.Stop();
            drone.Stop();
            Destroy(root.gameObject);
            Destroy(near.gameObject);
            falling = false;
            yield return new WaitForSeconds(1.2f);
        }

        IEnumerator SpeakWhileFalling(System.Action done)
        {
            yield return new WaitForSeconds(2.6f);
            yield return Say(Falling);
            done();
        }

        List<Debris> BuildDebris(Transform root)
        {
            var list = new List<Debris>();
            var white = WhiteShard;
            var wall = FxKit.Surface("Maint_Wall", new Color(0.55f, 0.55f, 0.57f), Vector2.one, new Color(0.4f, 0.4f, 0.42f));
            var office = FxKit.Surface("Office_Wall", Color.white, Vector2.one, new Color(0.6f, 0.58f, 0.5f));
            var carpet = FxKit.Surface("Maint_Floor", new Color(0.6f, 0.6f, 0.6f), Vector2.one, new Color(0.3f, 0.3f, 0.32f));
            var paper = FxKit.Mat(new Color(0.95f, 0.95f, 0.92f), 0.1f);
            var streakMat = FxKit.Mat(Color.black, 0f, new Color(0.5f, 0.52f, 0.6f));

            void Add(GameObject go, float speedK, bool streak = false)
            {
                foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
                foreach (var l in go.GetComponentsInChildren<Light>()) Destroy(l);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                go.transform.SetParent(root, true);
                var d = new Debris
                {
                    t = go.transform, speed = speedK, streak = streak,
                    drift = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)) * (streak ? 0f : 1.2f),
                    spin = streak ? Vector3.zero : Random.insideUnitSphere * Random.Range(20f, 160f)
                };
                Respawn(d, true);
                list.Add(d);
            }

            // Pieces of the door.
            for (int i = 0; i < WebPlatform.Count(26, 12); i++)
                Add(FxKit.Box("Door Piece", null, Vector3.zero, new Vector3(Random.Range(0.08f, 0.45f), Random.Range(0.1f, 0.6f), 0.04f), white, false, Random.rotation), Random.Range(0.85f, 1.25f));
            // Chunks of wall, concrete and office.
            for (int i = 0; i < WebPlatform.Count(20, 10); i++)
            {
                float s = Random.Range(0.3f, 2.2f);
                Add(FxKit.Box("Wall Chunk", null, Vector3.zero, new Vector3(s, s * Random.Range(0.3f, 1f), Random.Range(0.12f, 0.35f)),
                              i % 3 == 0 ? office : i % 3 == 1 ? wall : carpet, false, Random.rotation), Random.Range(0.6f, 1.05f));
            }
            // The office itself: desks, chairs, monitors, lamps, papers.
            foreach (var name in new[] { "Desk", "Chair", "Monitor", "Keyboard", "Lamp", "Cabinet", "Chair", "Monitor", "Desk", "Paper", "Paper" })
            {
                var prefab = Resources.Load<GameObject>("MainMenu/" + name);
                if (prefab == null) continue;
                var go = Instantiate(prefab, Vector3.zero, Random.rotation);
                Add(go, Random.Range(0.7f, 1.15f));
            }
            for (int i = 0; i < WebPlatform.Count(22, 8); i++)
                Add(FxKit.Box("Paper", null, Vector3.zero, new Vector3(0.21f, 0.003f, 0.297f), paper, false, Random.rotation), Random.Range(0.45f, 0.8f));
            // Streaks: thin lines rushing past, for speed.
            for (int i = 0; i < WebPlatform.Count(46, 20); i++)
                Add(FxKit.Box("Streak", null, Vector3.zero, new Vector3(0.012f, Random.Range(2f, 5f), 0.012f), streakMat, false), Random.Range(1.6f, 2.4f), true);
            return list;
        }

        /// <summary>White fragments all around you, falling at nearly your speed: they drift and turn slowly beside you.</summary>
        List<Debris> FallingWithYou(Transform root)
        {
            var list = new List<Debris>();
            for (int i = 0; i < WebPlatform.Count(48, 24); i++)
            {
                var go = FxKit.Box("Fragment", root, Vector3.zero, new Vector3(Random.Range(0.05f, 0.35f), Random.Range(0.06f, 0.5f), Random.Range(0.015f, 0.04f)), WhiteShard, false, Random.rotation);
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                float r = Random.Range(0.7f, 5f), a = Random.value * Mathf.PI * 2f;
                go.transform.position = VoidCenter + new Vector3(Mathf.Cos(a) * r, Random.Range(-12f, 2f), Mathf.Sin(a) * r);
                list.Add(new Debris
                {
                    t = go.transform, speed = Random.Range(0.2f, 1.4f),
                    drift = new Vector3(Random.Range(-0.3f, 0.3f), 0f, Random.Range(-0.3f, 0.3f)),
                    spin = Random.insideUnitSphere * Random.Range(30f, 220f)
                });
            }
            return list;
        }

        void UpdateCompany(List<Debris> list, float dt)
        {
            foreach (var d in list)
            {
                if (d.t == null) continue;
                d.t.position += (Vector3.up * d.speed + d.drift) * dt;
                d.t.Rotate(d.spin * dt, Space.World);
                Vector3 rel = d.t.position - VoidCenter;
                if (rel.y > 3f)   // drifted up out of sight: back in below you
                {
                    float r = Random.Range(0.7f, 5f), a = Random.value * Mathf.PI * 2f;
                    d.t.position = VoidCenter + new Vector3(Mathf.Cos(a) * r, Random.Range(-14f, -10f), Mathf.Sin(a) * r);
                }
                if (new Vector2(rel.x, rel.z).magnitude > 6f) d.drift = -new Vector3(rel.x, 0f, rel.z).normalized * 0.3f;
            }
        }

        /// <summary>Puts a piece far below you, somewhere around your line of fall (some right in your path).</summary>
        void Respawn(Debris d, bool first)
        {
            float r = d.streak ? Random.Range(1.2f, 9f) : (Random.value < 0.25f ? Random.Range(0.6f, 2.2f) : Random.Range(2.5f, 16f));
            float a = Random.value * Mathf.PI * 2f;
            float depth = first ? Random.Range(8f, 120f) : Random.Range(90f, 140f);
            d.t.position = VoidCenter + new Vector3(Mathf.Cos(a) * r, -depth, Mathf.Sin(a) * r);
            d.whooshed = false;
            if (!d.streak) d.t.rotation = Random.rotation;
        }

        void UpdateDebris(List<Debris> list, float speed, float dt, bool ending)
        {
            foreach (var d in list)
            {
                if (d.t == null) continue;
                d.t.position += (Vector3.up * speed * d.speed + d.drift) * dt;
                if (!d.streak) d.t.Rotate(d.spin * dt, Space.World);
                Vector3 rel = d.t.position - VoidCenter;
                // Rushing past your head.
                if (!d.whooshed && !d.streak && rel.y > -1f && new Vector2(rel.x, rel.z).magnitude < 3f)
                {
                    d.whooshed = true;
                    var s = GameAudio.Play2D(FxKit.Whoosh(), 0.16f, GameAudio.Channel.SFX);
                    if (s != null) s.pitch = Random.Range(0.7f, 0.95f);
                }
                if (rel.y > 20f && !ending) Respawn(d, false);
            }
        }

        // ------------------------------------------------------------------ overlays and the ending card

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint && endTime < 0f) return;
            var full = new Rect(0, 0, Screen.width, Screen.height);
            // Under the dialogue box (depth 0), so his words show over the dark.
            GUI.depth = 10;
            if (Event.current.type == EventType.Repaint)
            {
                if (black > 0.001f) GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, black), 0f, 0f);
                if (flashWhite > 0.001f) GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(1f, 1f, 1f, flashWhite), 0f, 0f);
            }
            if (endTime < 0f) return;

            GUI.depth = -2500;
            MakeStyles();
            float s = Screen.height / 720f;
            float t = Time.time - endTime;
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.black, 0f, 0f);
            titleStyle.fontSize = Mathf.RoundToInt(54 * s);
            nameStyle.fontSize = Mathf.RoundToInt(24 * s);
            // The title types out; the ending name fades in under it.
            int letters = Mathf.Clamp(Mathf.FloorToInt(t * 14f), 0, EndingTitle.Length);
            Label(new Rect(0, Screen.height * 0.38f, Screen.width, 80 * s), EndingTitle.Substring(0, letters), titleStyle, new Color(0.92f, 0.9f, 0.88f), 1f);
            Label(new Rect(0, Screen.height * 0.38f + 85 * s, Screen.width, 40 * s), EndingName, nameStyle, new Color(0.78f, 0.2f, 0.17f), Mathf.Clamp01((t - 2.2f) / 1.5f));

            if (t > 4.5f)
            {
                float a = Mathf.Clamp01((t - 4.5f) / 1f);
                float mx = WebPlatform.CanQuit ? Screen.width / 2f - 232 * s : (Screen.width - 220 * s) / 2f;
                if (Button(new Rect(mx, Screen.height * 0.7f, 220 * s, 54 * s), "Main Menu", s, a)) GameReset.ToMainMenu();
                if (WebPlatform.CanQuit && Button(new Rect(Screen.width / 2f + 12 * s, Screen.height * 0.7f, 220 * s, 54 * s), "Quit", s, a)) Quit();
            }
        }

        /// <summary>A plain button: the box lightens a little under the mouse; the text never changes.</summary>
        bool Button(Rect r, string text, float s, float alpha)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                                hover ? new Color(0.22f, 0.22f, 0.23f, 0.95f * alpha) : new Color(0.12f, 0.12f, 0.13f, 0.9f * alpha), 0f, 6 * s);
                if (hover) GUI.DrawTexture(new Rect(r.x, r.y, 4 * s, r.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.78f, 0.2f, 0.17f, alpha), 0f, 0f);
                buttonStyle.fontSize = Mathf.RoundToInt(22 * s);
                Label(r, text, buttonStyle, new Color(0.92f, 0.9f, 0.86f), alpha);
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
            titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false };
            nameStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            buttonStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false };
            if (font != null) { titleStyle.font = font; nameStyle.font = font; buttonStyle.font = font; }
            GameSettings.Steady(titleStyle); GameSettings.Steady(nameStyle); GameSettings.Steady(buttonStyle);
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

    static class VectorExt
    {
        public static Vector3 Scale2(this Vector3 v, Vector3 s) => new Vector3(v.x * s.x, v.y * s.y, v.z * s.z);
    }
}
