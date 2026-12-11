using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A drawer (or a whole cabinet) you can open with E: it slides out, and E again slides it back shut.
    /// Anything you can pick up that's inside it comes out with it, so you can see it and grab it.
    /// The slide direction is worked out from the furniture it belongs to; set Open Offset to choose it yourself.
    /// </summary>
    public class Openable : Interactable
    {
        [Tooltip("How far (and which way, in world space) it slides when opened. Zero = work it out automatically.")]
        public Vector3 openOffset;
        [Tooltip("Tick for a cabinet without separate drawers: the whole thing slides, and what's inside pops out in front of it.")]
        public bool wholeObject;
        [Tooltip("Tick for a door (a locker, a cupboard): it swings open on its hinge instead of sliding.")]
        public bool swing;
        public float swingAngle = 100f;
        public float openTime = 0.35f;

        class Item { public Pickup pickup; public Vector3 closed, open; }

        readonly List<Item> contents = new List<Item>();
        static readonly HashSet<Pickup> claimed = new HashSet<Pickup>();

        bool isOpen;
        float amount;          // 0 = shut, 1 = fully open
        Vector3 closedPos;
        Quaternion closedRot;
        Vector3 hinge;          // for doors: a point on the hinge line
        float swingSign = 1f;   // which way round it opens (outwards)
        AudioSource audioSource;
        static AudioClip slideSound;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => claimed.Clear();

        Transform Furniture => wholeObject || transform.parent == null ? transform : transform.parent;

        void Start()
        {
            if (IsCopy) return;
            closedPos = transform.position;
            closedRot = transform.rotation;

            Bounds body = BoundsOf(Furniture);
            Bounds mine = BoundsOf(transform);
            if (swing) WorkOutHinge(mine);
            else
            {
                if (openOffset == Vector3.zero) openOffset = WorkOutOffset(body, mine);
                FindContents(body, mine);
            }

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.spatialBlend = 1f;
            GameAudio.Route(audioSource, GameAudio.Channel.SFX);
            audioSource.volume = 0.5f;
            if (slideSound == null) slideSound = MakeSlideSound();
        }

        protected override void Use()
        {
            isOpen = !isOpen;
            audioSource.pitch = isOpen ? Random.Range(1f, 1.15f) : Random.Range(0.8f, 0.9f);
            audioSource.PlayOneShot(slideSound);
        }

        protected override void Update()
        {
            base.Update();
            if (IsCopy) return;

            float target = isOpen ? 1f : 0f;
            if (amount == target) return;
            amount = Mathf.MoveTowards(amount, target, Time.deltaTime / openTime);
            float e = Mathf.SmoothStep(0f, 1f, amount);

            if (swing)
            {
                transform.SetPositionAndRotation(closedPos, closedRot);
                transform.RotateAround(hinge, Vector3.up, swingAngle * swingSign * e);
                return;
            }
            transform.position = closedPos + openOffset * e;

            // Things inside come along (with a little hop), unless you've already taken them.
            float hop = Mathf.Sin(e * Mathf.PI) * (wholeObject ? 0.15f : 0.03f);
            foreach (var item in contents)
            {
                if (item.pickup == null || !item.pickup.gameObject.activeSelf || item.pickup.dropped) continue;
                item.pickup.transform.position = Vector3.Lerp(item.closed, item.open, e) + Vector3.up * hop;
            }
        }

        // ------------------------------------------------------------------ setup

        /// <summary>Slides toward the side of the furniture where this part sits flush with the outside (its front).</summary>
        Vector3 WorkOutOffset(Bounds body, Bounds mine)
        {
            var f = Furniture;
            var dirs = new List<Vector3>();
            foreach (var axis in new[] { f.forward, f.right, f.up })
            {
                var flat = Vector3.ProjectOnPlane(axis, Vector3.up);
                if (flat.magnitude > 0.7f) { dirs.Add(flat.normalized); dirs.Add(-flat.normalized); }
            }
            if (dirs.Count == 0) dirs.AddRange(new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left });

            Vector3 best = dirs[0];
            float bestScore = float.MaxValue;
            Vector3 front = Vector3.ProjectOnPlane(f.forward, Vector3.up).normalized;
            foreach (var d in dirs)
            {
                float gap = Extreme(body, d) - Extreme(mine, d);
                float score = gap - 0.5f * Vector3.Dot(mine.center - body.center, d);
                if (Vector3.Dot(d, front) > 0.9f) score -= 0.02f;   // these office models face forward
                if (score < bestScore) { bestScore = score; best = d; }
            }

            float depth = 2f * Vector3.Dot(mine.extents, Abs(best));
            float distance = wholeObject ? 0.3f : Mathf.Clamp(depth * 0.65f, 0.2f, 0.45f);
            return best * distance;
        }

        /// <summary>
        /// A door hinges on the edge away from its handle (any object called "...Handle" next to it), at its
        /// outer face, and opens outwards: away from the thing it's the door of.
        /// </summary>
        void WorkOutHinge(Bounds mine)
        {
            bool thinX = mine.size.x < mine.size.z;
            Vector3 outward = thinX ? Vector3.right : Vector3.forward;   // across the door
            Vector3 across = thinX ? Vector3.forward : Vector3.right;    // along its width

            // Out = away from the body ("Locker_1" for "Locker_1_Door"), else away from the parent's middle.
            Vector3 bodyCenter = BoundsOf(Furniture).center;
            if (transform.parent != null)
                foreach (Transform sib in transform.parent)
                    if (sib != transform && sib.name == name.Replace("_Door", "").Replace(" Door", "")) bodyCenter = BoundsOf(sib).center;
            if (Vector3.Dot(mine.center - bodyCenter, outward) < 0f) outward = -outward;

            // Hinge on the side away from the nearest handle.
            float handleSide = -1f, best = 0.6f;
            if (transform.parent != null)
                foreach (var t in transform.parent.GetComponentsInChildren<Transform>())
                {
                    if (!t.name.Contains("Handle")) continue;
                    var hb = BoundsOf(t);
                    float dist = Vector3.Distance(hb.center, mine.ClosestPoint(hb.center));
                    if (dist < best) { best = dist; handleSide = Mathf.Sign(Vector3.Dot(hb.center - mine.center, across)); }
                }
            float hingeSide = handleSide == 0f ? -1f : -handleSide;
            hinge = mine.center + across * (hingeSide * Vector3.Dot(mine.extents, Abs(across)))
                                + outward * Vector3.Dot(mine.extents, Abs(outward));

            // Open whichever way moves the door outwards.
            Vector3 c = mine.center - hinge;
            Vector3 turned = Quaternion.AngleAxis(10f, Vector3.up) * c;
            swingSign = Vector3.Dot(turned - c, outward) > 0f ? 1f : -1f;
        }

        /// <summary>Collects the pickups lying inside this drawer, and where each one should end up when it's open.</summary>
        void FindContents(Bounds body, Bounds mine)
        {
            Vector3 d = openOffset.normalized;
            float distance = openOffset.magnitude;
            Vector3 side = Vector3.Cross(Vector3.up, d);
            float front = Extreme(body, d);
            var inside = body;
            inside.Expand(0.04f);

            foreach (var p in FindObjectsOfType<Pickup>())
            {
                if (p.IsCopy || p.itemId == TrashTask.TrashId || claimed.Contains(p)) continue;
                Bounds b = BoundsOf(p.transform);
                Vector3 c = b.center;
                if (!inside.Contains(c)) continue;
                if (!wholeObject)
                {
                    // Must be at this drawer's height and in line with it.
                    if (c.y < mine.min.y - 0.05f || c.y > mine.max.y + 0.05f) continue;
                    float s = Vector3.Dot(c - mine.center, side);
                    if (Mathf.Abs(s) > Vector3.Dot(mine.extents, Abs(side)) + 0.05f) continue;
                }

                claimed.Add(p);
                if (p.transform.IsChildOf(transform)) p.transform.SetParent(Furniture.parent, true);

                float itemHalf = Vector3.Dot(b.extents, Abs(d));
                float along = Vector3.Dot(c, d);
                Vector3 move;
                if (wholeObject)
                {
                    // Out in front of the cabinet, on the floor.
                    move = d * (front + distance + itemHalf + 0.15f - along);
                    Vector3 spot = c + move + Vector3.up * 0.5f;
                    if (Physics.Raycast(spot, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore))
                        move.y = hit.point.y + 0.005f - b.min.y;
                }
                else
                {
                    // In the part of the open drawer that sticks out, where you can see it.
                    float want = Mathf.Max(along + distance, front + distance * 0.5f);
                    want = Mathf.Min(want, front + distance - itemHalf - 0.02f);
                    move = d * (want - along) + Vector3.up * 0.01f;
                }
                contents.Add(new Item { pickup = p, closed = p.transform.position, open = p.transform.position + move });
            }
        }

        // ------------------------------------------------------------------ helpers

        static float Extreme(Bounds b, Vector3 d) => Vector3.Dot(b.center, d) + Vector3.Dot(b.extents, Abs(d));
        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>World bounds of everything under root, not counting pickups lying in it.</summary>
        static Bounds BoundsOf(Transform root)
        {
            bool any = false;
            var b = new Bounds(root.position, Vector3.zero);
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r.GetComponentInParent<Pickup>() != null) continue;
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        static AudioClip MakeSlideSound()
        {
            int rate = 44100, length = rate / 4;
            var samples = new float[length];
            float smooth = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = (float)i / length;
                smooth = Mathf.Lerp(smooth, Random.Range(-1f, 1f), 0.08f);   // soft, low rumble
                samples[i] = smooth * Mathf.Sin(t * Mathf.PI) * 0.5f;
            }
            var clip = AudioClip.Create("Slide", length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
