using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Makes a toilet usable: look at the bowl and press E to lift the seat (E again drops it back down with a
    /// clack); look at the cistern and press E to flush. Added automatically when the game starts to every toilet
    /// model that has a separate lid part called "cover" (the Furniture Kit toilets), so nothing needs setting up.
    /// The flush and the clack are made in code, so no sound files are needed.
    /// </summary>
    public class Toilet : MonoBehaviour
    {
        public KeyCode key = KeyCode.E;
        public float reach = 2.2f;
        [Tooltip("How far the seat swings up (degrees).")]
        public float liftAngle = 97f;

        Transform model, hinge, water;
        Quaternion hingeClosed;
        Vector3 waterPos, waterScale;
        float hingeY, tankZ, topY;      // in the model's own space: seat line, front of the cistern, top of the toilet

        bool seatUp;
        float seatAnim = 1f;            // 0..1 through the current swing
        float flushTime = -1f;          // seconds since the flush started (-1 = not flushing)
        AudioSource source;

        enum Action { None, Seat, Flush }
        Action looking;
        float promptPop;
        Camera cam;
        GUIStyle labelStyle;
        static Texture2D keyIcon;
        static AudioClip flushClip, clackClip;

        const float FlushLength = 3.6f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoAdd()
        {
            foreach (var mf in FindObjectsOfType<MeshFilter>(true))
            {
                if (mf.name != "cover") continue;
                var modelT = mf.transform.parent;
                var holder = modelT != null ? modelT.parent : null;
                if (holder == null || !holder.name.ToLowerInvariant().StartsWith("toilet")) continue;
                if (holder.GetComponentInParent<LevelLoopCopy>() != null) continue;   // the loop copy is only looked at
                if (holder.GetComponent<Toilet>() == null) holder.gameObject.AddComponent<Toilet>();
            }
        }

        void Awake()
        {
            MeshFilter cover = null;
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
                if (mf.name == "cover") { cover = mf; break; }
            if (cover == null || cover.sharedMesh == null || cover.transform.parent == null) { enabled = false; return; }
            model = cover.transform.parent;

            // The lid hinges along its back edge (the side nearest the cistern, which is +Z in the model).
            Bounds lid = cover.sharedMesh.bounds;
            var hingeLocal = model.InverseTransformPoint(cover.transform.TransformPoint(new Vector3(lid.center.x, lid.max.y, lid.max.z)));
            hinge = new GameObject("Seat hinge").transform;
            hinge.SetParent(model, false);
            hinge.localPosition = hingeLocal;
            hinge.localRotation = cover.transform.localRotation;
            hingeClosed = hinge.localRotation;
            cover.transform.SetParent(hinge, true);
            hingeY = hingeLocal.y;
            tankZ = hingeLocal.z;

            // Top of the toilet, in model space.
            topY = hingeY;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    topY = Mathf.Max(topY, model.InverseTransformPoint(mf.transform.TransformPoint(c)).y);
                }
            }

            // Make sure there's something to aim at.
            if (GetComponentInChildren<Collider>() == null)
            {
                var all = new Bounds(transform.position, Vector3.zero);
                bool any = false;
                foreach (var r in GetComponentsInChildren<Renderer>())
                {
                    if (!any) { all = r.bounds; any = true; } else all.Encapsulate(r.bounds);
                }
                var bc = gameObject.AddComponent<BoxCollider>();
                bc.center = transform.InverseTransformPoint(all.center);
                bc.size = all.size;
            }

            BuildWater(cover.transform, lid);

            source = gameObject.AddComponent<AudioSource>();
            GameAudio.Route(source, GameAudio.Channel.SFX);
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = 1.2f;
            source.maxDistance = 18f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.dopplerLevel = 0f;
        }

        // A little pool of water down in the bowl (hidden under the lid until you lift it).
        void BuildWater(Transform cover, Bounds lid)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Bowl water";
            Destroy(go.GetComponent<Collider>());
            water = go.transform;
            water.SetParent(model, false);
            var c = model.InverseTransformPoint(cover.TransformPoint(lid.center));
            waterPos = new Vector3(c.x, lid.min.y - lid.size.z * 0.2f, c.z - lid.size.z * 0.04f);
            waterScale = new Vector3(lid.size.x * 0.4f, 0.0008f, lid.size.z * 0.58f);
            water.localPosition = waterPos;
            water.localScale = waterScale;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var mat = new Material(shader) { name = "Toilet water" };
            var tint = new Color(0.62f, 0.78f, 0.82f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.95f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.95f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Start()
        {
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");
        }

        void Update()
        {
            if (cam == null) cam = Camera.main;

            looking = LookedAt();
            if (looking != Action.None && Input.GetKeyDown(key) && !Dialogue.IsOpen)
            {
                if (looking == Action.Seat)
                {
                    if (seatAnim < 1f) return;      // let it finish swinging first
                    seatUp = !seatUp;
                    seatAnim = 0f;
                }
                else if (flushTime < 0f)
                {
                    flushTime = 0f;
                    if (flushClip == null) flushClip = MakeFlushClip();
                    source.pitch = Random.Range(0.96f, 1.04f);
                    source.PlayOneShot(flushClip, 0.35f);   // (was 0.9: too loud)
                }
                else Dialogue.Say("It's still filling back up.");
            }
            promptPop = Mathf.MoveTowards(promptPop, looking != Action.None ? 1f : 0f, Time.deltaTime * 8f);

            AnimateSeat();
            AnimateWater();
        }

        void AnimateSeat()
        {
            if (seatAnim >= 1f) return;
            float before = seatAnim;
            float speed = seatUp ? 1f / 0.42f : 1f / 0.3f;
            seatAnim = Mathf.Min(1f, seatAnim + Time.deltaTime * speed);
            float open;
            if (seatUp)
            {
                // Lifted by hand: eases out, with a small settle against the cistern.
                float t = seatAnim, s = 1.4f;
                open = 1f + (s + 1f) * Mathf.Pow(t - 1f, 3f) + s * Mathf.Pow(t - 1f, 2f);
            }
            else
            {
                // Let go: falls under its own weight, faster and faster, then a tiny bounce.
                float t = seatAnim;
                open = t < 0.85f ? 1f - Mathf.Pow(t / 0.85f, 2f) : Mathf.Sin((t - 0.85f) / 0.15f * Mathf.PI) * 0.035f;
            }
            hinge.localRotation = SeatRotation(open);

            if (seatUp)
            {
                if (seatAnim >= 1f) Clack(0.3f, 1.15f);                          // knocks softly against the cistern
            }
            else
            {
                if (before < 0.85f && seatAnim >= 0.85f) Clack(0.85f, 1f);       // slams onto the bowl
                if (seatAnim >= 1f) Clack(0.18f, 1.1f);                         // and the little bounce
            }
        }

        Quaternion SeatRotation(float open) => hingeClosed * Quaternion.Euler(liftAngle * open, 0f, 0f);

        void AnimateWater()
        {
            if (water == null) return;
            if (flushTime < 0f) return;
            flushTime += Time.deltaTime;
            float t = flushTime;
            // Swirls and drains for ~1.6 s, then slowly fills back up.
            float drain = t < 1.6f ? Mathf.SmoothStep(0f, 1f, t / 1.6f) : 1f - Mathf.SmoothStep(0f, 1f, (t - 1.6f) / (FlushLength - 1.6f));
            float wobble = t < 1.8f ? 1f + Mathf.Sin(t * 22f) * 0.06f * (1f - t / 1.8f) : 1f;
            water.localPosition = waterPos + Vector3.down * (waterScale.z * 0.2f * drain);
            water.localScale = new Vector3(waterScale.x * (1f - 0.45f * drain) * wobble, waterScale.y, waterScale.z * (1f - 0.45f * drain) / wobble);
            if (t >= FlushLength)
            {
                flushTime = -1f;
                water.localPosition = waterPos;
                water.localScale = waterScale;
            }
        }

        void Clack(float volume, float pitch)
        {
            if (clackClip == null) clackClip = MakeClackClip();
            source.pitch = pitch * Random.Range(0.95f, 1.05f);
            source.PlayOneShot(clackClip, volume);
        }

        Action LookedAt()
        {
            if (cam == null) return Action.None;
            var hits = Physics.RaycastAll(new Ray(cam.transform.position, cam.transform.forward), reach, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            var fpc = cam.GetComponentInParent<FirstPersonController>();
            var player = fpc != null ? fpc.transform : cam.transform;
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(player)) continue;
                if (!h.collider.transform.IsChildOf(transform)) return Action.None;   // something else in the way
                // Which part? The cistern is behind the seat's hinge line and above the seat.
                var p = model.InverseTransformPoint(h.point);
                float eps = (topY - hingeY) * 0.03f;
                bool onTop = p.y >= topY - eps;
                bool flush = onTop ? p.z > tankZ - eps : (p.z > tankZ - eps || p.y > (hingeY + topY) * 0.5f);
                return flush ? Action.Flush : Action.Seat;
            }
            return Action.None;
        }

        void OnGUI()
        {
            if (promptPop <= 0f || keyIcon == null || Event.current.type != EventType.Repaint) return;
            if (labelStyle == null)
                labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow };
            float u = Screen.height;
            var prev = GUI.color;
            float s = u * 0.06f * (0.8f + 0.2f * promptPop);
            var r = new Rect(Screen.width * 0.5f - s * 0.5f, Screen.height * 0.5f + u * 0.035f, s, s);
            GUI.color = new Color(1f, 1f, 1f, promptPop);
            GUI.DrawTexture(r, keyIcon, ScaleMode.ScaleToFit, true);
            string text = looking == Action.Flush ? "Flush" : looking == Action.Seat ? (seatUp ? "Put the seat down" : "Lift the seat") : null;
            if (text != null)
            {
                labelStyle.fontSize = Mathf.RoundToInt(u * 0.022f);
                var lr = new Rect(0f, r.yMax + u * 0.005f, Screen.width, u * 0.04f);
                GUI.color = new Color(0f, 0f, 0f, promptPop * 0.6f);
                GUI.Label(new Rect(lr.x + 1.5f, lr.y + 1.5f, lr.width, lr.height), text, labelStyle);
                GUI.color = new Color(1f, 1f, 1f, promptPop * 0.9f);
                GUI.Label(lr, text, labelStyle);
            }
            GUI.color = prev;
        }

        // ------------------------------------------------------------------ sounds, made in code

        const int Rate = 44100;

        static AudioClip MakeFlushClip()
        {
            int n = Mathf.RoundToInt(Rate * FlushLength);
            var d = new float[n];
            var rng = new System.Random(7);
            float Noise() => (float)(rng.NextDouble() * 2.0 - 1.0);
            float A(float hz) => 1f - Mathf.Exp(-2f * Mathf.PI * hz / Rate);

            float lpRush = 0f, lpRush2 = 0f, lpGurgle = 0f, hpPrev = 0f, hpOut = 0f, lpHiss = 0f;
            float glugEnv = 0f, glugFreq = 150f, glugPhase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float x = Noise();

                // Handle: a short plastic click and the clunk of the valve.
                float handle = 0f;
                if (t < 0.12f)
                {
                    handle = (Noise() * 0.6f + Mathf.Sin(2f * Mathf.PI * 1100f * t) * 0.5f) * Mathf.Exp(-t * 90f);
                    handle += Mathf.Sin(2f * Mathf.PI * 180f * t) * Mathf.Exp(-t * 35f) * 0.5f;
                }

                // Rush of water: low-passed noise, swirling (5 Hz slowing to 3 Hz) as it drains.
                float cutoff = Mathf.Lerp(1600f, 500f, Mathf.Clamp01(t / 2f));
                lpRush += A(cutoff) * (x - lpRush);
                lpRush2 += A(cutoff * 1.4f) * (lpRush - lpRush2);
                float rushEnv = Mathf.Clamp01((t - 0.08f) / 0.18f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 1.1f) / 1.1f));
                float swirl = 1f + 0.35f * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(5f, 3f, t / 2f) * t);
                float rush = lpRush2 * 3.2f * rushEnv * swirl;

                // Gurgles as the bowl empties: little low "glugs" at random moments.
                lpGurgle += A(320f) * (x - lpGurgle);
                if (t > 1.0f && t < 2.4f && rng.NextDouble() < 9.0 / Rate)
                {
                    glugEnv = 1f;
                    glugFreq = 110f + (float)rng.NextDouble() * 110f;
                }
                glugEnv *= Mathf.Exp(-1f / (Rate * 0.06f));
                glugFreq *= 1f + 1.2f / Rate;   // each glug rises a little
                glugPhase += 2f * Mathf.PI * glugFreq / Rate;
                float gurgle = (Mathf.Sin(glugPhase) * 0.5f + lpGurgle * 2f) * glugEnv * 0.55f;

                // Cistern refilling: a quiet high hiss that fades away.
                hpOut = 0.97f * (hpOut + x - hpPrev);
                hpPrev = x;
                lpHiss += A(5000f) * (hpOut - lpHiss);
                float hissEnv = Mathf.Clamp01((t - 1.6f) / 0.5f) * (1f - Mathf.Clamp01((t - 2.6f) / (FlushLength - 2.6f)));
                float hiss = lpHiss * 0.16f * hissEnv * (1f + 0.15f * Mathf.Sin(2f * Mathf.PI * 0.9f * t));

                d[i] = handle + rush + gurgle + hiss;
            }
            Normalize(d, 0.85f);
            FadeEdges(d);
            var clip = AudioClip.Create("Toilet flush", n, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }

        static AudioClip MakeClackClip()
        {
            int n = Mathf.RoundToInt(Rate * 0.16f);
            var d = new float[n];
            var rng = new System.Random(3);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float x = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.35f * (x - lp);
                float body = Mathf.Sin(2f * Mathf.PI * 620f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * 1430f * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 2710f * t) * 0.15f;
                d[i] = lp * Mathf.Exp(-t * 160f) * 1.2f + body * Mathf.Exp(-t * 55f);
            }
            Normalize(d, 0.8f);
            FadeEdges(d);
            var clip = AudioClip.Create("Toilet seat clack", n, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }

        static void Normalize(float[] d, float peak)
        {
            float max = 0.0001f;
            foreach (var v in d) max = Mathf.Max(max, Mathf.Abs(v));
            float k = peak / max;
            for (int i = 0; i < d.Length; i++) d[i] *= k;
        }

        static void FadeEdges(float[] d)
        {
            int f = Mathf.Min(d.Length / 4, Rate / 200);
            for (int i = 0; i < f; i++) d[d.Length - 1 - i] *= (float)i / f;
        }
    }
}
