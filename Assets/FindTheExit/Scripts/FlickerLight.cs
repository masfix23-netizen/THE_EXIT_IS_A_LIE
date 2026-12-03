using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A tired fluorescent tube: mostly steady with a faint hum in brightness, and every so often it
    /// stutters off and on. Optionally dims the glowing tube mesh along with the light.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class FlickerLight : MonoBehaviour
    {
        [Tooltip("Glowing tube mesh to dim along with the light (optional).")]
        public Renderer tube;
        public Color tubeEmission = new Color(0.8f, 0.95f, 1f) * 1.6f;
        [Tooltip("Seconds between stutters (random in this range).")]
        public Vector2 calmTime = new Vector2(2.5f, 7f);
        [Tooltip("How long a stutter lasts (random in this range).")]
        public Vector2 stutterTime = new Vector2(0.15f, 0.7f);
        [Tooltip("Flicker like a fire instead (a constant, smooth, warm wobble with no blackouts).")]
        public bool fire;

        Light lightSource;
        float baseIntensity, nextStutter, stutterEnd, nextToggle, seed;
        bool on = true;
        MaterialPropertyBlock block;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        void Awake()
        {
            lightSource = GetComponent<Light>();
            baseIntensity = lightSource.intensity;
            block = new MaterialPropertyBlock();
            nextStutter = Time.time + Random.Range(calmTime.x, calmTime.y);
            seed = Random.value * 100f;
        }

        void Update()
        {
            float t = Time.time;
            if (fire)
            {
                float n = Mathf.PerlinNoise(t * 4.5f, seed) * 0.7f + Mathf.PerlinNoise(t * 13f, seed + 7f) * 0.3f;
                Apply(0.65f + 0.5f * n);
                return;
            }
            if (t >= nextStutter && stutterEnd <= nextStutter)
                stutterEnd = t + Random.Range(stutterTime.x, stutterTime.y);

            float level;
            if (t < stutterEnd)
            {
                if (t >= nextToggle)
                {
                    on = !on;
                    nextToggle = t + Random.Range(0.02f, 0.09f);
                }
                level = on ? Random.Range(0.6f, 1f) : Random.Range(0.02f, 0.15f);
            }
            else
            {
                if (stutterEnd > 0f && t >= stutterEnd && nextStutter < stutterEnd)
                    nextStutter = t + Random.Range(calmTime.x, calmTime.y);
                on = true;
                level = 0.96f + 0.04f * Mathf.Sin(t * 47f) * Mathf.Sin(t * 3.1f);
            }
            Apply(level);
        }

        void Apply(float level)
        {
            lightSource.intensity = baseIntensity * level;
            if (tube != null)
            {
                tube.GetPropertyBlock(block);
                block.SetColor(EmissionId, tubeEmission * level);
                tube.SetPropertyBlock(block);
            }
        }
    }
}
