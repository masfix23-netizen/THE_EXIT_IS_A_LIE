using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The telephone in Mart's office. When it rings (it shakes, and you can hear it from a long way off),
    /// press E to answer it. The ring is made in code, so no sound file is needed.
    /// </summary>
    public class Telephone : Interactable
    {
        public bool Ringing { get; private set; }

        AudioSource source;
        Quaternion rest;

        protected override bool SupervisorNotices => false;   // he isn't aware of the call

        void Start()
        {
            rest = transform.localRotation;
            source = gameObject.AddComponent<AudioSource>();
            // Your "Telephone ringing" recording (from GameAudio), or an old bell made in code if there isn't one.
            source.clip = GameAudio.I != null && GameAudio.I.phoneRing != null ? GameAudio.I.phoneRing : MakeRing();
            GameAudio.Route(source, GameAudio.Channel.SFX);
            source.loop = true;
            source.spatialBlend = 0.65f;   // mostly where the phone is, but you can still hear it from afar
            source.minDistance = 2f;
            source.maxDistance = 40f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.volume = 0.8f;
        }

        public void StartRinging()
        {
            if (IsCopy) return;
            Ringing = true;
            source.Play();
        }

        public void StopRinging()
        {
            Ringing = false;
            if (source != null) source.Stop();
            transform.localRotation = rest;
        }

        protected override void Update()
        {
            base.Update();
            if (!Ringing || source == null) return;
            bool bell = Mathf.Repeat(Time.time, 2f) < 1.2f;   // it shakes in bursts while it rings
            transform.localRotation = rest * Quaternion.Euler(0f, bell ? Mathf.Sin(Time.time * 70f) * 4f : 0f, 0f);
        }

        protected override void Use()
        {
            var task = PrintAndPhoneTask.Instance;
            if (Ringing && task != null)
            {
                StopRinging();
                task.PhoneAnswered();
            }
            else if (task != null && task.LineCut) Dialogue.Say("Nothing. The line's dead.");
            else Dialogue.Say("An old phone. Nobody's calling.");
        }

        /// <summary>An old phone bell: two short rings, then a pause (3 seconds, looped).</summary>
        static AudioClip MakeRing()
        {
            const int rate = 22050;
            int n = rate * 3;
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                bool on = t < 0.4f || (t > 0.6f && t < 1.0f);
                if (!on) continue;
                float tone = Mathf.Sin(2f * Mathf.PI * 440f * t) + Mathf.Sin(2f * Mathf.PI * 480f * t);
                float clatter = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 22f * t)) * 0.5f + 0.5f;   // the bell hammer
                data[i] = tone * (0.55f + 0.45f * clatter) * 0.22f;
            }
            var clip = AudioClip.Create("Phone ring", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
