using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A sticky note with a 4 digit code written on it (on both sides); press E to note the code down
    /// (see <see cref="Notebook"/>). When the game starts every keypad gets a random code, which is written on a
    /// random sticky note; a few more notes get decoy codes, so there are 4 different numbers in all.
    /// The other sticky notes stay blank. Nothing needs setting up: all objects whose name starts with
    /// "sticky note" / "sticky_note" are used.
    /// </summary>
    public class StickyNote : Interactable
    {
        /// <summary>How many sticky notes have a number on them (the real code(s) plus decoys).</summary>
        public const int NumberedNotes = 4;

        public string code;

        static Material inkMat;
        static Font font;

        readonly List<TextMesh> toFit = new List<TextMesh>();
        float fitWidth, fitHeight;   // room on the note for the text (metres)

        protected override void Use()
        {
            string line = Notebook.Add(code) ? "A sticky note that says " + code + ". I'll note that down."
                                             : "I've already noted this one down: " + code + ".";
            Dialogue.TriggerSay(new[] { line }, "YOU", false);
        }

        // Size the writing to the note once it has been laid out (its size is only known after a frame).
        void LateUpdate()
        {
            for (int i = toFit.Count - 1; i >= 0; i--)
            {
                var tm = toFit[i];
                Vector3 size = Vector3.Scale(tm.GetComponent<MeshRenderer>().localBounds.size, Abs(tm.transform.lossyScale));
                if (size.x <= 0.0001f || size.y <= 0.0001f) continue;
                tm.characterSize *= Mathf.Min(fitWidth * 0.72f / size.x, fitHeight * 0.5f / size.y);
                toFit.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------------ handing out the codes

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void HandOutCodes()
        {
            Random.InitState(System.Environment.TickCount);   // different codes and notes every game
            var used = new HashSet<string>();

            // Every keypad gets its own random code (hidden ones too: they appear on a later loop).
            var keypads = FindObjectsOfType<Keypad>(true).Where(k => !InCopy(k.transform)).ToList();
            foreach (var k in keypads)
            {
                if (k.randomCode) k.code = NewCode(used);
                used.Add(k.code);
            }

            // Keypads with a note of their own have their code written on it.
            var ownNote = keypads.Where(k => k.codeNote != null).ToList();
            foreach (var k in ownNote)
            {
                Write(k.codeNote, k.code);
                var twin = TwinInCopy(k.codeNote);
                if (twin != null) Write(twin, k.code);
            }
            keypads = keypads.Where(k => k.codeNote == null).ToList();

            // Shuffle the other notes: the first carry the keypad codes, the next few decoys, the rest stay blank.
            var notes = FindNotes().Where(n => !InCopy(n) && !ownNote.Any(k => n == k.codeNote || n.IsChildOf(k.codeNote) || k.codeNote.IsChildOf(n)))
                                   .OrderBy(n => Random.value).ToList();
            if (notes.Count < keypads.Count)
                Debug.LogWarning("[Find The Exit] Not enough sticky notes for every keypad code.");
            int numbered = Mathf.Max(NumberedNotes - ownNote.Count, keypads.Count);
            for (int i = 0; i < notes.Count; i++)
            {
                foreach (var old in notes[i].GetComponents<Note>()) old.enabled = false;   // the old built-in note text
                if (i >= numbered) continue;
                string code = i < keypads.Count ? keypads[i].code : NewCode(used);
                Write(notes[i], code);
                var twin = TwinInCopy(notes[i]);   // the same note in the "next loop" copy says the same
                if (twin != null) Write(twin, code);
            }
        }
        static string NewCode(HashSet<string> used)
        {
            string code;
            do code = Random.Range(0, 10000).ToString("0000");
            while (used.Contains(code));
            used.Add(code);
            return code;
        }

        static List<Transform> FindNotes()
        {
            var all = new List<Transform>();
            for (int s = 0; s < UnityEngine.SceneManagement.SceneManager.sceneCount; s++)
                foreach (var root in UnityEngine.SceneManagement.SceneManager.GetSceneAt(s).GetRootGameObjects())
                    all.AddRange(root.GetComponentsInChildren<Transform>(true));
            var notes = all.Where(t => IsNoteName(t.name) && t.gameObject.activeInHierarchy).ToList();
            return notes.Where(t => !notes.Any(o => o != t && t.IsChildOf(o))).ToList();   // top-most only
        }

        static bool IsNoteName(string name)
        {
            string n = name.ToLowerInvariant().Replace('_', ' ');
            return n.StartsWith("sticky note") && !n.Contains("model");
        }

        static bool InCopy(Transform t) => t.GetComponentInParent<LevelLoopCopy>() != null;

        /// <summary>The same object in the loop copy (the copy is made from the level, so it has the same path).</summary>
        static Transform TwinInCopy(Transform t)
        {
            var loop = FindObjectOfType<LevelLoop>();
            var copy = FindObjectOfType<LevelLoopCopy>();
            if (loop == null || loop.level == null || copy == null || !t.IsChildOf(loop.level)) return null;
            var path = new List<Transform>();
            for (var x = t; x != loop.level; x = x.parent) path.Add(x);
            path.Reverse();
            Transform here = copy.transform;
            foreach (var step in path)
            {
                // Match by name, and by which one it is among same-named brothers.
                int nth = 0;
                foreach (Transform sib in step.parent) { if (sib == step) break; if (sib.name == step.name) nth++; }
                Transform found = null;
                foreach (Transform c in here) if (c.name == step.name && nth-- == 0) { found = c; break; }
                if (found == null) return null;
                here = found;
            }
            return here;
        }

        // ------------------------------------------------------------------ writing on the note

        static void Write(Transform noteT, string code)
        {
            var note = noteT.GetComponent<StickyNote>();
            if (note == null) note = noteT.gameObject.AddComponent<StickyNote>();
            note.code = code;
            foreach (var old in noteT.GetComponentsInChildren<Note>(true)) old.enabled = false;   // its old built-in text (e.g. "1406") is wrong now

            var mf = noteT.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;

            // The note is a thin slab: write on both of its big faces.
            Bounds mb = mf.sharedMesh.bounds;
            Transform mt = mf.transform;
            Vector3 size = Vector3.Scale(mb.size, Abs(mt.lossyScale));
            int thin = size.x <= size.y && size.x <= size.z ? 0 : (size.y <= size.z ? 1 : 2);
            Vector3 normal = Axis(mt, thin);
            Vector3 along = Axis(mt, (thin + 1) % 3);
            Vector3 center = mt.TransformPoint(mb.center);
            if (Mathf.Abs(normal.y) > 0.5f && normal.y < 0f) normal = -normal;   // lying flat: "front" is the top
            Vector3 up = Mathf.Abs(normal.y) > 0.5f ? along : Vector3.up;
            float tilt = Random.Range(-6f, 6f);                                  // written by hand, a bit wonky

            foreach (var side in new[] { normal, -normal })
            {
                var textGo = new GameObject("Code " + code);
                textGo.transform.SetParent(noteT, true);
                textGo.transform.position = center + side * (size[thin] * 0.5f + 0.0008f);
                textGo.transform.rotation = Quaternion.LookRotation(-side, up) * Quaternion.Euler(0f, 0f, tilt);
                var tm = textGo.AddComponent<TextMesh>();
                tm.text = code;
                tm.font = GetFont();
                tm.fontSize = 96;            // big glyphs = crisp edges
                tm.fontStyle = FontStyle.Bold;
                tm.characterSize = 0.001f;   // resized to fit in LateUpdate
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.color = new Color(0.08f, 0.1f, 0.32f);   // blue biro
                textGo.GetComponent<MeshRenderer>().sharedMaterial = GetInk();
                textGo.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                note.toFit.Add(tm);

                // How much of the note lies along the text's width and height.
                note.fitWidth = Across(mt, size, textGo.transform.right);
                note.fitHeight = Across(mt, size, textGo.transform.up);

                // Something to look at for E: a thin box just over this face of the note, so the desk or
                // wall it's stuck to can't get in the way.
                var box = textGo.AddComponent<BoxCollider>();
                Vector3 ls = Abs(textGo.transform.lossyScale);
                box.center = new Vector3(0f, 0f, -0.006f / ls.z);
                box.size = new Vector3(Mathf.Max(note.fitWidth, 0.05f) / ls.x, Mathf.Max(note.fitHeight, 0.05f) / ls.y, 0.012f / ls.z);
            }
        }
        static bool SomethingBehind(Transform note, Vector3 from, Vector3 dir, float distance)
        {
            foreach (var h in Physics.RaycastAll(from, dir, distance, ~0, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(note)) return true;
            return false;
        }

        static float Across(Transform t, Vector3 size, Vector3 dir) =>
            Mathf.Abs(Vector3.Dot(Axis(t, 0), dir)) * size.x + Mathf.Abs(Vector3.Dot(Axis(t, 1), dir)) * size.y + Mathf.Abs(Vector3.Dot(Axis(t, 2), dir)) * size.z;

        static Vector3 Axis(Transform t, int i) => (i == 0 ? t.right : i == 1 ? t.up : t.forward).normalized;
        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        static Font GetFont()
        {
            if (font == null)
            {
                font = Resources.Load<Font>("Fonts/MAIN FONT");
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return font;
        }

        /// <summary>Text material that's hidden behind walls (like the name plates), using the font's texture.</summary>
        static Material GetInk()
        {
            if (inkMat == null)
            {
                var f = GetFont();
                f.RequestCharactersInTexture("0123456789", 96, FontStyle.Bold);
                var shader = Shader.Find("FindTheExit/World Text");
                inkMat = shader != null ? new Material(shader) { mainTexture = f.material.mainTexture } : f.material;
                Font.textureRebuilt += rebuilt => { if (rebuilt == font && inkMat != null) inkMat.mainTexture = font.material.mainTexture; };
            }
            return inkMat;
        }
    }
}
