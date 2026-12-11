using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The hum of a fluorescent light (added to the level's lights by GameAudio). It only plays while the light is
    /// on, with a slightly different pitch and volume per light. On a damaged, flickering light it's an
    /// electrical buzz that stutters along with the light.
    /// </summary>
    public class LightBuzz : MonoBehaviour
    {
        public bool damaged;

        Light lamp;
        FlickerLight flicker;
        AudioSource source;
        float baseIntensity, volume, nextCheck;

        void Start()
        {
            var audio = GameAudio.I;
            if (audio == null || GameAudio.InCopy(this)) { enabled = false; return; }
            lamp = GetComponent<Light>();
            flicker = GetComponent<FlickerLight>();
            baseIntensity = lamp != null ? Mathf.Max(0.0001f, lamp.intensity) : 1f;
            var clip = damaged ? audio.ElectricalBuzzClip : audio.fluorescentBuzz;
            volume = audio.buzzVolume * (damaged ? 1.8f : Random.Range(0.8f, 1.15f));
            source = GameAudio.Loop3D(transform, clip, volume, damaged ? 7f : 4.5f, GameAudio.Channel.Ambience);
            if (source == null) { enabled = false; return; }
            source.pitch = damaged && audio.electricalBuzz == null ? Random.Range(0.72f, 0.8f) : Random.Range(0.96f, 1.04f);
        }

        void OnEnable() { if (source != null) Check(); }   // the light's object was switched back on

        void Check()
        {
            bool on = lamp == null || (lamp.enabled && lamp.intensity > 0.01f);
            if (on && !source.isPlaying) source.Play();
            else if (!on && source.isPlaying) source.Pause();
        }

        void Update()
        {
            if (lamp == null || source == null) return;
            if (flicker == null)
            {
                // A steady light: just check now and then that it's still on.
                if (Time.time < nextCheck) return;
                nextCheck = Time.time + 0.5f;
                Check();
                return;
            }
            // A flickering light: the buzz follows it.
            float level = lamp.enabled ? Mathf.Clamp01(lamp.intensity / baseIntensity) : 0f;
            source.volume = volume * level;
        }
    }
}
