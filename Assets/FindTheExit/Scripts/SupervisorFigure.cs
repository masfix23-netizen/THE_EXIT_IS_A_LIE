using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace FindTheExit
{
    /// <summary>
    /// The Supervisor himself, in the flesh (well, smoke): the rigged model in Resources/Supervisor/SupervisorRigged,
    /// with its four animations: "Sit" (in his chair, waiting), "Idle" (standing still), "WalkReach" (a slow walk
    /// with his arm out) and "Reach" (leaning over you). His head turns to follow whatever lookAt is, and his
    /// eyes glow red so you can make him out in the dark.
    ///
    ///   var s = SupervisorFigure.Spawn(feet, facing);  s.Play("Sit");  s.lookAt = camera;
    /// </summary>
    public class SupervisorFigure : MonoBehaviour
    {
        public const string ModelPath = "Supervisor/SupervisorRigged";

        [Tooltip("What his head turns to look at (usually your camera).")]
        public Transform lookAt;
        [Range(0f, 1f)] public float lookWeight = 1f;
        [Tooltip("How far he can turn his head from where his body faces (degrees).")]
        public float maxHeadTurn = 70f;
        [Tooltip("How high his hips sit above the chair's seat (metres).")]
        public float sitHeight = 0.17f;

        Transform model, head, hips;
        Animator animator;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly Dictionary<string, int> slots = new Dictionary<string, int>();
        readonly List<AnimationClipPlayable> clips = new List<AnimationClipPlayable>();
        int current = -1;
        float[] weights;
        float fadeSpeed = 4f;
        Vector3 headFwdLocal = Vector3.forward;
        Vector3 smoothLook;
        float smoothWeight;

        /// <summary>The middle of his head (where his eyes are, near enough).</summary>
        public Vector3 HeadPosition => head != null ? head.position + Vector3.up * 0.15f : transform.position + Vector3.up * 1.7f;

        // ------------------------------------------------------------------ making him

        /// <summary>Puts him in the world, standing with his feet at feet, facing facing. Null if the model is missing.</summary>
        public static SupervisorFigure Spawn(Vector3 feet, Vector3 facing)
        {
            var prefab = Resources.Load<GameObject>(ModelPath);
            if (prefab == null)
            {
                Debug.LogWarning("[Find The Exit] Couldn't find the Supervisor's model at Resources/" + ModelPath + ".");
                return null;
            }
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.0001f) facing = Vector3.forward;
            var go = new GameObject("The Supervisor");
            go.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(facing));
            var fig = go.AddComponent<SupervisorFigure>();
            fig.Build(prefab);
            return fig;
        }

        void Build(GameObject prefab)
        {
            model = Instantiate(prefab, transform).transform;
            model.name = "Model";
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.identity;

            // Turn the model so that the way he faces (the "Front" marker) is this object's forward.
            var front = Find(model, "Front");
            if (front != null)
            {
                Vector3 f = transform.InverseTransformPoint(front.position);
                f.y = 0f;
                if (f.sqrMagnitude > 0.0001f) model.localRotation = Quaternion.FromToRotation(f.normalized, Vector3.forward) * model.localRotation;
            }

            head = Find(model, "head");
            hips = Find(model, "hips");

            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;   // he bends far out of his rest pose
                var mats = r.materials;
                foreach (var m in mats)
                {
                    if (m == null || !(m.name.Contains("SM_Eye") || m.name.Contains("SM_Ember"))) continue;
                    // His eyes glow: you can always see them, even when you can't quite see him.
                    var red = m.name.Contains("SM_Eye") ? new Color(1f, 0.12f, 0.05f) : new Color(1f, 0.3f, 0.08f);
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", red * 3f);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", red);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", red);
                }
                r.materials = mats;
            }
            if (head != null)
            {
                var glow = new GameObject("Eye glow").AddComponent<Light>();
                glow.transform.SetParent(head, false);
                glow.transform.position = transform.position + transform.up * 1.68f + transform.forward * 0.18f;
                glow.type = LightType.Point;
                glow.color = new Color(1f, 0.15f, 0.08f);
                glow.intensity = 0.6f;
                glow.range = 1.3f;
                glow.shadows = LightShadows.None;
            }

            // So you can't walk through him.
            var body = gameObject.AddComponent<CapsuleCollider>();
            body.radius = 0.3f;
            body.height = 1.9f;
            body.center = new Vector3(0f, 0.95f, 0f);

            SetUpAnimation();
        }

        void SetUpAnimation()
        {
            animator = model.GetComponentInChildren<Animator>();
            if (animator == null) animator = model.gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.runtimeAnimatorController = null;

            var all = Resources.LoadAll<AnimationClip>(ModelPath);
            graph = PlayableGraph.Create("The Supervisor");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
            var list = new List<AnimationClip>();
            foreach (var c in all) if (c != null && !c.name.StartsWith("__preview__")) list.Add(c);
            mixer = AnimationMixerPlayable.Create(graph, list.Count);
            output.SetSourcePlayable(mixer);
            weights = new float[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                var p = AnimationClipPlayable.Create(graph, list[i]);
                p.SetApplyFootIK(false);
                graph.Connect(p, 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
                clips.Add(p);
                string n = list[i].name;
                int bar = n.LastIndexOf('|');
                slots[bar >= 0 ? n.Substring(bar + 1) : n] = i;
            }
            graph.Play();
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        // ------------------------------------------------------------------ animation

        /// <summary>Plays one of his animations ("Sit", "Idle", "WalkReach", "Reach"), blending over fade seconds. They all loop.</summary>
        public void Play(string clip, float fade = 0.3f)
        {
            if (!slots.TryGetValue(clip, out int i))
            {
                Debug.LogWarning("[Find The Exit] The Supervisor has no \"" + clip + "\" animation.");
                return;
            }
            if (i == current) return;
            bool first = current < 0;
            current = i;
            clips[i].SetTime(0);
            fadeSpeed = fade <= 0.001f ? 1000f : 1f / fade;
            if (first || fade <= 0.001f)
            {
                for (int k = 0; k < weights.Length; k++) weights[k] = k == i ? 1f : 0f;
                ApplyWeights();
            }
            if (first)
            {
                graph.Evaluate(0f);
                // Which way his face points in his own animation: the head turning works from there.
                if (head != null) headFwdLocal = head.InverseTransformDirection(transform.forward);
                smoothLook = transform.forward;
            }
        }

        /// <summary>Makes his feet stand at feet, facing dir (on the floor, upright).</summary>
        public void Place(Vector3 feet, Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
            transform.SetPositionAndRotation(feet, Quaternion.LookRotation(dir));
        }

        /// <summary>
        /// Sits him down in a chair, facing toward: his hips just above the seat. Plays "Sit".
        /// </summary>
        public void SitIn(Transform chair, Vector3 toward)
        {
            var b = Bounds(chair);
            Vector3 dir = toward - b.center;
            dir.y = 0f;
            Place(new Vector3(b.center.x, b.min.y, b.center.z), dir);
            Play("Sit", 0f);

            // The top of the seat: straight down onto the chair from above its middle.
            float seat = -1f;
            var from = new Vector3(b.center.x, b.max.y + 0.5f, b.center.z);
            foreach (var h in Physics.RaycastAll(from, Vector3.down, b.size.y + 1f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.transform.IsChildOf(chair) && h.point.y < b.min.y + 0.8f && h.point.y > b.min.y + 0.25f)
                    seat = Mathf.Max(seat, h.point.y);   // the top of the cushion, not the frame under it
            if (seat < 0f) seat = b.min.y + 0.5f;
            if (hips != null)
            {
                graph.Evaluate(0f);
                Vector3 off = new Vector3(b.center.x, seat + sitHeight, b.center.z) - hips.position;
                off -= transform.forward * 0.04f;   // sat back in the chair, not on its front edge
                transform.position += off;
            }
            // Sitting: a smaller body to bump into.
            var col = GetComponent<CapsuleCollider>();
            if (col != null && hips != null)
            {
                col.center = transform.InverseTransformPoint(hips.position) + Vector3.up * 0.4f;
                col.height = 1.3f;
            }
        }

        static Bounds Bounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.one * 0.5f);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        void ApplyWeights()
        {
            for (int k = 0; k < weights.Length; k++) mixer.SetInputWeight(k, weights[k]);
        }

        void Update()
        {
            if (!graph.IsValid() || current < 0) return;
            for (int k = 0; k < weights.Length; k++)
            {
                weights[k] = Mathf.MoveTowards(weights[k], k == current ? 1f : 0f, fadeSpeed * Time.deltaTime);
                // Everything loops.
                var c = clips[k];
                float len = c.GetAnimationClip().length;
                if (len > 0.01f && c.GetTime() > len) c.SetTime(c.GetTime() % len);
            }
            ApplyWeights();
        }

        // His head follows you (after the animation has posed him).
        void LateUpdate()
        {
            if (head == null) return;
            float want = lookAt != null ? lookWeight : 0f;
            smoothWeight = Mathf.MoveTowards(smoothWeight, want, Time.deltaTime * 1.5f);
            if (smoothWeight <= 0.001f) return;

            Vector3 target = lookAt != null ? lookAt.position - head.position : transform.forward;
            if (target.sqrMagnitude < 0.0001f) return;
            // Not past his shoulder.
            Vector3 flat = Vector3.ProjectOnPlane(target, Vector3.up);
            float yaw = Vector3.SignedAngle(transform.forward, flat, Vector3.up);
            if (Mathf.Abs(yaw) > maxHeadTurn)
                target = Quaternion.AngleAxis(Mathf.Sign(yaw) * maxHeadTurn - yaw, Vector3.up) * target;
            // Slowly. He doesn't need to hurry.
            smoothLook = Vector3.Slerp(smoothLook, target.normalized, Time.deltaTime * 2.5f);

            Vector3 facing = head.TransformDirection(headFwdLocal);
            var turn = Quaternion.FromToRotation(facing, smoothLook);
            head.rotation = Quaternion.Slerp(Quaternion.identity, turn, smoothWeight) * head.rotation;
        }
    }
}
