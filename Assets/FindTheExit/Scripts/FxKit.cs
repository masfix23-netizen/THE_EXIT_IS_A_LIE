using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FindTheExit
{
    /// <summary>
    /// Small shared helpers for the late-game scenes (the Master Key, the distortion, the final room and the
    /// False Exit): runtime URP materials, borrowing the level's own materials by name, procedural sounds
    /// (the project has no glass or wind clips) and painted crack textures.
    /// </summary>
    public static class FxKit
    {
        // ------------------------------------------------------------------ materials

        static Shader lit;
        static Shader Lit
        {
            get
            {
                if (lit == null) lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null) lit = Shader.Find("Standard");
                return lit;
            }
        }

        public static Material Mat(Color color, float smoothness = 0.2f, Color? emission = null)
        {
            var m = new Material(Lit);
            m.SetColor("_BaseColor", color);
            m.color = color;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue) Emit(m, emission.Value);
            return m;
        }

        public static void Emit(Material m, Color c)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetColor("_EmissionColor", c);
        }

        static readonly Dictionary<string, Material> found = new Dictionary<string, Material>();

        /// <summary>A material the level already uses, by name (e.g. "Maint_Wall"); null if nothing uses it.</summary>
        public static Material SceneMaterial(string name)
        {
            if (found.TryGetValue(name, out var m) && m != null) return m;
            foreach (var r in Object.FindObjectsOfType<Renderer>(true))
                foreach (var sm in r.sharedMaterials)
                    if (sm != null && sm.name == name) { found[name] = sm; return sm; }
            return null;
        }

        /// <summary>A copy of a level material (or a plain one), tinted and tiled for one surface.</summary>
        public static Material Surface(string sceneMat, Color tint, Vector2 tiling, Color fallback)
        {
            var src = SceneMaterial(sceneMat);
            Material m = src != null ? new Material(src) : Mat(fallback, 0.1f);
            if (src != null)
            {
                Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                m.SetColor("_BaseColor", c * tint);
                if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", tiling);
                m.mainTextureScale = tiling;
            }
            return m;
        }

        public static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, bool collider = true,
                                     Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot ?? Quaternion.identity;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return go;
        }

        /// <summary>Makes sure a camera draws post-processing (for the runtime Volumes).</summary>
        public static void PostFx(Camera cam)
        {
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.renderPostProcessing = true;
        }

        public static Volume MakeVolume(string name, int priority, out VolumeProfile profile)
        {
            var go = new GameObject(name);
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.priority = priority;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            v.sharedProfile = profile;
            return v;
        }

        // ------------------------------------------------------------------ sounds (made, not loaded)

        const int Rate = 44100;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

        static AudioClip Make(string name, float seconds, System.Func<int, float[], float> sample, int seed)
        {
            if (clips.TryGetValue(name, out var c) && c != null) return c;
            var rnd = new System.Random(seed);
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds * Rate));
            var data = new float[n];
            var state = new float[8];
            for (int i = 0; i < n; i++) data[i] = sample(i, state);
            Normalize(data, 0.9f);
            c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(data, 0);
            clips[name] = c;
            return c;
        }

        static void Normalize(float[] d, float peak)
        {
            float m = 0.0001f;
            foreach (var x in d) m = Mathf.Max(m, Mathf.Abs(x));
            float k = peak / m;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }

        /// <summary>Breaking glass: a crash, then shards tinkling down. big = the door, small = a light bulb.</summary>
        public static AudioClip Shatter(bool big)
        {
            string name = big ? "Shatter_Big" : "Shatter_Small";
            if (clips.TryGetValue(name, out var have) && have != null) return have;
            var rnd = new System.Random(big ? 7 : 3);
            float seconds = big ? 2.6f : 1.4f;
            int n = Mathf.RoundToInt(seconds * Rate);
            var d = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rnd.NextDouble() * 2 - 1);
                float hp = noise - lp; lp += (noise - lp) * 0.3f;   // bright noise
                d[i] += hp * Mathf.Exp(-t * (big ? 9f : 16f)) * 1.2f;
                if (big) d[i] += Mathf.Sin(2 * Mathf.PI * (55f - 25f * t) * t) * Mathf.Exp(-t * 3.5f) * 1.4f;   // thump
            }
            // Tinkles: little ringing pieces, thick at first, thinning out.
            int count = big ? 260 : 70;
            for (int k = 0; k < count; k++)
            {
                float start = (float)System.Math.Pow(rnd.NextDouble(), 2.2) * (seconds - 0.25f);
                float f = 1800f + (float)rnd.NextDouble() * 6500f;
                float amp = (0.15f + (float)rnd.NextDouble() * 0.5f) * (1f - start / seconds);
                float decay = 25f + (float)rnd.NextDouble() * 50f;
                int s0 = Mathf.RoundToInt(start * Rate), len = Mathf.RoundToInt(0.2f * Rate);
                for (int j = 0; j < len && s0 + j < n; j++)
                {
                    float t = j / (float)Rate;
                    d[s0 + j] += Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-t * decay) * amp;
                }
            }
            Normalize(d, 0.95f);
            var c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(d, 0);
            clips[name] = c;
            return c;
        }

        /// <summary>A deep hit that rolls away.</summary>
        public static AudioClip Boom() => Make("Boom", 3f, (i, s) =>
        {
            float t = i / (float)Rate;
            float noise = Random01(i * 31 + 5) * 2 - 1;
            s[0] += (noise - s[0]) * 0.02f;   // very low rumble
            return Mathf.Sin(2 * Mathf.PI * (48f - 18f * t) * t) * Mathf.Exp(-t * 1.6f) + s[0] * 6f * Mathf.Exp(-t * 1.1f);
        }, 1);

        /// <summary>A short crackle (the door splitting a little more).</summary>
        public static AudioClip Crack(int variant) => Make("Crack" + variant, 0.35f, (i, s) =>
        {
            float t = i / (float)Rate;
            float noise = Random01(i * 17 + variant * 1013) * 2 - 1;
            float hp = noise - s[0]; s[0] += (noise - s[0]) * 0.15f;
            float clicks = (Random01(i / 90 + variant * 77) > 0.86f ? 1f : 0.15f);
            return hp * clicks * Mathf.Exp(-t * 14f) + Mathf.Sin(2 * Mathf.PI * 120f * t) * Mathf.Exp(-t * 30f) * 0.6f;
        }, variant);

        /// <summary>Something rushing past your head.</summary>
        public static AudioClip Whoosh() => Make("Whoosh", 0.9f, (i, s) =>
        {
            float t = i / 0.9f / Rate;
            float noise = Random01(i * 13 + 3) * 2 - 1;
            float cut = 0.02f + 0.25f * Mathf.Sin(Mathf.PI * t);
            s[0] += (noise - s[0]) * cut;
            return s[0] * Mathf.Sin(Mathf.PI * t) * Mathf.Sin(Mathf.PI * t);
        }, 2);

        /// <summary>A seamless loop: low rumble (shake) or rushing wind (falling).</summary>
        /// <summary>
        /// Falling: a deep, soft rush of air with slow swells, no hiss. Easy on the ears for a long fall.
        /// </summary>
        public static AudioClip FallWind()
        {
            const string name = "FallWind";
            if (clips.TryGetValue(name, out var have) && have != null) return have;
            float seconds = 8f;
            int n = Mathf.RoundToInt(seconds * Rate), fade = Rate;
            var raw = new float[n + fade];
            float a = 0f, b = 0f, c = 0f, peak = 0.0001f;
            var rnd = new System.Random(29);
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rnd.NextDouble() * 2 - 1);
                float swell = 0.6f + 0.4f * Mathf.Sin(t * 0.8f) * Mathf.Sin(t * 0.31f + 0.7f);
                // Three gentle low-pass stages: only the low "whoomph" of air is left.
                a += (noise - a) * (0.02f + 0.02f * swell);
                b += (a - b) * 0.08f;
                c += (b - c) * 0.3f;
                raw[i] = c * swell;
                peak = Mathf.Max(peak, Mathf.Abs(raw[i]));
            }
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = raw[i] / peak * 0.8f;
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                d[i] = d[i] * k + raw[n + i] / peak * 0.8f * (1f - k);
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(d, 0);
            clips[name] = clip;
            return clip;
        }

        public static AudioClip Loop(bool wind)
        {
            string name = wind ? "WindLoop" : "RumbleLoop";
            if (clips.TryGetValue(name, out var have) && have != null) return have;
            float seconds = wind ? 6f : 3f;
            int n = Mathf.RoundToInt(seconds * Rate), fade = Rate / 2;
            var raw = new float[n + fade];
            float a = 0f, b = 0f;
            var rnd = new System.Random(wind ? 11 : 13);
            for (int i = 0; i < raw.Length; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)(rnd.NextDouble() * 2 - 1);
                if (wind)
                {
                    // Gusting: the brightness and loudness drift.
                    float gust = 0.55f + 0.45f * Mathf.Sin(t * 1.7f) * Mathf.Sin(t * 0.63f + 1f);
                    a += (noise - a) * (0.04f + 0.1f * gust);
                    b += (a - b) * 0.5f;
                    raw[i] = (a - b * 0.6f) * (0.6f + 0.4f * gust);
                }
                else
                {
                    a += (noise - a) * 0.012f;
                    raw[i] = a + Mathf.Sin(2 * Mathf.PI * 38f * t) * 0.03f;
                }
            }
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = raw[i];
            for (int i = 0; i < fade; i++)
            {
                float k = i / (float)fade;
                d[i] = raw[n + i] * (1f - k) + raw[i] * k;   // the tail blends into the start: no click
            }
            Normalize(d, 0.85f);
            var c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(d, 0);
            clips[name] = c;
            return c;
        }

        static float Random01(int x)
        {
            unchecked
            {
                uint h = (uint)x * 747796405u + 2891336453u;
                h = ((h >> (int)((h >> 28) + 4u)) ^ h) * 277803737u;
                h = (h >> 22) ^ h;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        /// <summary>A 2D sound source that stays (a loop or a one-off), routed to a mixer channel.</summary>
        public static AudioSource Source(GameObject on, AudioClip clip, float volume, bool loop, GameAudio.Channel channel = GameAudio.Channel.SFX)
        {
            var s = on.AddComponent<AudioSource>();
            s.clip = clip;
            s.volume = volume;
            s.loop = loop;
            s.spatialBlend = 0f;
            s.playOnAwake = false;
            s.dopplerLevel = 0f;
            GameAudio.Route(s, channel);
            if (clip != null) s.Play();
            return s;
        }

        public static void OneShot(AudioClip clip, float volume, float pitch = 1f)
        {
            var s = GameAudio.Play2D(clip, volume, GameAudio.Channel.SFX);
            if (s != null) s.pitch = pitch;
        }

        /// <summary>A soft, steady hum with a slow beat (the Reality Essence). Seamless loop.</summary>
        public static AudioClip Hum() => Make("Hum", 4f, (i, s) =>
        {
            float t = i / (float)Rate;
            float beat = 0.75f + 0.25f * Mathf.Sin(2 * Mathf.PI * 0.5f * t);
            return (Mathf.Sin(2 * Mathf.PI * 110f * t) + 0.6f * Mathf.Sin(2 * Mathf.PI * 165f * t) + 0.3f * Mathf.Sin(2 * Mathf.PI * 220.5f * t)) * beat;
        }, 4);

        /// <summary>A rising shimmer that ends in a soft bloom (taking in the Essence).</summary>
        public static AudioClip Rise() => Make("Rise", 2.4f, (i, s) =>
        {
            float t = i / (float)Rate;
            float f = 220f * Mathf.Pow(4f, Mathf.Clamp01(t / 1.6f));
            s[0] += 2 * Mathf.PI * f / Rate;
            s[1] += 2 * Mathf.PI * f * 1.5f / Rate;
            float env = t < 1.6f ? t / 1.6f : Mathf.Exp(-(t - 1.6f) * 5f);
            return (Mathf.Sin(s[0]) + 0.5f * Mathf.Sin(s[1]) + 0.25f * Mathf.Sin(s[0] * 2.01f)) * env;
        }, 5);

        /// <summary>A bright chord for each use of the Essence (n = 0, 1, 2: higher each time).</summary>
        public static AudioClip Tone(int n) => Make("Tone" + n, 1.6f, (i, s) =>
        {
            float t = i / (float)Rate;
            float root = 330f * Mathf.Pow(1.26f, n);
            float env = Mathf.Min(1f, t * 30f) * Mathf.Exp(-t * 2.2f);
            return (Mathf.Sin(2 * Mathf.PI * root * t) + 0.7f * Mathf.Sin(2 * Mathf.PI * root * 1.5f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * root * 2f * t)
                    + 0.3f * Mathf.Sin(2 * Mathf.PI * root * 0.5f * t)) * env;
        }, 6 + n);

        // ------------------------------------------------------------------ cinematic camera

        /// <summary>
        /// A camera of its own for a cutscene, starting exactly where your eyes are (the game camera is switched
        /// off meanwhile). Move the returned rig; the camera inside it is free for shake.
        /// </summary>
        public static Transform CineRig(out Camera cine)
        {
            var main = Camera.main;
            var rig = new GameObject("Cinematic Rig").transform;
            var go = new GameObject("Cinematic Camera");
            go.transform.SetParent(rig, false);
            cine = go.AddComponent<Camera>();
            if (main != null)
            {
                cine.CopyFrom(main);
                cine.depth = main.depth + 5;
                rig.SetPositionAndRotation(main.transform.position, main.transform.rotation);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                main.enabled = false;
                cine.tag = "Untagged";
            }
            cine.nearClipPlane = 0.03f;
            PostFx(cine);
            return rig;
        }

        /// <summary>Back to the game camera.</summary>
        public static void ReleaseCine(Transform rig, Camera main)
        {
            if (main != null) main.enabled = true;
            if (rig != null) Object.Destroy(rig.gameObject);
        }

        // ------------------------------------------------------------------ cracks        // ------------------------------------------------------------------ cracks

        /// <summary>
        /// Cracks spreading over a door: a base texture (white paint, dark cracks) and an emission mask (bright
        /// light showing through them). Call Grow(0..1) to show more of them.
        /// </summary>
        public class Cracks
        {
            public readonly Texture2D baseTex, glowTex;
            readonly Color32[] basePx, glowPx;
            readonly List<(Vector2 a, Vector2 b, int width)> segments = new List<(Vector2, Vector2, int)>();
            readonly int w, h;
            int drawn;

            public Cracks(int width, int height, Color paint, int seed)
            {
                w = width; h = height;
                baseTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                glowTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                basePx = new Color32[w * h];
                glowPx = new Color32[w * h];
                var rnd = new System.Random(seed);
                for (int i = 0; i < basePx.Length; i++)
                {
                    float grain = 0.97f + (float)rnd.NextDouble() * 0.03f;
                    basePx[i] = paint * grain;
                    basePx[i].a = 255;
                    glowPx[i] = new Color32(0, 0, 0, 255);
                }
                Build(rnd);
                baseTex.SetPixels32(basePx); baseTex.Apply();
                glowTex.SetPixels32(glowPx); glowTex.Apply();
            }

            void Build(System.Random rnd)
            {
                // Starts near the middle and near the handle; branches as they go, in the order they appear.
                var tips = new List<(Vector2 p, float ang, int life, int width)>();
                Vector2[] origins = { new Vector2(w * 0.5f, h * 0.5f), new Vector2(w * 0.8f, h * 0.48f), new Vector2(w * 0.45f, h * 0.7f) };
                foreach (var o in origins)
                    for (int k = 0; k < 5; k++)
                        tips.Add((o, (float)(rnd.NextDouble() * Mathf.PI * 2), 18 + rnd.Next(14), 2));
                int guard = 0;
                while (tips.Count > 0 && guard++ < 4000)
                {
                    var next = new List<(Vector2, float, int, int)>();
                    foreach (var (p, ang, life, width) in tips)
                    {
                        float a2 = ang + (float)(rnd.NextDouble() - 0.5) * 0.9f;
                        float step = 4f + (float)rnd.NextDouble() * 6f;
                        var q = p + new Vector2(Mathf.Cos(a2), Mathf.Sin(a2)) * step;
                        if (q.x < 0 || q.y < 0 || q.x >= w || q.y >= h) continue;
                        segments.Add((p, q, width));
                        if (life > 0) next.Add((q, a2, life - 1, width));
                        if (rnd.NextDouble() < 0.12) next.Add((q, a2 + (rnd.NextDouble() < 0.5 ? 0.8f : -0.8f), life / 2 + 2, 1));
                    }
                    tips = next;
                }
            }

            /// <summary>Shows cracks up to amount (0..1). Returns true if anything new was drawn.</summary>
            public bool Grow(float amount)
            {
                int upTo = Mathf.Clamp(Mathf.RoundToInt(segments.Count * Mathf.Clamp01(amount)), 0, segments.Count);
                if (upTo <= drawn) return false;
                for (int i = drawn; i < upTo; i++) Line(segments[i].a, segments[i].b, segments[i].width);
                drawn = upTo;
                baseTex.SetPixels32(basePx); baseTex.Apply();
                glowTex.SetPixels32(glowPx); glowTex.Apply();
                return true;
            }

            void Line(Vector2 a, Vector2 b, int width)
            {
                int steps = Mathf.CeilToInt(Vector2.Distance(a, b)) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    var p = Vector2.Lerp(a, b, s / (float)steps);
                    for (int dx = -width; dx <= width; dx++)
                        for (int dy = -width; dy <= width; dy++)
                        {
                            int x = Mathf.RoundToInt(p.x) + dx, y = Mathf.RoundToInt(p.y) + dy;
                            if (x < 0 || y < 0 || x >= w || y >= h) continue;
                            int i = y * w + x;
                            bool core = dx * dx + dy * dy <= (width > 1 ? 1 : 0);
                            if (core)
                            {
                                basePx[i] = new Color32(25, 24, 24, 255);
                                glowPx[i] = new Color32(255, 250, 235, 255);
                            }
                            else
                            {
                                var c = basePx[i];
                                basePx[i] = new Color32((byte)(c.r * 0.6f), (byte)(c.g * 0.6f), (byte)(c.b * 0.6f), 255);
                                var g = glowPx[i];
                                glowPx[i] = new Color32((byte)Mathf.Max(g.r, 70), (byte)Mathf.Max(g.g, 66), (byte)Mathf.Max(g.b, 60), 255);
                            }
                        }
                }
            }
        }
    }
}
