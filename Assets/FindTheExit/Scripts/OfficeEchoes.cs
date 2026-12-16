using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The office remembering you. Made by itself when the game scene loads; nothing to set up.
    ///
    ///  - The office notices the loops: each time round, something small has changed. A chair turned, a clock
    ///    crooked, things nudged out of place; later, every chair in the room turned to face the exit. The first
    ///    time you notice one, you say so.
    ///  - Notes from previous employees: scraps of paper left on desks by the people who were stuck here before
    ///    you. A couple are there from the start, and another turns up every loop.
    ///  - Sound that follows the story: a low hum under everything that slowly detunes every loop and swells once
    ///    the Master Key is gone; near silence in the Supervisor's dark office; a shimmer while you hold the Essence.
    /// </summary>
    public class OfficeEchoes : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { GameAudio.StoryDuck = 1f; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindObjectOfType<FirstPersonController>() == null || FindObjectOfType<LevelLoop>() == null) return;
            new GameObject("Office Echoes").AddComponent<OfficeEchoes>();
        }

        // ------------------------------------------------------------------ the notes

        static readonly string[][] NoteTexts =
        {
            new[] { "A note, in neat handwriting:", "\"Day 12. Every door leads back here. I counted the ceiling tiles twice, just to be sure. Same number. Same stain.\"", "\"- M.\"" },
            new[] { "A note, folded in half:", "\"He gives you a performance review if you do every little job he asks. Don't let the score start to matter.\"", "\"It mattered to me.\"" },
            new[] { "A note, written in a hurry:", "\"The office changes when you're not looking. A chair turned round. A mug moved. It's learning how you walk.\"" },
            new[] { "A note, the ink smudged:", "\"There's a voice in the old computer at the back. It knows things it shouldn't.\"", "\"I didn't trust it. I think I should have.\"" },
            new[] { "A note, pressed hard into the paper:", "\"I took his key. Three loops later there was a white door, and I went through it.\"", "\"If you're reading this, it didn't work. THE WHITE DOOR IS A LIE.\"" },
            new[] { "A note, very small writing:", "\"Something hums under the maintenance room. Like a heartbeat. He never goes down there. Why doesn't he go down there?\"" },
            new[] { "A note, signed with an employee number:", "\"If you report anyone, he'll reward you. Then he owns you. That's how he got me.\"", "\"- No. 0441\"" },
        };

        LevelLoop loop;
        Transform player;
        readonly List<GameObject> notes = new List<GameObject>();
        const int NotesAtStart = 2;

        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        void Start()
        {
            // The extra keyhole plates on Lewy's door: the door's own texture already shows its lock.
            foreach (var t in FindObjectsOfType<Transform>(true))
                if (t.name == "Keyhole plate" && t.parent != null && t.parent.name.Contains("Lewy")) t.gameObject.SetActive(false);
            loop = FindObjectOfType<LevelLoop>();
            var fpc = FindObjectOfType<FirstPersonController>();
            player = fpc != null ? fpc.transform : null;
            PlaceNotes();
            GatherProps();
            StartSound();
        }

        void PlaceNotes()
        {
            if (loop == null || loop.level == null) return;
            var spots = DeskSpots();
            var prefab = Resources.Load<GameObject>("MainMenu/Paper");
            var paperMat = FxKit.Mat(new Color(0.93f, 0.91f, 0.84f), 0.1f);
            var inkMat = FxKit.Mat(new Color(0.15f, 0.15f, 0.2f), 0.1f);
            for (int i = 0; i < NoteTexts.Length && i < spots.Count; i++)
            {
                var (at, yaw) = spots[i];
                var root = new GameObject("Employee Note " + (i + 1));
                root.transform.SetParent(loop.level, true);
                root.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
                if (prefab != null)
                {
                    var paper = Instantiate(prefab, root.transform);
                    paper.name = "Paper";
                    foreach (var c in paper.GetComponentsInChildren<Collider>()) Destroy(c);
                    Fit(paper.transform, 0.3f);
                    // Sit it flat on the desk.
                    var b = BoundsOf(paper);
                    paper.transform.position += Vector3.up * (at.y - b.min.y + 0.002f);
                }
                else
                {
                    FxKit.Box("Paper", root.transform, at + Vector3.up * 0.002f, new Vector3(0.21f, 0.002f, 0.29f), paperMat, false, root.transform.rotation);
                    for (int l = 0; l < 5; l++)
                        FxKit.Box("Ink", root.transform, root.transform.TransformPoint(new Vector3(0f, 0.0035f, 0.09f - l * 0.04f)),
                                  new Vector3(0.14f - (l % 2) * 0.04f, 0.0005f, 0.006f), inkMat, false, root.transform.rotation);
                }
                var box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.02f, 0f);
                box.size = new Vector3(0.3f, 0.03f, 0.34f);
                var note = root.AddComponent<Note>();
                note.lines = NoteTexts[i];
                root.SetActive(i < NotesAtStart);
                notes.Add(root);
            }
        }

        static Bounds BoundsOf(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static void Fit(Transform t, float size)
        {
            var b = BoundsOf(t.gameObject);
            float big = Mathf.Max(b.size.x, b.size.z);
            if (big > 0.0001f) t.localScale *= size / big;
        }

        /// <summary>Clear spots on the tops of desks and tables round the office, spread out, with a facing.</summary>
        List<(Vector3, float)> DeskSpots()
        {
            var result = new List<(Vector3, float)>();
            var desks = new List<Renderer>();
            foreach (var r in loop.level.GetComponentsInChildren<Renderer>())
            {
                string n = r.name.ToLowerInvariant();
                if (!(n.Contains("desk") || n.Contains("table"))) continue;
                var b = r.bounds;
                if (b.size.x < 0.6f && b.size.z < 0.6f) continue;
                if (b.size.x > 6f || b.size.z > 6f) continue;
                if (r.GetComponentInParent<LevelLoopCopy>() != null) continue;
                if (IsInside(r.transform, "Supervisor's Office") || IsInside(r.transform, "Maintenance")) continue;
                desks.Add(r);
            }
            // Shuffle, the same way every game.
            var rng = new System.Random(4417);
            for (int i = desks.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (desks[i], desks[j]) = (desks[j], desks[i]); }

            foreach (var d in desks)
            {
                var b = d.bounds;
                for (int tries = 0; tries < 12; tries++)
                {
                    var from = new Vector3(Mathf.Lerp(b.min.x + 0.15f, b.max.x - 0.15f, (float)rng.NextDouble()), b.max.y + 0.6f,
                                           Mathf.Lerp(b.min.z + 0.15f, b.max.z - 0.15f, (float)rng.NextDouble()));
                    if (!Physics.Raycast(from, Vector3.down, out var hit, b.size.y + 0.8f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.normal.y < 0.95f || hit.point.y < b.min.y + 0.4f) continue;
                    if (!hit.collider.transform.IsChildOf(d.transform) && hit.collider.transform != d.transform &&
                        !d.transform.IsChildOf(hit.collider.transform)) continue;
                    // Room for a sheet of paper (nothing on top of it).
                    if (Physics.CheckBox(hit.point + Vector3.up * 0.06f, new Vector3(0.17f, 0.04f, 0.17f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
                    bool far = true;
                    foreach (var (p, _) in result) if (Vector3.Distance(p, hit.point) < 4f) far = false;
                    if (!far) continue;
                    result.Add((hit.point, (float)rng.NextDouble() * 360f));
                    break;
                }
                if (result.Count >= NoteTexts.Length) break;
            }
            return result;
        }

        static bool IsInside(Transform t, string rootName)
        {
            for (var p = t; p != null; p = p.parent) if (p.name.Contains(rootName)) return true;
            return false;
        }

        // ------------------------------------------------------------------ the office noticing the loops

        readonly List<Transform> chairs = new List<Transform>();
        readonly List<Transform> clocks = new List<Transform>();
        readonly List<Transform> props = new List<Transform>();
        readonly List<Transform> changed = new List<Transform>();
        int remarkedOnLoop = -1, remarks;

        static readonly string[][] NoticeLines =
        {
            new[] { "Was that always facing that way?" },
            new[] { "That's... been moved. I'm sure it wasn't like that before." },
            new[] { "They're all turned the same way now. Towards the door." },
            new[] { "It keeps changing. Every time I come round." },
        };

        void GatherProps()
        {
            if (loop == null || loop.level == null) return;
            var seen = new HashSet<Transform>();
            foreach (var r in loop.level.GetComponentsInChildren<Renderer>())
            {
                if (r.isPartOfStaticBatch) continue;   // fixed in place by Unity: can't be moved
                var t = MovableRoot(r.transform);
                if (t == null || !seen.Add(t)) continue;
                if (t.GetComponentInParent<Interactable>() != null || t.GetComponentInParent<Pickup>() != null || t.GetComponentInParent<ExitDoor>() != null) continue;
                if (t.GetComponentInChildren<Interactable>() != null || t.GetComponentInChildren<Pickup>() != null || t.GetComponentInChildren<Light>() != null) continue;
                if (IsInside(t, "Supervisor's Office")) continue;   // his office stays exactly as he likes it
                if (IsInside(t, "Conference")) continue;            // the conference room's chairs are set out for the meeting
                string n = t.name.ToLowerInvariant();
                var b = BoundsOf(t.gameObject);
                float big = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (n.Contains("chair") && big < 1.6f) chairs.Add(t);
                else if (n.Contains("clock") && big < 1f) clocks.Add(t);
                else if (big > 0.1f && big < 0.6f && !n.Contains("wall") && !n.Contains("floor") && !n.Contains("light") && !n.Contains("plant") && !n.Contains("pot")) props.Add(t);
            }
        }

        /// <summary>The object a renderer belongs to: the topmost parent still small enough to be one thing.</summary>
        Transform MovableRoot(Transform t)
        {
            Transform best = null;
            for (var p = t; p != null && p != loop.level; p = p.parent)
            {
                var b = BoundsOf(p.gameObject);
                if (Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) > 1.8f) break;
                best = p;
            }
            return best;
        }

        void OnLooped(int loops)
        {
            // Another note turns up.
            int show = NotesAtStart + loops;
            for (int i = 0; i < notes.Count; i++) if (notes[i] != null && i < show && !notes[i].activeSelf) notes[i].SetActive(true);

            changed.Clear();
            var rng = new System.Random(loops * 7919 + 13);
            if (loops == 1 && chairs.Count > 0)
            {
                Turn(chairs[rng.Next(chairs.Count)], 180f);
            }
            else if (loops == 2)
            {
                for (int i = 0; i < 3 && props.Count > 0; i++) Nudge(props[rng.Next(props.Count)], rng);
                foreach (var c in clocks) Tilt(c, 12f);
            }
            else if (loops == 3 && loop != null && loop.exitDoor != null)
            {
                // Every chair turned towards the exit.
                Vector3 door = loop.exitDoor.ClosedCenter;
                foreach (var c in chairs)
                {
                    if (Vector3.Distance(c.position, door) > 30f) continue;
                    Vector3 to = door - c.position; to.y = 0f;
                    if (to.sqrMagnitude < 0.01f) continue;
                    c.rotation = Quaternion.LookRotation(to) * Quaternion.Euler(0f, 180f, 0f);   // a chair's front is usually its -Z
                    changed.Add(c);
                }
            }
            else if (loops >= 4)
            {
                for (int i = 0; i < 2 && props.Count > 0; i++) Nudge(props[rng.Next(props.Count)], rng);
                if (chairs.Count > 0) Turn(chairs[rng.Next(chairs.Count)], rng.Next(60, 160));
                foreach (var c in clocks) Tilt(c, (float)(rng.NextDouble() * 40.0 - 20.0));
            }
        }

        void Turn(Transform t, float degrees) { t.Rotate(0f, degrees, 0f, Space.World); changed.Add(t); }
        void Tilt(Transform t, float degrees) { t.Rotate(t.forward, degrees, Space.World); changed.Add(t); }

        void Nudge(Transform t, System.Random rng)
        {
            Vector3 shift = new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f) * 0.5f;
            // Only somewhere it won't fall through or float: a quick check straight down.
            var b = BoundsOf(t.gameObject);
            Vector3 probe = new Vector3(b.center.x + shift.x, b.max.y + 0.2f, b.center.z + shift.z);
            if (Physics.Raycast(probe, Vector3.down, out var hit, b.size.y + 0.6f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.point.y - b.min.y) < 0.05f)
                t.position += shift;
            t.Rotate(0f, rng.Next(25, 120), 0f, Space.World);
            changed.Add(t);
        }

        /// <summary>The first time each loop you get a good look at something that changed, you say so (a few times in all).</summary>
        void Notice()
        {
            if (changed.Count == 0 || remarkedOnLoop == LevelLoop.LoopCount || remarks >= NoticeLines.Length) return;
            if (Dialogue.IsOpen || FirstPersonController.InputBlocked || Camera.main == null) return;
            var cam = Camera.main.transform;
            foreach (var t in changed)
            {
                if (t == null) continue;
                Vector3 to = t.position - cam.position;
                if (to.magnitude > 6f || Vector3.Angle(cam.forward, to) > 20f) continue;
                if (Physics.Linecast(cam.position, t.position + Vector3.up * 0.3f, out var hit, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(t)) continue;
                remarkedOnLoop = LevelLoop.LoopCount;
                Dialogue.Say(NoticeLines[LevelLoop.LoopCount == 3 ? 2 : Mathf.Min(remarks, NoticeLines.Length - 1)]);
                remarks++;
                return;
            }
        }

        // ------------------------------------------------------------------ sound that follows the story

        AudioSource hum, shimmer;

        void StartSound()
        {
            hum = FxKit.Source(gameObject, FxKit.Hum(), 0f, true, GameAudio.Channel.Ambience);
            hum.pitch = 0.5f;
            shimmer = FxKit.Source(gameObject, FxKit.Hum(), 0f, true, GameAudio.Channel.SFX);
            shimmer.pitch = 2.4f;
        }

        void Update()
        {
            if (hum == null) return;

            bool away = MainMenu.Showing || Apartment.Active || FinalRoom.Active || RealityEssenceQuest.InChamber || EndingCutscene.Playing ||
                        FalseExitEnding.Playing || FreedomEnding.Playing || RealityCollapse.Playing;
            bool dark = SupervisorOfficeLights.PlayerInsideDark;
            int stage = RealityDistortion.Stage;

            // The hum: very low, a little flatter every loop, louder once the key is gone, gone in his dark office.
            float pitch = 0.5f * Mathf.Max(0.82f, 1f - 0.012f * LevelLoop.LoopCount);
            float volume = away || dark ? 0f : 0.05f + (stage >= 0 ? 0.03f + 0.03f * stage : 0f) + (RealityEssenceQuest.Unravelling ? 0.08f : 0f);
            hum.pitch = Mathf.MoveTowards(hum.pitch, pitch * (RealityEssenceQuest.Unravelling ? 0.9f + 0.05f * Mathf.Sin(Time.time * 0.7f) : 1f), Time.deltaTime * 0.05f);
            hum.volume = Mathf.MoveTowards(hum.volume, volume, Time.deltaTime * 0.1f);

            // The Essence in your hand: a high, glassy shimmer.
            bool holding = Inventory.Instance != null && Inventory.Instance.Has(RealityEssenceQuest.EssenceId);
            shimmer.volume = Mathf.MoveTowards(shimmer.volume, holding && !away ? 0.06f + 0.02f * Mathf.Sin(Time.time * 2.4f) : 0f, Time.deltaTime * 0.2f);

            // Near silence in the Supervisor's dark office: the music and the building's sounds drop right away.
            GameAudio.StoryDuck = Mathf.MoveTowards(GameAudio.StoryDuck, dark && !away ? 0.15f : 1f, Time.deltaTime * 0.6f);
        }
    }
}
