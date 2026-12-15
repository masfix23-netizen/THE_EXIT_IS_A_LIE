using UnityEngine;

namespace FindTheExit
{
    public abstract class Interactable : MonoBehaviour
    {
        public float reach = 2.3f;

        static Texture2D keyIcon;
        bool lookedAt = false;
        bool isCopy = false;

        /// <summary>True for the twin of this object in the "next loop" copy (which is never interactive).</summary>
        protected bool IsCopy => isCopy;

        protected abstract void Use();

        /// <summary>False for things the Supervisor shouldn't comment on (e.g. the phone he doesn't know about).</summary>
        protected virtual bool SupervisorNotices => true;

        /// <summary>Raised whenever the player uses something with E (for the Supervisor's comments).</summary>
        public static event System.Action<Interactable> Used;

        void Awake()
        {
            isCopy = GetComponentInParent<LevelLoopCopy>() != null;
            if (GetComponentInChildren<Collider>() == null) AddFittedCollider();
        }

        /// <summary>You look at things through their collider, so give a model without one (e.g. a freshly
        /// imported FBX) a box around all of its meshes.</summary>
        void AddFittedCollider()
        {
            bool any = false;
            var b = new Bounds();
            foreach (var mf in GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var mr = mf.GetComponent<Renderer>();
                if (mr != null && mr.isPartOfStaticBatch)
                {
                    // Batched with other static objects: its mesh is the whole combined batch (it could be the size of
                    // the level and trap the player), so use the renderer's own box instead.
                    var wb = mr.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var p = transform.InverseTransformPoint(wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                        if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                        else b.Encapsulate(p);
                    }
                    continue;
                }
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = transform.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                    else b.Encapsulate(p);
                }
            }
            if (!any) return;
            // Safety net: something you press E on is never room-sized. A box that big would trap the player.
            Vector3 world = Vector3.Scale(b.size, new Vector3(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z)));
            if (world.x > 3f || world.y > 3f || world.z > 3f) return;
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = b.size;
        }

        protected virtual void Update()
        {
            lookedAt = false;
            if (isCopy || FirstPersonController.InputBlocked) return;

            lookedAt = IsLookedAt();
            if (lookedAt && Input.GetKeyDown(GameSettings.Interact) && !Dialogue.IsOpen)
            {
                Use();
                if (SupervisorNotices) Used?.Invoke(this);
            }
        }

        /// <summary>Is the player aiming at this (close enough to press E)? Small things can be more forgiving.</summary>
        protected virtual bool IsLookedAt()
        {
            var hit = LookHit(reach, QueryTriggerInteraction.Ignore);
            return hit.HasValue && hit.Value.collider.transform.IsChildOf(transform);
        }

        // ------------------------------------------------------------------ what the player is looking at

        static readonly System.Collections.Generic.Dictionary<Collider, bool> wrapperCache = new System.Collections.Generic.Dictionary<Collider, bool>();

        /// <summary>
        /// A "wrapper" is an invisible box round a whole piece of furniture (a cabinet, a desk, a bin) whose
        /// parts have colliders of their own. It's there to stop you walking through, so looking goes
        /// straight through it to the drawer, note or bin inside.
        /// </summary>
        public static bool IsWrapper(Collider c)
        {
            if (c == null) return false;
            if (wrapperCache.TryGetValue(c, out bool w)) return w;
            w = c is BoxCollider && !c.isTrigger && c.GetComponent<Renderer>() == null;
            if (w)
            {
                w = false;
                foreach (var child in c.GetComponentsInChildren<Collider>())
                    if (child != c) { w = true; break; }
            }
            wrapperCache[c] = w;
            return w;
        }

        /// <summary>The first thing the player's view ray hits, skipping wrapper boxes.</summary>
        public static RaycastHit? LookHit(float reach, QueryTriggerInteraction triggers)
        {
            Camera cam = Camera.main;
            if (cam == null) return null;
            var hits = Physics.RaycastAll(new Ray(cam.transform.position, cam.transform.forward), reach, ~0, triggers);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<FirstPersonController>() != null) continue;   // the player
                if (IsWrapper(h.collider)) continue;
                return h;
            }
            return null;
        }

        protected virtual void OnGUI()
        {
            if (!lookedAt || Event.current.type != EventType.Repaint) return;
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");

            float size = Screen.height * 0.06f;
            GameSettings.DrawKeyPrompt(new Rect(Screen.width / 2 - size / 2, Screen.height * 0.535f, size, size), keyIcon);
        }
    }
}
