using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Audio;

namespace FindTheExit
{
    /// <summary>
    /// All of the game's audio in one place (one object in the scene, set up by the Audio builder):
    ///  • routes every sound through the Audio Mixer (Music, Ambience, SFX, Dialogue, UI under Master),
    ///  • music and ambience that follow the area you're in (the same floors the Supervisor's AreaTalk uses),
    ///    crossfading, and never restarting a track that's already playing,
    ///  • the fluorescent light buzz, electrical buzzing, pipe creaks and CCTV static,
    ///  • a small pool of 3D sources for one-off sounds (doors, switches, notifications...).
    /// Other scripts just call the static helpers (GameAudio.Door, GameAudio.PlayAt...); if the manager or a
    /// clip is missing they quietly do nothing.
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        public enum Channel { Music, Ambience, SFX, Dialogue, UI }
        public enum DoorSound { Open, Close, Unlock }
        enum Mood { None, Home, Office, Horror, Industrial, Ending }

        [Header("Mixer (Master > Music, Ambience, SFX, Dialogue, UI)")]
        public AudioMixer mixer;
        public AudioMixerGroup musicGroup, ambienceGroup, sfxGroup, dialogueGroup, uiGroup;

        [Header("Music")]
        public AudioClip officeMusic;
        [Tooltip("The abandoned department, the observation room, the Supervisor's office and the maintenance room.")]
        public AudioClip tensionMusic;
        public AudioClip endingMusic;
        [Tooltip("Plays on the main menu (fades in after a second).")]
        public AudioClip menuMusic;

        [Header("Ambience")]
        public AudioClip ventilation;
        public AudioClip fluorescentBuzz;
        public AudioClip horrorDrone;
        public AudioClip pipeCreak;

        [Header("Player")]
        public AudioClip carpetFootsteps;

        [Header("Doors")]
        public AudioClip doorOpen, doorClose, doorUnlock;

        [Header("Things")]
        public AudioClip phoneRing, printer, computerNotification, electricalSwitch, cctvStatic;
        [Tooltip("Empty: the fluorescent buzz is played lower and rougher instead.")]
        public AudioClip electricalBuzz;

        [Header("The Supervisor")]
        [Tooltip("Empty: a soft two-tone chime made in code is used instead.")]
        public AudioClip supervisorChime;

        [Header("Levels (0-1, on top of the mixer)")]
        [Range(0f, 1f)] public float musicVolume = 0.4f;
        [Range(0f, 1f)] public float ventilationVolume = 0.22f;
        [Range(0f, 1f)] public float droneVolume = 0.35f;
        [Range(0f, 1f)] public float buzzVolume = 0.12f;
        [Tooltip("Music and ambience drop to this while someone is talking.")]
        [Range(0f, 1f)] public float duckWhileTalking = 0.55f;
        public float crossfadeSeconds = 3f;

        static GameAudio instance;
        public static GameAudio I
        {
            get
            {
                if (instance == null) instance = FindObjectOfType<GameAudio>();
                return instance;
            }
        }

        // Music: two sources, so one can fade out while the other fades in.
        AudioSource musicA, musicB;
        AudioSource ventSource, droneSource, creakSource;
        readonly List<AudioSource> pool = new List<AudioSource>();
        AudioClip chimeFallback;

        // Areas.
        readonly List<(string name, Mood mood, List<Bounds> floors)> areas = new List<(string, Mood, List<Bounds>)>();
        Mood mood = Mood.None;
        Transform player;
        float duck = 1f;
        float nextCreak;
        readonly List<Transform> pipes = new List<Transform>();
        Bounds abandonedArea;

        /// <summary>While true the music and ambience fade out (a scene that brings its own sound).</summary>
        public static bool Silenced;
        /// <summary>Story sound: below 1, the music and ambience drop away (e.g. in the dark Supervisor's office).</summary>
        public static float StoryDuck = 1f;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSilenced() => Silenced = false;

