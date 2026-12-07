using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FindTheExit
{
    /// <summary>
    /// Two-slot inventory, drawn bottom-left as two small rounded tiles, each showing a slowly turning 3D model
    /// of what's in it. Look at a <see cref="Pickup"/> and press E to take it; 1 / 2 or the mouse wheel pick a
    /// slot; G drops the item in that slot. Added to the player automatically when the game starts.
    /// </summary>
    public class Inventory : MonoBehaviour
    {
        public const int SlotCount = 2;
        public static Inventory Instance { get; private set; }

        public KeyCode pickupKey = KeyCode.E;
        public KeyCode dropKey = KeyCode.G;
        public float reach = 2.2f;

        class Slot
        {
            public Pickup item;
            public Transform stage, pivot;
            public Camera cam;
            public RenderTexture rt;
            public float spin, flash;
        }

        readonly Slot[] slots = new Slot[SlotCount];
        int selected;
        float selectAnim;
        Pickup lookedAt;
        float promptPop;
        Camera cam;
        GUIStyle labelStyle, smallStyle;
        static Texture2D keyIcon;

        static readonly HashSet<string> taken = new HashSet<string>();

        // Far above the level (beyond the player camera's far plane): where the slot models are photographed.
        static readonly Vector3 StageOrigin = new Vector3(0f, 3000f, 0f);
        static readonly Color TileColor = new Color(0.06f, 0.065f, 0.075f, 0.62f);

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

        void Awake()
        {
            Instance = this;
            for (int i = 0; i < SlotCount; i++) slots[i] = new Slot();
        }

        void Start()
        {
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var s in slots) ClearPreview(s);
        }

        // ------------------------------------------------------------------ queries

        public bool Has(string itemId) => IndexOf(itemId) >= 0;

        int IndexOf(string itemId)
        {
            if (slots[selected].item != null && slots[selected].item.itemId == itemId) return selected;
            for (int i = 0; i < SlotCount; i++)
                if (slots[i].item != null && slots[i].item.itemId == itemId) return i;
            return -1;
        }

        /// <summary>Uses up an item (e.g. a key in a lock). Returns false if you don't have one.</summary>
        public bool Consume(string itemId)
        {
            int i = IndexOf(itemId);
            if (i < 0) return false;
            var item = slots[i].item;
            slots[i].item = null;
            ClearPreview(slots[i]);
            if (item != null) Destroy(item.gameObject);
            return true;
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (cam == null) cam = Camera.main;
            if (FirstPersonController.InputBlocked) return;

            if (Input.GetKeyDown(KeyCode.Alpha1)) Select(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Select(1);
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f) Select((selected + (wheel < 0f ? 1 : SlotCount - 1)) % SlotCount);

            lookedAt = FindLookedAt();
            if (lookedAt != null && Input.GetKeyDown(pickupKey) && !Dialogue.IsOpen) Take(lookedAt);
            if (Input.GetKeyDown(dropKey)) Drop();

            promptPop = Mathf.MoveTowards(promptPop, lookedAt != null ? 1f : 0f, Time.deltaTime * 8f);
            selectAnim = Mathf.MoveTowards(selectAnim, 0f, Time.deltaTime * 5f);

            for (int i = 0; i < SlotCount; i++)
            {
                var s = slots[i];
                s.flash = Mathf.MoveTowards(s.flash, 0f, Time.deltaTime * 2.5f);
                if (s.pivot == null || s.item == null) continue;
                s.spin += Time.deltaTime * (i == selected ? 40f : 14f);
                s.pivot.localRotation = Quaternion.Euler(0f, s.spin, 0f) * Quaternion.Euler(s.item.previewEuler);
            }
        }

        void Select(int i)
        {
            if (i == selected) return;
            selected = i;
            selectAnim = 1f;
        }

        Pickup FindLookedAt()
        {
            if (cam == null) return null;
            var hits = Physics.RaycastAll(new Ray(cam.transform.position, cam.transform.forward), reach, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;   // the player itself
                var p = h.collider.GetComponentInParent<Pickup>();
                if (p != null) return p.IsCopy ? null : p;
                if (!h.collider.isTrigger) return null;                    // something solid in the way
            }
            return null;
        }

        void Take(Pickup p)
        {
            int slot = slots[selected].item == null ? selected : -1;
            for (int i = 0; i < SlotCount && slot < 0; i++) if (slots[i].item == null) slot = i;
            if (slot < 0)
            {
                ShowMessage("Your hands are full.  [" + dropKey + "] to drop something");
                return;
            }

            var s = slots[slot];
            s.item = p;
            s.flash = 1f;
            s.spin = 0f;
            BuildPreview(s, slot, p);
            taken.Add(p.Id);
            p.gameObject.SetActive(false);
            if (slot != selected) Select(slot);
        }

        void Drop()
        {
            var s = slots[selected];
            if (s.item == null || cam == null) return;
            var item = s.item;
            s.item = null;
            ClearPreview(s);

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

        // ------------------------------------------------------------------ 3D previews

        void BuildPreview(Slot s, int index, Pickup p)
        {
            ClearPreview(s);
            var stage = new GameObject("Inventory preview " + (index + 1)) { hideFlags = HideFlags.DontSave }.transform;
            stage.position = StageOrigin + Vector3.right * (25f * index);
            s.stage = stage;

            // A plain visual copy of the item: no scripts, no colliders.
            var copy = Instantiate(p.gameObject);
            foreach (var c in copy.GetComponentsInChildren<Component>(true))
                if (!(c is Transform) && !(c is MeshFilter) && !(c is Renderer)) DestroyImmediate(c);
            copy.SetActive(true);
            foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var b = BoundsOf(copy);
            s.pivot = new GameObject("Pivot").transform;
            s.pivot.SetParent(stage, false);
            copy.transform.SetParent(s.pivot, false);
            copy.transform.localPosition = -b.center;
            s.pivot.localRotation = Quaternion.Euler(p.previewEuler);

            float radius = Mathf.Max(b.extents.magnitude, 0.01f);
            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(stage, false);
            var c2 = camGo.AddComponent<Camera>();
            c2.fieldOfView = 24f;
            float dist = radius / Mathf.Sin(c2.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.08f / Mathf.Max(0.2f, p.previewZoom);
            Vector3 dir = new Vector3(0f, 0.32f, -1f).normalized;
            camGo.transform.localPosition = dir * dist;
            camGo.transform.LookAt(stage.position);
            c2.nearClipPlane = Mathf.Max(0.005f, dist - radius * 2f);
            c2.farClipPlane = dist + radius * 2f;
            c2.clearFlags = CameraClearFlags.SolidColor;
            c2.backgroundColor = new Color(TileColor.r, TileColor.g, TileColor.b, 0f);
            c2.allowHDR = false;
            c2.allowMSAA = false;
            c2.depth = -50;
            s.rt = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "InventorySlot" + index };
            c2.targetTexture = s.rt;
            var data = c2.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            s.cam = c2;

            // Soft key + fill light just for the model.
            var key = new GameObject("Key light").AddComponent<Light>();
            key.transform.SetParent(stage, false);
            key.type = LightType.Point;
            key.transform.localPosition = new Vector3(-dist * 0.6f, dist * 0.7f, -dist * 0.6f);
            key.range = dist * 3f;
            key.intensity = 2.2f;
            key.color = new Color(1f, 0.96f, 0.9f);
            var fill = new GameObject("Fill light").AddComponent<Light>();
            fill.transform.SetParent(stage, false);
            fill.type = LightType.Point;
            fill.transform.localPosition = new Vector3(dist * 0.8f, 0f, dist * 0.3f);
            fill.range = dist * 3f;
            fill.intensity = 1.1f;
            fill.color = new Color(0.75f, 0.85f, 1f);
        }

        static void ClearPreview(Slot s)
        {
            if (s == null) return;
            if (s.cam != null) s.cam.targetTexture = null;
            if (s.stage != null) Destroy(s.stage.gameObject);
            if (s.rt != null) { s.rt.Release(); Destroy(s.rt); }
            s.stage = null; s.pivot = null; s.cam = null; s.rt = null;
        }

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // ------------------------------------------------------------------ UI

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var prevColor = GUI.color;
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold, clipping = TextClipping.Overflow };
                smallStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperLeft, clipping = TextClipping.Overflow };
            }

            float u = Screen.height;
            float size = Mathf.Max(62f, u * 0.095f);
            float margin = u * 0.032f, gap = size * 0.16f, radius = size * 0.2f;
            float baseY = Screen.height - margin - size;

            for (int i = 0; i < SlotCount; i++)
            {
                var s = slots[i];
                bool sel = i == selected;
                float grow = sel ? 1f + 0.06f * (1f - selectAnim * selectAnim) : 1f;
                float sz = size * grow;
                var r = new Rect(margin + i * (size + gap) - (sz - size) * 0.5f, baseY - (sz - size) * 0.5f, sz, sz);

                Draw(r, Texture2D.whiteTexture, TileColor, 0f, radius);
                if (s.rt != null)
                {
                    float pad = sz * 0.06f;
                    Draw(new Rect(r.x + pad, r.y + pad, r.width - pad * 2f, r.height - pad * 2f), s.rt, Color.white, 0f, radius * 0.75f);
                }
                float borderA = sel ? 0.9f : 0.22f;
                borderA = Mathf.Max(borderA, s.flash);
                Draw(r, Texture2D.whiteTexture, new Color(1f, 1f, 1f, borderA), sel ? 2f : 1f, radius);

                smallStyle.fontSize = Mathf.RoundToInt(size * 0.15f);
                GUI.color = new Color(1f, 1f, 1f, sel ? 0.75f : 0.35f);
                GUI.Label(new Rect(r.x + size * 0.1f, r.y + size * 0.05f, size, size * 0.3f), (i + 1).ToString(), smallStyle);
                GUI.color = prevColor;
            }

            // Name of the selected item above the tiles, with a faint drop hint.
            var cur = slots[selected].item;
            if (cur != null)
            {
                labelStyle.fontSize = Mathf.RoundToInt(size * 0.19f);
                var nameRect = new Rect(margin + 2f, baseY - size * 0.36f, size * 4f, size * 0.3f);
                Shadowed(nameRect, cur.displayName, labelStyle, 0.92f);
                smallStyle.fontSize = Mathf.RoundToInt(size * 0.14f);
                GUI.color = new Color(1f, 1f, 1f, 0.4f);
                GUI.Label(new Rect(margin + SlotCount * (size + gap) + size * 0.05f, baseY + size * 0.72f, size * 3f, size * 0.3f),
                          "[" + dropKey + "] drop", smallStyle);
                GUI.color = prevColor;
            }

            // Pick-up prompt under the crosshair.
            if (promptPop > 0f && keyIcon != null)
            {
                float s = u * 0.06f * (0.8f + 0.2f * promptPop);
                var pr = new Rect(Screen.width * 0.5f - s * 0.5f, Screen.height * 0.5f + u * 0.035f, s, s);
                GUI.color = new Color(1f, 1f, 1f, promptPop);
                GUI.DrawTexture(pr, keyIcon, ScaleMode.ScaleToFit, true);
                if (lookedAt != null)
                {
                    labelStyle.fontSize = Mathf.RoundToInt(u * 0.022f);
                    var old = labelStyle.alignment;
                    labelStyle.alignment = TextAnchor.UpperCenter;
                    Shadowed(new Rect(0f, pr.yMax + u * 0.005f, Screen.width, u * 0.04f), lookedAt.displayName, labelStyle, promptPop * 0.9f);
                    labelStyle.alignment = old;
                }
                GUI.color = prevColor;
            }
            GUI.color = prevColor;
        }

        static void Draw(Rect r, Texture tex, Color color, float border, float radius) =>
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true, 0f, color, border, radius);

        static void Shadowed(Rect r, string text, GUIStyle style, float alpha)
        {
            var prev = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, alpha * 0.65f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(r, text, style);
            GUI.color = prev;
        }
    }
}
