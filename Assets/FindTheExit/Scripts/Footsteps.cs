using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Carpet footsteps for the player (added by GameAudio). The first-person controller says when a step lands
    /// (in time with its head bob, so only while you're walking on the ground: never standing still, jumping or
    /// falling). The carpet recording is cut into single steps when the game starts; a random one plays each step.
    /// </summary>
    public class Footsteps : MonoBehaviour
    {
        [Range(0f, 1f)] public float volume = 0.55f;
        [Tooltip("Never two steps closer together than this (seconds).")]
        public float minGap = 0.22f;

        readonly List<AudioClip> steps = new List<AudioClip>();
        AudioSource source;
        AudioClip whole;
        float lastStep = -1f;
        int lastIndex = -1;

        void Start()
        {
            var audio = GameAudio.I;
            whole = audio != null ? audio.carpetFootsteps : null;
            if (whole == null) { enabled = false; return; }
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;   // your own feet
            GameAudio.Route(source, GameAudio.Channel.SFX);
            CutIntoSteps();
            FirstPersonController.Stepped += OnStep;
        }

        void OnDestroy() => FirstPersonController.Stepped -= OnStep;

        void OnStep()
        {
            if (Time.time - lastStep < minGap || source == null) return;
            lastStep = Time.time;
            source.pitch = Random.Range(0.92f, 1.08f);
            if (steps.Count > 0)
            {
                int i = Random.Range(0, steps.Count);
                if (i == lastIndex && steps.Count > 1) i = (i + 1) % steps.Count;   // not the same step twice
                lastIndex = i;
                source.PlayOneShot(steps[i], volume);
            }
            else
            {
                // Couldn't cut the recording: play a short bit of it from a random place.
                source.clip = whole;
                source.volume = volume;
                source.time = Random.Range(0f, Mathf.Max(0f, whole.length - 0.4f));
                source.Play();
                source.SetScheduledEndTime(AudioSettings.dspTime + 0.32);
            }
        }

        /// <summary>Finds each footfall in the recording (a sudden jump in loudness) and makes a short clip of it.</summary>
        void CutIntoSteps()
        {
            if (whole.loadType != AudioClipLoadType.DecompressOnLoad || whole.length > 180f) return;
            if (whole.loadState != AudioDataLoadState.Loaded) whole.LoadAudioData();
            int channels = whole.channels, rate = whole.frequency;
            var data = new float[whole.samples * channels];
            if (!whole.GetData(data, 0)) return;

            // Loudness every 10 ms.
            int hop = rate / 100;
            int frames = whole.samples / hop;
            var env = new float[frames];
            float max = 0f;
            for (int f = 0; f < frames; f++)
            {
                float sum = 0f;
                for (int i = f * hop; i < (f + 1) * hop; i++)
                    for (int c = 0; c < channels; c++) { float v = data[i * channels + c]; sum += v * v; }
                env[f] = Mathf.Sqrt(sum / (hop * channels));
                max = Mathf.Max(max, env[f]);
            }
            if (max <= 0f) return;

            int length = (int)(0.34f * rate);
            int lastOnset = -1000;
            for (int f = 4; f < frames && steps.Count < 24; f++)
            {
                float before = (env[f - 4] + env[f - 3] + env[f - 2]) / 3f;
                if (env[f] < max * 0.22f || env[f] < before * 2.2f || f - lastOnset < 25) continue;   // a jump, 250 ms after the last
                lastOnset = f;
                int start = Mathf.Max(0, f * hop - rate / 100);
                if (start + length >= whole.samples) break;
                var cut = new float[length * channels];
                for (int i = 0; i < length; i++)
                {
                    float fadeOut = i > length * 0.7f ? 1f - (i - length * 0.7f) / (length * 0.3f) : 1f;
                    for (int c = 0; c < channels; c++) cut[i * channels + c] = data[(start + i) * channels + c] * fadeOut;
                }
                var clip = AudioClip.Create("Footstep " + steps.Count, length, channels, rate, false);
                clip.SetData(cut, 0);
                steps.Add(clip);
            }
        }
    }
}
