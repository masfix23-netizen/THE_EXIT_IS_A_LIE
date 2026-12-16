using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// You carry one thing at a time, held in your hand at the bottom right of the view.
    /// Look at a <see cref="Pickup"/> and press E to take it; G puts it down in front of you.
    /// Added to the player automatically when the game starts.
    /// </summary>
    public class Inventory : MonoBehaviour
    {
        public static Inventory Instance { get; private set; }

        public KeyCode pickupKey = KeyCode.E;
        public KeyCode dropKey = KeyCode.G;
        public float reach = 2.2f;
        [Tooltip("Where the held item sits, relative to the camera (right, up, forward).")]
        public Vector3 holdOffset = new Vector3(0.26f, -0.24f, 0.55f);
        [Tooltip("How big the held item looks (its largest side, in metres).")]
        public float holdSize = 0.2f;

        Pickup held;           // what you're carrying (switched off in the world while you hold it)
        Transform heldView;    // a plain copy of it, in your hand
        float raise;           // 0 → 1 as it comes up into view
        Pickup lookedAt;
        float promptPop;
        Camera cam;
        GUIStyle labelStyle;
        static Texture2D keyIcon;

        static readonly HashSet<string> taken = new HashSet<string>();

        /// <summary>Forgets everything that was taken (a fresh game).</summary>
        public static void ForgetAll() => taken.Clear();

        /// <summary>True once a pickup has been taken from its spot (so its twin in the loop copy hides too).</summary>
        public static bool IsTaken(string id) => !string.IsNullOrEmpty(id) && taken.Contains(id);

        /// <summary>Shows a line in the dialogue box at the bottom of the screen (spoken by "YOU").</summary>
        public static void ShowMessage(string text) => Dialogue.Say(text, "YOU");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoAdd()
        {
            taken.Clear();
            var fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null && fpc.GetComponent<Inventory>() == null) fpc.gameObject.AddComponent<Inventory>();
        }

        void Awake() => Instance = this;

        void Start()
        {
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearView();
        }

        // ------------------------------------------------------------------ queries

        public Pickup Held => held;
        /// <summary>The copy of the held item in front of the camera (null when your hands are empty).</summary>
        public Transform HeldView => heldView;

        /// <summary>Puts something straight into your hand (whatever you were holding is put down first).</summary>
        public void ForceGive(Pickup p)
        {
            if (p == null) return;
            if (held != null) Drop();
            p.enabled = true;
            Take(p);
        }

        /// <summary>Raised when the player picks something up (for the Supervisor's comments).</summary>
        public static event System.Action<Pickup> PickedUp;

        public bool Has(string itemId) => held != null && held.itemId == itemId;

        /// <summary>Uses up the item in your hand (e.g. a key in a lock). Returns false if you aren't holding one.</summary>
        public bool Consume(string itemId)
        {
            if (!Has(itemId)) return false;
            var item = held;
            held = null;
            ClearView();
            Destroy(item.gameObject);
            return true;
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (cam == null) cam = Camera.main;
            AnimateHeld();
            if (FirstPersonController.InputBlocked) return;

            lookedAt = FindLookedAt();
            if (lookedAt != null && Input.GetKeyDown(GameSettings.Interact) && !Dialogue.IsOpen) Take(lookedAt);
            if (Input.GetKeyDown(GameSettings.Drop) && !FirstPersonController.InputBlocked) Drop();

            promptPop = Mathf.MoveTowards(promptPop, lookedAt != null ? 1f : 0f, Time.deltaTime * 8f);
        }

        Pickup FindLookedAt()
        {
            if (cam == null) return null;
            var hits = Physics.RaycastAll(new Ray(cam.transform.position, cam.transform.forward), reach, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;   // the player itself
                if (Interactable.IsWrapper(h.collider)) continue;          // invisible box round a desk etc.
                var p = h.collider.GetComponentInParent<Pickup>();
                if (p != null && p.enabled) return p.IsCopy ? null : p;
                if (!h.collider.isTrigger) return null;                    // something solid in the way
            }
            return null;
        }

        void Take(Pickup p)
        {
            if (held != null)
            {
                Dialogue.TriggerSay(new[] { "My hands are full.  [" + GameSettings.Name(GameSettings.Drop) + "] to put down what I'm holding." }, "YOU", false);
                return;
            }
            held = p;
            taken.Add(p.Id);
            p.gameObject.SetActive(false);
            BuildView(p);
            PickedUp?.Invoke(p);
        }

        void Drop()
        {
            if (held == null || cam == null) return;
            var item = held;
            held = null;
            ClearView();

            // Put it on whatever is in front of your feet (pulled back if a wall is closer than that).
            Vector3 flatFwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            if (flatFwd.sqrMagnitude < 0.01f) flatFwd = transform.forward;
            float ahead = 0.7f;
            foreach (var h in Physics.RaycastAll(cam.transform.position, flatFwd, ahead + 0.3f, ~0, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(transform)) ahead = Mathf.Min(ahead, h.distance - 0.3f);
            Vector3 start = cam.transform.position + flatFwd * Mathf.Max(0.15f, ahead);
            Vector3 pos = new Vector3(start.x, transform.position.y, start.z);
            var down = Physics.RaycastAll(start, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(down, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in down)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                pos = h.point;
                break;
            }

            // Turn it about its middle, then place it by its visible model rather than its pivot: some models
            // (the old key) sit metres away from their pivot, so moving the pivot would send them out of the level.
            item.dropped = true;
            item.gameObject.SetActive(true);
            var t = item.transform;
            Vector3 mid = BoundsOf(item.gameObject).center;
            t.RotateAround(mid, Vector3.up, Random.Range(0f, 360f));
            var b = BoundsOf(item.gameObject);
            t.position += new Vector3(pos.x - b.center.x, pos.y + 0.003f - b.min.y, pos.z - b.center.z);
            Physics.SyncTransforms();
        }

        // ------------------------------------------------------------------ the item in your hand

        void BuildView(Pickup p)
        {
            ClearView();
            if (cam == null) return;

            // A plain visual copy of the item: no scripts, no colliders. (The original is switched off, so the
            // copy starts switched off too and none of its scripts wake up.)
            var copy = Instantiate(p.gameObject);
            foreach (var c in copy.GetComponentsInChildren<Component>(true))
                if (!(c is Transform) && !(c is MeshFilter) && !(c is Renderer)) DestroyImmediate(c);
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            copy.SetActive(true);
            var b = BoundsOf(copy);

            heldView = new GameObject("Held item").transform;
            heldView.SetParent(cam.transform, false);
            heldView.localScale = Vector3.one * (holdSize / Mathf.Max(b.size.x, b.size.y, b.size.z, 0.01f));
            heldView.localRotation = Quaternion.Euler(p.previewEuler) * Quaternion.Euler(0f, -25f, 0f);
            copy.transform.SetParent(heldView, false);
            copy.transform.localPosition = -b.center;
            raise = 0f;
            AnimateHeld();
        }

        void AnimateHeld()
        {
            if (heldView == null) return;
            raise = Mathf.MoveTowards(raise, 1f, Time.deltaTime * 4f);
            float e = 1f - (1f - raise) * (1f - raise);
            float sway = Mathf.Sin(Time.time * 1.7f) * 0.004f;
            heldView.localPosition = holdOffset + new Vector3(0f, sway - (1f - e) * 0.25f, 0f);
        }

        void ClearView()
        {
            if (heldView != null) Destroy(heldView.gameObject);
            heldView = null;
        }

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // ------------------------------------------------------------------ pick-up prompt

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || promptPop <= 0f || keyIcon == null) return;
            if (labelStyle == null)
                labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow };

            var prev = GUI.color;
            float u = Screen.height;
            float s = u * 0.06f * (0.8f + 0.2f * promptPop);
            var pr = new Rect(Screen.width * 0.5f - s * 0.5f, Screen.height * 0.5f + u * 0.035f, s, s);
            GUI.color = new Color(1f, 1f, 1f, promptPop);
            GameSettings.DrawKeyPrompt(pr, keyIcon);
            if (lookedAt != null)
            {
                labelStyle.fontSize = Mathf.RoundToInt(u * 0.022f);
                var r = new Rect(0f, pr.yMax + u * 0.005f, Screen.width, u * 0.04f);
                GUI.color = new Color(0f, 0f, 0f, promptPop * 0.6f);
                GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), lookedAt.displayName, labelStyle);
                GUI.color = new Color(1f, 1f, 1f, promptPop * 0.9f);
                GUI.Label(r, lookedAt.displayName, labelStyle);
            }
            GUI.color = prev;
        }
    }
}