        public static bool InCopy(Component c) => c != null && c.GetComponentInParent<LevelLoopCopy>() != null;

        void Awake()
        {
            instance = this;
            musicA = MakeSource("Music A", Channel.Music, true);
            musicB = MakeSource("Music B", Channel.Music, true);
            ventSource = MakeSource("Ventilation", Channel.Ambience, true);
            droneSource = MakeSource("Horror drone", Channel.Ambience, true);
            creakSource = MakeSource("Pipe creak", Channel.Ambience, false);
            creakSource.spatialBlend = 1f;
            creakSource.minDistance = 3f;
            creakSource.maxDistance = 30f;
            for (int i = 0; i < 12; i++) pool.Add(MakeSource("One-shot " + i, Channel.SFX, false));
            LoadVolumes();
        }

        void Start()
        {
            var fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null)
            {
                player = fpc.transform;
                if (fpc.GetComponent<Footsteps>() == null) fpc.gameObject.AddComponent<Footsteps>();
            }
            FindAreas();
            AddLightBuzz();
            AddElectricalHum();
            AddMonitorStatic();
            nextCreak = Time.time + Random.Range(15f, 30f);
            StartCoroutine(Tick());
        }

        AudioSource MakeSource(string name, Channel channel, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.volume = 0f;
            Route(s, channel);
            return s;
        }

        // ------------------------------------------------------------------ the mixer

        /// <summary>Sends a source to its mixer group (Music, Ambience, SFX, Dialogue or UI).</summary>
        public static void Route(AudioSource source, Channel channel)
        {
            var a = I;
            if (source == null || a == null) return;
            switch (channel)
            {
                case Channel.Music: source.outputAudioMixerGroup = a.musicGroup; break;
                case Channel.Ambience: source.outputAudioMixerGroup = a.ambienceGroup; break;
                case Channel.Dialogue: source.outputAudioMixerGroup = a.dialogueGroup; break;
                case Channel.UI: source.outputAudioMixerGroup = a.uiGroup; break;
                default: source.outputAudioMixerGroup = a.sfxGroup; break;
            }
        }

        /// <summary>
        /// Sets a mixer group's volume (0-1) and remembers it: "Master", "Music", "Ambience", "SFX", "Dialogue" or "UI".
        /// For a settings menu. Works on the mixer's exposed parameters ("MasterVolume", "MusicVolume"...).
        /// </summary>
        public static void SetVolume(string group, float volume01)
        {
            volume01 = Mathf.Clamp01(volume01);
            PlayerPrefs.SetFloat("Volume." + group, volume01);
            if (I != null && I.mixer != null) I.mixer.SetFloat(group + "Volume", ToDecibels(volume01));
            // Browsers may not apply mixer volumes: the master volume also goes straight to the listener there.
            if (WebPlatform.Active && group == "Master") AudioListener.volume = volume01;
        }

        public static float GetVolume(string group) => PlayerPrefs.GetFloat("Volume." + group, 1f);

        void LoadVolumes()
        {
            if (WebPlatform.Active) AudioListener.volume = GetVolume("Master");
            if (mixer == null) return;
            foreach (var g in new[] { "Master", "Music", "Ambience", "SFX", "Dialogue", "UI" })
                if (PlayerPrefs.HasKey("Volume." + g)) mixer.SetFloat(g + "Volume", ToDecibels(GetVolume(g)));
        }

        static float ToDecibels(float v) => v <= 0.0001f ? -80f : Mathf.Log10(v) * 20f;

        // ------------------------------------------------------------------ one-off sounds

        /// <summary>A one-off sound at a point in the world (3D). Safe with a missing clip.</summary>
        public static AudioSource PlayAt(AudioClip clip, Vector3 where, float volume = 1f, Channel channel = Channel.SFX,
                                         float minDistance = 1f, float maxDistance = 18f, float pitchJitter = 0.05f)
        {
            var a = I;
            if (a == null || clip == null) return null;
            var s = a.FreeSource();
            s.transform.position = where;
            s.clip = clip;
            s.volume = volume;
            s.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            s.spatialBlend = 1f;
            s.minDistance = minDistance;
            s.maxDistance = maxDistance;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.loop = false;
            s.time = 0f;
            Route(s, channel);
            s.Play();
            return s;
        }

        /// <summary>A one-off sound with no position (UI, the Supervisor's chime...).</summary>
        public static AudioSource Play2D(AudioClip clip, float volume = 1f, Channel channel = Channel.UI)
        {
            var s = PlayAt(clip, Vector3.zero, volume, channel, 1f, 18f, 0f);
            if (s != null) s.spatialBlend = 0f;
            return s;
        }

        AudioSource FreeSource()
        {
            foreach (var s in pool) if (!s.isPlaying) return s;
            // All busy: reuse the one closest to finishing.
            return pool.OrderByDescending(s => s.clip != null ? s.time / Mathf.Max(0.01f, s.clip.length) : 1f).First();
        }

        /// <summary>A looping 3D source on an object (a light, a fuse box...). Returns null if there's no clip.</summary>
        public static AudioSource Loop3D(Transform on, AudioClip clip, float volume, float maxDistance, Channel channel = Channel.SFX)
        {
            if (on == null || clip == null || I == null) return null;
            var s = on.gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.volume = volume;
            s.spatialBlend = 1f;
            s.minDistance = 0.6f;
            s.maxDistance = maxDistance;
            s.rolloffMode = AudioRolloffMode.Linear;   // silent beyond maxDistance, so far-off loops cost nothing
            s.dopplerLevel = 0f;
            s.playOnAwake = false;
            Route(s, channel);
            s.time = Random.Range(0f, clip.length * 0.9f);   // so neighbours aren't in step
            s.Play();
            return s;
        }

        // ------------------------------------------------------------------ helpers for the game's scripts

        public static void Door(Transform door, DoorSound kind)
        {
            var a = I;
            if (a == null || door == null || InCopy(door)) return;
            var clip = kind == DoorSound.Open ? a.doorOpen : kind == DoorSound.Close ? a.doorClose : a.doorUnlock;
            PlayAt(clip, door.position + Vector3.up * 1.1f, kind == DoorSound.Unlock ? 0.9f : 0.75f, Channel.SFX, 1.2f, 20f);
        }

        public static void Switch(Vector3 where) { if (I != null) PlayAt(I.electricalSwitch, where, 0.9f, Channel.SFX, 1f, 14f); }
        public static void Notification(Vector3 where) { if (I != null) PlayAt(I.computerNotification, where, 0.8f, Channel.SFX, 1.5f, 18f, 0f); }

        /// <summary>CCTV static at a point; with loopSeconds > 0 it keeps hissing that long (a distorted feed).</summary>
        public static void Static(Vector3 where, float seconds = 1.2f, float volume = 0.5f)
        {
            var a = I;
            if (a == null || a.cctvStatic == null) return;
            var s = PlayAt(a.cctvStatic, where, volume, Channel.SFX, 1f, 12f, 0.08f);
            if (s == null) return;
            s.loop = seconds > a.cctvStatic.length;
            s.time = Random.Range(0f, Mathf.Max(0f, a.cctvStatic.length - Mathf.Min(seconds, a.cctvStatic.length)));
            a.StartCoroutine(a.FadeOutAfter(s, seconds, 0.25f));
        }

        IEnumerator FadeOutAfter(AudioSource s, float seconds, float fade)
        {
            var clip = s.clip;
            yield return new WaitForSeconds(Mathf.Max(0f, seconds - fade));
            float v = s.volume;
            for (float t = 0f; t < 1f && s.clip == clip; t += Time.deltaTime / fade)
            {
                s.volume = v * (1f - t);
                yield return null;
            }
            if (s.clip == clip) { s.Stop(); s.loop = false; }
        }

        /// <summary>The Supervisor's chime, just before he starts talking. Returns how long to hold his first line.</summary>
        public static float SupervisorChime()
        {
            var a = I;
            if (a == null) return 0f;
            var clip = a.supervisorChime;
            if (clip == null)
            {
                if (a.chimeFallback == null) a.chimeFallback = MakeChime();
                clip = a.chimeFallback;
            }
            Play2D(clip, 0.7f, Channel.Dialogue);
            return Mathf.Min(clip.length, 1.2f) * 0.75f;
        }

        public static void PlayEndingMusic()
        {
            var a = I;
            if (a == null) return;
            a.SetMood(Mood.Ending);
        }

        // ------------------------------------------------------------------ areas

        void FindAreas()
        {
            var loop = FindObjectsOfType<LevelLoop>(true).FirstOrDefault(l => !InCopy(l));
            Transform level = loop != null ? loop.level : null;

            // Most specific first: the first area you're inside wins.
            AddArea(level, "Private Offices", "", Mood.Horror);
            AddArea(level, "Observation Room", "", Mood.Horror);
            AddArea(level, "Supervisor's Office", "", Mood.Horror);
            AddArea(level, "Secret Maintenance Room", "", Mood.Industrial);
            AddArea(level, "Conference Room", "", Mood.Office);
            AddArea(level, "Abandoned Department", "Private Offices", Mood.Horror);
            AddArea(level, "Corridor", "", Mood.Office);
            AddArea(level, "Office", "", Mood.Office);
            var home = GameObject.Find("Apartment (start of the game)");
            if (home != null) areas.Add(("Apartment", Mood.Home, AreaTalk.FloorBounds(home.transform, "")));

            var maintenance = areas.FirstOrDefault(x => x.name == "Secret Maintenance Room");
            if (level != null)
            {
                var room = level.Find("Secret Maintenance Room");
                if (room != null) pipes.AddRange(room.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Pipe") && t.GetComponent<Renderer>() == null));
            }
            var abandoned = areas.FirstOrDefault(x => x.name == "Abandoned Department");
            if (abandoned.floors != null && abandoned.floors.Count > 0)
            {
                abandonedArea = abandoned.floors[0];
                foreach (var b in abandoned.floors) abandonedArea.Encapsulate(b);
            }
        }

        void AddArea(Transform level, string name, string notUnder, Mood m)
        {
            if (level == null) return;
            var root = level.Find(name);
            if (root == null) return;
            var floors = AreaTalk.FloorBounds(root, notUnder);
            if (floors.Count == 0)
            {
                // No floor objects: use the whole area instead.
                var rs = root.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0) return;
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                floors.Add(b);
            }
            areas.Add((name, m, floors));
        }

        Mood MoodAt(Vector3 p)
        {
            foreach (var a in areas)
                foreach (var b in a.floors)
                    if (b.Contains(p)) return a.mood;
            return Mood.None;
        }

        /// <summary>Four times a second: which area are you in, and fading the loops. (No per-frame work.)</summary>
        IEnumerator Tick()
        {
            var wait = new WaitForSeconds(0.25f);
            while (true)
            {
                if (Silenced) SetMood(Mood.None);
                else if (EndingCutscene.Playing) SetMood(Mood.Ending);
                else if (Apartment.Active) SetMood(Mood.Home);
                else if (player != null)
                {
                    var m = MoodAt(player.position);
                    if (m != Mood.None) SetMood(m);   // in between areas (or crossing the loop): keep what's playing
                }
                duck = Mathf.MoveTowards(duck, (Dialogue.IsOpen ? duckWhileTalking : 1f) * StoryDuck, 0.25f * 1.5f);
                Creaks();
                yield return wait;
            }
        }

        void SetMood(Mood m)
        {
            AudioClip track = m == Mood.Office ? officeMusic
                            : m == Mood.Horror || m == Mood.Industrial ? tensionMusic
                            : m == Mood.Ending ? endingMusic : null;
            if (m != mood)
            {
                mood = m;
                CrossfadeTo(track);
            }
            // Ambience follows the mood: the ventilation in the office, the drone in the horror areas.
            Fade(ventSource, ventilation, m == Mood.Office ? ventilationVolume * duck : 0f);
            Fade(droneSource, horrorDrone, m == Mood.Horror || m == Mood.Industrial ? droneVolume * duck : 0f);
            // The music source that's current keeps up with ducking.
            var current = musicA.clip == track && track != null ? musicA : musicB.clip == track && track != null ? musicB : null;
            if (current != null && !fading) current.volume = Mathf.MoveTowards(current.volume, musicVolume * duck * (m == Mood.Ending ? 1.4f : 1f), 0.1f);
        }

        bool fading;

        void CrossfadeTo(AudioClip track)
        {
            // Already playing this track (e.g. walking between two rooms that share it): leave it alone.
            var keep = track != null && musicA.clip == track && musicA.isPlaying ? musicA
                     : track != null && musicB.clip == track && musicB.isPlaying ? musicB : null;
            StopAllCoroutinesFor();
            musicFade = StartCoroutine(Crossfade(keep, track));
        }

        Coroutine musicFade;
        void StopAllCoroutinesFor() { if (musicFade != null) StopCoroutine(musicFade); fading = false; }

        IEnumerator Crossfade(AudioSource keep, AudioClip track)
        {
            fading = true;
            AudioSource incoming = keep;
            if (incoming == null && track != null)
            {
                incoming = musicA.isPlaying && musicA.volume > musicB.volume ? musicB : musicA;
                incoming.clip = track;
                incoming.volume = 0f;
                incoming.Play();
            }
            var outgoing = incoming == musicA ? musicB : musicA;
            float startIn = incoming != null ? incoming.volume : 0f, startOut = outgoing.volume;
            float target = musicVolume * duck * (mood == Mood.Ending ? 1.4f : 1f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / crossfadeSeconds)
            {
                if (incoming != null) incoming.volume = Mathf.Lerp(startIn, target, t);
                outgoing.volume = Mathf.Lerp(startOut, 0f, t);
                yield return null;
            }
            if (incoming != null) incoming.volume = target;
            outgoing.volume = 0f;
            outgoing.Stop();
            if (incoming == null) { musicA.Stop(); musicB.Stop(); }
            fading = false;
        }

        /// <summary>Starts a loop when it should be heard, eases its volume, and stops it once it's silent.</summary>
        static void Fade(AudioSource s, AudioClip clip, float target)
        {
            if (clip == null) return;
            if (s.clip != clip) s.clip = clip;
            if (target > 0f && !s.isPlaying) { s.volume = 0f; s.Play(); }
            s.volume = Mathf.MoveTowards(s.volume, target, 0.06f);   // about 1.5 s for a full fade at 4 ticks a second
            if (target <= 0f && s.volume <= 0f && s.isPlaying) s.Stop();
        }

        // ------------------------------------------------------------------ pipe creaks

        void Creaks()
        {
            if (pipeCreak == null || player == null || creakSource.isPlaying || Time.time < nextCreak) return;
            nextCreak = Time.time + Random.Range(18f, 55f);   // now and then, never on a beat
            if (mood != Mood.Industrial && !(mood == Mood.Horror && abandonedArea.Contains(player.position))) return;

            Vector3 at;
            if (mood == Mood.Industrial && pipes.Count > 0) at = pipes[Random.Range(0, pipes.Count)].position;
            else
            {
                var dir = Random.insideUnitCircle.normalized * Random.Range(5f, 10f);
                at = player.position + new Vector3(dir.x, 2.4f, dir.y);   // somewhere in the ceiling
            }
            creakSource.transform.position = at;
            creakSource.clip = pipeCreak;
            creakSource.pitch = Random.Range(0.85f, 1.1f);
            creakSource.volume = Random.Range(0.35f, 0.6f);
            // The recording is long: play a few seconds of it from somewhere in the middle, then fade.
            float length = Random.Range(4f, 7f);
            creakSource.time = Random.Range(0f, Mathf.Max(0f, pipeCreak.length - length - 0.5f));
            creakSource.Play();
            StartCoroutine(FadeOutAfter(creakSource, length, 1.2f));
        }

        // ------------------------------------------------------------------ lights, electrics and monitors

        static readonly System.Text.RegularExpressions.Regex Fluorescent =
            new System.Text.RegularExpressions.Regex(@"(?i)lightpanel|ceilinglight|ceiling light|tube|maintenancelight|storagelight");

        /// <summary>A buzz on every fluorescent light in the level (one per cluster), and an electrical one on the flickering ones.</summary>
        void AddLightBuzz()
        {
            if (fluorescentBuzz == null && electricalBuzz == null) return;
            var placed = new List<Vector3>();
            foreach (var l in FindObjectsOfType<Light>(true))
            {
                if (InCopy(l) || l.type == LightType.Directional) continue;
                bool flicker = l.GetComponent<FlickerLight>() != null;
                var t = l.transform;
                bool fluorescent = Fluorescent.IsMatch(t.name) || (t.parent != null && Fluorescent.IsMatch(t.parent.name));
                if (!flicker && !fluorescent) continue;
                if (!flicker && placed.Any(p => (p - t.position).sqrMagnitude < 2.5f * 2.5f)) continue;   // one per cluster
                placed.Add(t.position);
                var buzz = l.gameObject.AddComponent<LightBuzz>();
                buzz.damaged = flicker;
            }
        }

        public AudioClip ElectricalBuzzClip => electricalBuzz != null ? electricalBuzz : fluorescentBuzz;

        /// <summary>Electrical buzzing on the fuse box and the generator in the maintenance room.</summary>
        void AddElectricalHum()
        {
            var clip = ElectricalBuzzClip;
            if (clip == null) return;
            foreach (var t in FindObjectsOfType<Transform>(true))
            {
                if (InCopy(t) || !(t.name == "FuseBox" || t.name.StartsWith("Generator") && !t.name.Contains("Exhaust"))) continue;
                var s = Loop3D(t, clip, 0.25f, 7f);
                if (s != null && electricalBuzz == null) s.pitch = 0.7f;   // the light buzz, deeper
            }
        }

        /// <summary>The observation room's monitors hiss with static when you use them.</summary>
        void AddMonitorStatic()
        {
            var loop = FindObjectsOfType<LevelLoop>(true).FirstOrDefault(l => !InCopy(l));
            var room = loop != null && loop.level != null ? loop.level.Find("Observation Room") : null;
            if (room == null) return;
            foreach (var t in room.GetComponentsInChildren<Transform>(true))
                if ((t.name == "Monitor" || t.name == "old_monitor_2") && t.GetComponentInParent<Interactable>() == null)
                    t.gameObject.AddComponent<CctvMonitor>();
        }

        /// <summary>A soft two-note chime (used if no chime clip has been given).</summary>
        static AudioClip MakeChime()
        {
            const int rate = 44100;
            int n = (int)(rate * 1.1f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float a = t < 0.45f ? Mathf.Exp(-t * 5f) : 0f;
                float b = t >= 0.28f ? Mathf.Exp(-(t - 0.28f) * 3.5f) : 0f;
                data[i] = (Mathf.Sin(2f * Mathf.PI * 659.3f * t) * a + Mathf.Sin(2f * Mathf.PI * 493.9f * t) * b) * 0.25f
                        * Mathf.Clamp01(t * 200f);
            }
            var clip = AudioClip.Create("Supervisor chime", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
