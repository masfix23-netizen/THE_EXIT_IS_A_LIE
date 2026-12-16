using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The way out for real: the Reality Essence.
    ///
    ///  1. A couple of loops after you first talk to The Interloper, his computer lights up with an urgent message.
    ///     He tells you about the Reality Essence, and opens a hidden door in the maintenance room. From then on he's
    ///     holding reality steady: no distortion (<see cref="Stabilizing"/>).
    ///  2. The door needs the Master Key. Use it and the door opens... and the key shatters.
    ///  3. Through it, a dark chamber: the Essence floats over a pedestal. Take it (a short cinematic): it's in your hand.
    ///  4. Back at his computer, another urgent message: hold the Essence, stand at the exit door, look at it, and use
    ///     it (left click) three times.
    ///  5. The third time, reality breaks (<see cref="RealityCollapse"/>), and the white room is a real way out
    ///     (<see cref="FinalRoom"/> in its freedom version, then <see cref="FreedomEnding"/>).
    ///
    /// Made by itself when the game scene loads. The steps only go forwards and can't be skipped.
    /// </summary>
    public class RealityEssenceQuest : MonoBehaviour
    {
        public const string EssenceId = FinalRoom.EssenceId;
        /// <summary>Loops after you first talk to The Interloper before his important message.</summary>
        public const int LoopsBeforeMessage = 2;
        public const int ActivationsNeeded = 3;

        public enum Step { None, MessagePending, DoorOpen, EssenceTaken, InstructionsPending, Instructed, Broken }

        public static Step Current { get; private set; }
        /// <summary>The Interloper is holding reality steady (from his message until the Essence breaks it).</summary>
        public static bool Stabilizing => Current >= Step.DoorOpen && Current < Step.EssenceTaken;
        /// <summary>The Essence is out in the office: reality is coming apart around it.</summary>
        public static bool Unravelling => HoldingEssenceStep && !InChamber;
        /// <summary>His computer has something important waiting for you.</summary>
        public static bool HasUrgentMessage => Current == Step.MessagePending || Current == Step.InstructionsPending;
        public static bool InChamber { get; private set; }
        public static bool KeyShattered { get; private set; }
        /// <summary>A short scene of this quest is playing (the key, taking the Essence).</summary>
        public static bool Cinematic { get; private set; }
        public static int Activations { get; private set; }

        static int metLoop;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Current = Step.None; InChamber = false; KeyShattered = false; Cinematic = false; Activations = 0; metLoop = -1;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindObjectOfType<FirstPersonController>() == null) return;
            new GameObject("Reality Essence Quest").AddComponent<RealityEssenceQuest>();
        }

        static RealityEssenceQuest instance;

        // ------------------------------------------------------------------ what The Interloper says

        static readonly string[] EssenceMessage =
        {
            "You're here. Good. Listen, this is important, and I don't have long.",
            "He controls almost everything in this building. The doors. The lights. The loop. You.",
            "Almost everything. There's something here he can't control. Something that can stop him.",
            "I call it the Reality Essence.",
            "I don't know exactly where it is. But I can feel it, somewhere inside the building, like a draught under a door.",
            "I've been pushing back against him. Down in the maintenance room, there's a way in that he's kept hidden. I've opened it.",
            "The door is locked, though. Only his Master Key will open it. If you haven't got it yet, it's on his desk.",
            "And while you look... I'll hold things steady. As steady as I can. Go."
        };

        static readonly string[] InstructionsMessage =
        {
            "You're back. Good.",
            "You actually found it.",
            "Listen carefully. That thing is the only reason you still have a chance.",
            "The exit... it's been keeping you here. He's been using it to control where you go.",
            "Take the Essence out. Stand in front of the door and look directly at it.",
            "Then activate it. Three times.",
            "It should break whatever he's done to this place.",
            "I'll try to keep things stable for as long as I can."
        };

        /// <summary>
        /// Called by The Interloper's computer when you use it: the urgent message (if there is one), and the step
        /// moves on. Null if there's nothing urgent.
        /// </summary>
        public static string[] TakeUrgentMessage()
        {
            if (Current == Step.MessagePending)
            {
                Current = Step.DoorOpen;
                if (instance != null) instance.BuildHiddenDoor();
                return EssenceMessage;
            }
            return null;
        }

        /// <summary>You have the Essence (and haven't used it yet): The Interloper only talks about that now.</summary>
        public static bool HoldingEssenceStep => Current == Step.EssenceTaken || Current == Step.InstructionsPending || Current == Step.Instructed;

        static readonly string[] Reminder =
        {
            "Stand in front of the exit door. Look directly at it.",
            "Then use the Essence. Three times. Don't stop until it breaks."
        };

        /// <summary>"What do I do with the Reality Essence?": the full explanation the first time, a reminder after.</summary>
        public static string[] TakeInstructions() => Current == Step.Instructed ? Reminder : InstructionsMessage;

        public static void AfterInstructions()
        {
            if (!HoldingEssenceStep) return;
            bool first = Current != Step.Instructed;
            Current = Step.Instructed;
            if (first) Dialogue.Say("The exit door, then. Hold it up, look right at the door, and use it. [Left Mouse]");
        }

        // ------------------------------------------------------------------ state

        FirstPersonController fpc;
        CharacterController controller;
        HelperComputer computer;
        Transform maintenance;
        float flashUntil, flashStrength;
        Color flashColor = Color.white;
        float fade;               // black overlay for walking through doorways
        float nextNotice;
        float nextClick;

        void Awake() => instance = this;
        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;

        void Start()
        {
            fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null) controller = fpc.GetComponent<CharacterController>();
            foreach (var c in FindObjectsOfType<HelperComputer>(true))
                if (c.GetComponentInParent<LevelLoopCopy>() == null) { computer = c; break; }
            foreach (var t in FindObjectsOfType<Transform>(true))
            {
                if (t.GetComponentInParent<LevelLoopCopy>() != null) continue;
                if (t.name == "My Maintenance Room") { maintenance = t; break; }
                if (t.name == "Secret Maintenance Room") maintenance = t;
            }
            // Work out where the hidden door goes now, a little each frame, so there's no pause when it appears later.
            spotSearch = StartCoroutine(SearchDoorSpot(12));
        }

        Coroutine spotSearch;
        bool spotReady, spotFound;
        Vector3 spotPoint, spotNormal = Vector3.forward;

        void OnLooped(int loops)
        {
            // The Interloper gets his computer running again after the blackout in the Supervisor's office.
            if (HelperComputer.PoweredOff) HelperComputer.PoweredOff = false;
        }

        void Update()
        {
            if (metLoop < 0 && HelperComputer.Met) metLoop = LevelLoop.LoopCount;

            // 1. His important message, a couple of loops after you first spoke.
            if (Current == Step.None && metLoop >= 0 && LevelLoop.LoopCount - metLoop >= LoopsBeforeMessage && HelperComputer.Available)
            {
                Current = Step.MessagePending;
                Notify();
            }
            // 4. Back from the chamber with the Essence: he wants to talk again.
            if (Current == Step.EssenceTaken && !InChamber && !Cinematic && HelperComputer.Available)
            {
                Current = Step.InstructionsPending;
                Notify();
            }
            if (HasUrgentMessage && Time.time >= nextNotice && !HelperComputer.Chatting) { nextNotice = Time.time + 40f; Remind(); }

            DoorUpdate();
            ChamberUpdate();
            HeldGlow();
            ActivationUpdate();
            UnravelUpdate();
        }

        // ------------------------------------------------------------------ the office coming apart around the Essence

        readonly List<Renderer> fadeable = new List<Renderer>();
        readonly List<(Renderer r, float start)> fading = new List<(Renderer, float)>();
        bool fadeGathered, unravelRemarked;
        float nextFade;
        int faded;

        /// <summary>
        /// Back in the office with the Essence: the distortion comes back, all of it at once and growing, and bits of the
        /// office flicker and disappear, one after another.
        /// </summary>
        void UnravelUpdate()
        {
            if (Current == Step.Broken) return;
            if (!Unravelling || Cinematic) return;
            RealityDistortion.Force = Mathf.MoveTowards(RealityDistortion.Force, 0.4f, Time.deltaTime * 0.03f);
            if (RealityDistortion.Force < 0.01f) RealityDistortion.Force = 0.01f;

            if (!unravelRemarked && !Dialogue.IsOpen && !FirstPersonController.InputBlocked)
            {
                unravelRemarked = true;
                StartCoroutine(Remark(new[] { "Everything's... bending. Like the office can't hold itself together around this thing." }, true));
            }

            if (!fadeGathered) GatherFadeable();
            if (Time.time >= nextFade && fadeable.Count > 0 && faded < 70)
            {
                nextFade = Time.time + Random.Range(2.5f, 5f);
                for (int tries = 0; tries < 6; tries++)
                {
                    var r = fadeable[Random.Range(0, fadeable.Count)];
                    fadeable.Remove(r);
                    if (r == null || !r.enabled) continue;
                    if (fpc != null && r.bounds.Contains(new Vector3(fpc.transform.position.x, r.bounds.center.y, fpc.transform.position.z))) continue;
                    fading.Add((r, Time.time));
                    faded++;
                    break;
                }
            }
            for (int i = fading.Count - 1; i >= 0; i--)
            {
                var (r, start) = fading[i];
                if (r == null) { fading.RemoveAt(i); continue; }
                float t = (Time.time - start) / 2.2f;
                if (t >= 1f)
                {
                    r.enabled = false;
                    foreach (var c in r.GetComponents<Collider>()) c.enabled = false;
                    Motes(r.bounds);
                    fading.RemoveAt(i);
                    continue;
                }
                // Flickering out: off more and more of the time.
                r.enabled = Random.value > t * t;
            }
        }

        /// <summary>The small, loose things of the office (not walls, floors, doors, or anything you still need).</summary>
        void GatherFadeable()
        {
            fadeGathered = true;
            var loop = FindObjectOfType<LevelLoop>();
            if (loop == null || loop.level == null) return;
            foreach (var r in loop.level.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is LineRenderer) continue;
                var b = r.bounds;
                float big = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (big > 2.2f || big < 0.12f) continue;
                string n = r.name.ToLowerInvariant();
                if (n.Contains("wall") || n.Contains("floor") || n.Contains("ceiling") || n.Contains("door") || n.Contains("frame") || n.Contains("window")) continue;
                if (r.GetComponentInParent<ExitDoor>() != null || r.GetComponentInParent<Interactable>() != null || r.GetComponentInParent<Pickup>() != null) continue;
                if (r.GetComponentInParent<HelperComputer>() != null || r.GetComponentInParent<Light>() != null) continue;
                if (doorRoot != null && r.transform.IsChildOf(doorRoot)) continue;
                if (computer != null && Vector3.Distance(b.center, computer.transform.position) < 2.5f) continue;   // his desk stays
                fadeable.Add(r);
            }
        }

        static Material moteMatShared;

        /// <summary>A few motes of light drifting up where something was.</summary>
        void Motes(Bounds b)
        {
            if (moteMatShared == null) moteMatShared = FxKit.Mat(Color.black, 0f, new Color(0.6f, 0.95f, 1f) * 2f);
            for (int i = 0; i < 5; i++)
            {
                var go = FxKit.Box("Mote", null, new Vector3(Random.Range(b.min.x, b.max.x), Random.Range(b.min.y, b.max.y), Random.Range(b.min.z, b.max.z)),
                                   Vector3.one * Random.Range(0.01f, 0.025f), moteMatShared, false);
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                StartCoroutine(Rise(go.transform));
            }
        }

        static IEnumerator Rise(Transform t)
        {
            float speed = Random.Range(0.3f, 0.7f);
            for (float a = 0f; a < 2.5f && t != null; a += Time.deltaTime)
            {
                t.position += Vector3.up * speed * Time.deltaTime;
                t.localScale *= 1f - Time.deltaTime * 0.6f;
                yield return null;
            }
            if (t != null) Destroy(t.gameObject);
        }

        void Notify()
        {
            nextNotice = Time.time + 40f;
            Remind();
            StartCoroutine(Remark(Current == Step.MessagePending
                ? new[] { "Is that... The Interloper's computer? It's chiming.", "That doesn't sound like his usual messages. I should go and see." }
                : new[] { "His computer's going off again.", "I should show The Interloper what I found." }));
        }

        /// <summary>You say it yourself, once nothing else is being said.</summary>
        IEnumerator Remark(string[] lines, bool always = false)
        {
            yield return new WaitForSeconds(0.8f);
            while (Dialogue.IsOpen || Choice.IsOpen || FirstPersonController.InputBlocked || MainMenu.Showing) yield return null;
            if (always || HasUrgentMessage) Dialogue.Say(lines);
        }

        void Remind()
        {
            if (GameAudio.I == null) return;
            // Far off (2D, quiet) so you hear it wherever you are, and at the computer itself.
            GameAudio.Play2D(GameAudio.I.computerNotification, 0.25f, GameAudio.Channel.SFX);
            if (computer != null) GameAudio.Notification(computer.transform.position);
        }

        static void Think(string line)
        {
            if (!Dialogue.IsOpen) Dialogue.Say(line);
        }

        void Flash(Color c, float strength) { flashColor = c; flashStrength = strength; flashUntil = Time.time + 0.6f; }

        bool Holding(string id) => Inventory.Instance != null && Inventory.Instance.Has(id);

        Camera Cam => Camera.main;

        // ------------------------------------------------------------------ 2. the hidden door

        Transform doorRoot, doorHinge, doorPanel;
        Vector3 doorPoint, doorNormal, doorSide;
        bool doorBuilt, doorOpen, doorBusy;
        Light doorGlow;
        readonly List<Renderer> doorStrips = new List<Renderer>();
        float doorPrompt;
        Texture2D keyIcon;
        GUIStyle hintStyle, promptStyle;

        Material doorTexMat;

        /// <summary>A copy of one of the level's door materials, tinted; a plain colour if none is in the scene.</summary>
        static Material DoorMaterial(string[] names, Color tint, Color fallback)
        {
            foreach (var n in names)
            {
                var src = FxKit.SceneMaterial(n);
                if (src == null) continue;
                var m = new Material(src) { name = src.name + " (Distorted)" };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", m.GetColor("_BaseColor") * tint);
                return m;
            }
            return FxKit.Mat(fallback, 0.4f);
        }

        void BuildHiddenDoor()
        {
            if (doorBuilt) return;
            doorBuilt = true;
            if (!spotReady)
            {
                // Not finished in the background yet: finish it now.
                if (spotSearch != null) StopCoroutine(spotSearch);
                var all = SearchDoorSpot(int.MaxValue);
                while (all.MoveNext()) { }
            }
            doorPoint = spotPoint; doorNormal = spotNormal;
            if (!spotFound)
            {
                // No free wall: the door stands on its own in the middle of the room (it still leads where it leads).
                var b = MaintenanceFloor();
                doorPoint = new Vector3(b.center.x, b.min.y, b.center.z);
                doorNormal = Vector3.forward;
            }
            doorSide = Vector3.Cross(Vector3.up, doorNormal);
            keyIcon = Resources.Load<Texture2D>("UI/KeyE");

            const float W = 0.95f, H = 2.05f;
            doorRoot = new GameObject("Hidden Door (Reality Essence)").transform;
            doorRoot.SetParent(maintenance, true);
            doorRoot.SetPositionAndRotation(doorPoint, Quaternion.LookRotation(doorNormal));
            // The building's own doors, just... not quite right: a sickly tint, and the picture slips now and then.
            var metal = DoorMaterial(new[] { "Maint_Door_Storage", "DoorPack_Aged", "DoorPack", "Door_Wood" }, new Color(0.78f, 0.86f, 0.9f), new Color(0.16f, 0.16f, 0.17f));
            var frame = DoorMaterial(new[] { "DoorFrame", "Window_Frame" }, new Color(0.7f, 0.75f, 0.8f), new Color(0.08f, 0.08f, 0.09f));
            doorTexMat = metal;
            var strip = FxKit.Mat(new Color(0.1f, 0.2f, 0.2f), 0.5f, new Color(0.25f, 0.9f, 1f) * 1.4f);
            var dark = FxKit.Mat(Color.black, 0f);
            var brass = FxKit.Mat(new Color(0.75f, 0.6f, 0.25f), 0.8f);

            Vector3 P(float x, float y, float z) => doorRoot.TransformPoint(new Vector3(x, y, z));
            var rot = doorRoot.rotation;
            // The darkness behind it.
            FxKit.Box("Doorway Dark", doorRoot, P(0f, H * 0.5f, 0.012f), new Vector3(W, H, 0.01f), dark, false, rot);
            // Frame.
            FxKit.Box("Frame L", doorRoot, P(-W * 0.5f - 0.05f, H * 0.5f, 0.04f), new Vector3(0.1f, H + 0.1f, 0.08f), frame, true, rot);
            FxKit.Box("Frame R", doorRoot, P(W * 0.5f + 0.05f, H * 0.5f, 0.04f), new Vector3(0.1f, H + 0.1f, 0.08f), frame, true, rot);
            FxKit.Box("Frame Top", doorRoot, P(0f, H + 0.05f, 0.04f), new Vector3(W + 0.2f, 0.1f, 0.08f), frame, true, rot);
            // A faint cold glow round the edge: The Interloper holding it open.
            doorStrips.Add(FxKit.Box("Glow L", doorRoot, P(-W * 0.5f - 0.105f, H * 0.5f, 0.05f), new Vector3(0.012f, H + 0.1f, 0.06f), strip, false, rot).GetComponent<Renderer>());
            doorStrips.Add(FxKit.Box("Glow R", doorRoot, P(W * 0.5f + 0.105f, H * 0.5f, 0.05f), new Vector3(0.012f, H + 0.1f, 0.06f), strip, false, rot).GetComponent<Renderer>());
            doorStrips.Add(FxKit.Box("Glow Top", doorRoot, P(0f, H + 0.105f, 0.05f), new Vector3(W + 0.22f, 0.012f, 0.06f), strip, false, rot).GetComponent<Renderer>());

            // The panel, on a hinge at its left edge.
            doorHinge = new GameObject("Hinge").transform;
            doorHinge.SetParent(doorRoot, false);
            doorHinge.localPosition = new Vector3(-W * 0.5f, 0f, 0.045f);
            doorPanel = FxKit.Box("Panel", doorRoot, P(0f, H * 0.5f, 0.045f), new Vector3(W - 0.01f, H - 0.01f, 0.05f), metal, true, rot).transform;
            // Slightly warped: skewed out of true, like it doesn't quite fit this world.
            doorRoot.rotation = doorRoot.rotation * Quaternion.Euler(0f, 0f, 1.2f);
            doorPanel.SetParent(doorHinge, true);

            var g = new GameObject("Door Glow");
            g.transform.SetParent(doorRoot, false);
            g.transform.localPosition = new Vector3(0f, H + 0.3f, 0.5f);
            doorGlow = g.AddComponent<Light>();
            doorGlow.type = LightType.Point;
            doorGlow.color = new Color(0.4f, 0.9f, 1f);
            doorGlow.range = 3.5f;
            doorGlow.intensity = 0.9f;
        }

        Bounds MaintenanceFloor()
        {
            var floors = new List<Bounds>();
            if (maintenance != null)
                foreach (var r in maintenance.GetComponentsInChildren<Renderer>())
                    if (r.name.StartsWith("Room_Floor")) floors.Add(r.bounds);
            if (floors.Count == 0 && maintenance != null)
                foreach (var r in maintenance.GetComponentsInChildren<Renderer>()) floors.Add(r.bounds);
            if (floors.Count == 0) return new Bounds(Vector3.zero, Vector3.one);
            var b = floors[0];
            foreach (var f in floors) b.Encapsulate(f);
            return b;
        }

        /// <summary>
        /// A stretch of the maintenance room's wall with room for a door: flat, solid behind, clear in front.
        /// Prefers the most open spot.
        /// </summary>
        IEnumerator SearchDoorSpot(int samplesPerFrame)
        {
            yield return null;
            Vector3 point = Vector3.zero, normal = Vector3.forward;
            int samples = 0;
            if (maintenance == null) { spotReady = true; spotFound = false; yield break; }
            var floors = new List<Bounds>();
            foreach (var r in maintenance.GetComponentsInChildren<Renderer>())
                if (r.name.StartsWith("Room_Floor")) floors.Add(r.bounds);
            if (floors.Count == 0) floors.Add(MaintenanceFloor());

            float best = -1f;
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            foreach (var f in floors)
            {
                float floorY = f.max.y;
                for (float x = f.min.x + 0.6f; x <= f.max.x - 0.6f; x += 0.8f)
                    for (float z = f.min.z + 0.6f; z <= f.max.z - 0.6f; z += 0.8f)
                    {
                        if (++samples % samplesPerFrame == 0) yield return null;
                        Vector3 o = new Vector3(x, floorY + 1.1f, z);
                        if (Physics.CheckSphere(o, 0.3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        foreach (var d in dirs)
                        {
                            if (!Physics.Raycast(o, d, out var hit, 7f, ~0, QueryTriggerInteraction.Ignore)) continue;
                            if (Mathf.Abs(hit.normal.y) > 0.15f || !hit.collider.transform.IsChildOf(maintenance)) continue;
                            if (hit.collider.GetComponentInParent<FirstPersonController>() != null) continue;
                            Vector3 n = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
                            if (Vector3.Dot(n, -d) < 0.9f) continue;
                            Vector3 side = Vector3.Cross(Vector3.up, n);
                            Vector3 wall = new Vector3(hit.point.x, floorY, hit.point.z);
                            if (!Flat(wall, n, side)) continue;
                            // Clear in front: no furnace, pipes or crates.
                            Vector3 front = wall + n * 0.8f + Vector3.up * 1.1f;
                            if (Physics.CheckBox(front, new Vector3(0.65f, 0.95f, 0.55f), Quaternion.LookRotation(n), ~0, QueryTriggerInteraction.Ignore)) continue;
                            float room = Physics.Raycast(wall + Vector3.up * 1.1f + n * 0.05f, n, out var h2, 10f, ~0, QueryTriggerInteraction.Ignore) ? h2.distance : 10f;
                            if (room > best) { best = room; point = wall; normal = n; }
                        }
                    }
            }
            spotPoint = point; spotNormal = normal;
            spotFound = best > 1.6f;
            spotReady = true;
        }

        /// <summary>The wall is one flat surface across the door's width and height (no openings, no corners).</summary>
        static bool Flat(Vector3 wall, Vector3 n, Vector3 side)
        {
            foreach (float s in new[] { -0.6f, 0f, 0.6f })
                foreach (float y in new[] { 0.25f, 1.1f, 2.05f })
                {
                    Vector3 from = wall + side * s + Vector3.up * y + n * 0.4f;
                    if (!Physics.Raycast(from, -n, out var h, 0.6f, ~0, QueryTriggerInteraction.Ignore)) return false;
                    if (Mathf.Abs(h.distance - 0.4f) > 0.06f || Vector3.Dot(h.normal, n) < 0.95f) return false;
                }
            return true;
        }

        void DoorUpdate()
        {
            if (!doorBuilt || doorPanel == null) return;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 1.6f);
            if (doorGlow != null) doorGlow.intensity = 0.9f * pulse;
            // The texture slips sideways now and then: a glitch in the door.
            if (doorTexMat != null)
            {
                bool slip = Mathf.PerlinNoise(Time.time * 1.7f, 4.2f) > 0.72f;
                var off = slip ? new Vector2(Random.Range(-0.04f, 0.04f), Random.Range(-0.015f, 0.015f)) : Vector2.zero;
                if (doorTexMat.HasProperty("_BaseMap")) doorTexMat.SetTextureOffset("_BaseMap", off);
                FxKit.Emit(doorTexMat, slip ? new Color(0.05f, 0.18f, 0.2f) : new Color(0.01f, 0.03f, 0.035f));
            }

            bool looking = false;
            var cam = Cam;
            if (!doorOpen && !doorBusy && cam != null && !FirstPersonController.InputBlocked && !MainMenu.Showing &&
                Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, 2.3f, ~0, QueryTriggerInteraction.Ignore))
                looking = hit.collider.transform.IsChildOf(doorRoot);
            doorPrompt = Mathf.MoveTowards(doorPrompt, looking ? 1f : 0f, Time.deltaTime * 8f);

            if (looking && Input.GetKeyDown(GameSettings.Interact) && !Dialogue.IsOpen && !Choice.IsOpen)
            {
                if (Holding(MasterKeyEvent.KeyId)) StartCoroutine(UnlockDoor());
                else if (Inventory.IsTaken(MasterKeyEvent.KeyId))
                    Dialogue.Say("It's locked. The Master Key should open it... I need to be holding it.");
                else
                    Dialogue.Say("A heavy door. It's locked, and the lock looks old. It needs a special key. The Master Key, from his desk?");
            }

            // Through the open doorway: into the chamber.
            if (doorOpen && !doorBusy && !InChamber && fpc != null && !FirstPersonController.InputBlocked)
            {
                Vector3 rel = fpc.transform.position - doorPoint;
                float ahead = Vector3.Dot(rel, doorNormal), across = Vector3.Dot(rel, doorSide);
                if (ahead < 0.75f && ahead > -0.5f && Mathf.Abs(across) < 0.5f && Mathf.Abs(rel.y) < 2f)
                    StartCoroutine(GoInto(true));
            }
        }

        /// <summary>The Master Key turns, the door swings open, and the key shatters in your hand.</summary>
        IEnumerator UnlockDoor()
        {
            doorBusy = true;
            Cinematic = true;
            FirstPersonController.InputBlocked = true;
            GameAudio.Door(doorRoot, GameAudio.DoorSound.Unlock);
            yield return new WaitForSeconds(0.7f);

            // The door swings open, slowly, on stiff hinges.
            GameAudio.Door(doorRoot, GameAudio.DoorSound.Open);
            Quaternion closed = doorHinge.localRotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.6f)
            {
                float e = 1f - Mathf.Pow(1f - t, 3f);
                doorHinge.localRotation = closed * Quaternion.Euler(0f, -105f * e, 0f);
                yield return null;
            }
            doorHinge.localRotation = closed * Quaternion.Euler(0f, -105f, 0f);
            doorOpen = true;
            // The room behind it is made now, well before anyone walks in (its floor is solid long before it's needed).
            BuildChamber();

            // The key, still in your hand, starts to glow... and comes apart.
            var inv = Inventory.Instance;
            var view = inv != null ? inv.HeldView : null;
            var glowMat = FxKit.Mat(new Color(0.8f, 0.95f, 1f), 0.6f, new Color(0.5f, 0.9f, 1f));
            Vector3 at = view != null ? view.position : (Cam != null ? Cam.transform.position + Cam.transform.forward * 0.5f : doorPoint + Vector3.up);
            var hum = FxKit.Source(gameObject, FxKit.Rise(), 0.5f, false);
            hum.pitch = 0.8f;
            if (view != null)
            {
                var light = new GameObject("Key Glow").AddComponent<Light>();
                light.transform.SetParent(view, false);
                light.type = LightType.Point;
                light.color = new Color(0.5f, 0.9f, 1f);
                light.range = 1.5f;
                foreach (var r in view.GetComponentsInChildren<Renderer>()) r.sharedMaterial = glowMat;
                for (float t = 0f; t < 1f; t += Time.deltaTime / 1.2f)
                {
                    light.intensity = Mathf.Lerp(0f, 4f, t);
                    FxKit.Emit(glowMat, new Color(0.5f, 0.9f, 1f) * Mathf.Lerp(0.5f, 6f, t * t));
                    view.localPosition += Random.insideUnitSphere * 0.002f * t;   // trembling
                    yield return null;
                }
                at = view.position;
            }
            if (inv != null) inv.Consume(MasterKeyEvent.KeyId);
            KeyShattered = true;
            FxKit.OneShot(FxKit.Shatter(false), 1f, 0.75f);
            FxKit.OneShot(FxKit.Crack(2), 0.9f, 0.7f);
            FxKit.OneShot(FxKit.Boom(), 0.5f, 1.6f);
            Flash(new Color(0.6f, 0.95f, 1f), 0.5f);
            yield return KeyFragments(at);

            FirstPersonController.InputBlocked = false;
            Cinematic = false;
            doorBusy = false;
            yield return new WaitForSeconds(0.3f);
            Dialogue.Say("The key... it just broke apart. Like it was never meant to leave his office.");
        }

        /// <summary>The key in pieces: shards of dark iron and sparks, flung out, then hanging, then gone.</summary>
        IEnumerator KeyFragments(Vector3 at)
        {
            var iron = FxKit.Mat(new Color(0.22f, 0.19f, 0.16f), 0.7f, new Color(0.15f, 0.35f, 0.4f));
            var spark = FxKit.Mat(Color.white, 0.5f, new Color(0.6f, 0.95f, 1f) * 4f);
            var pieces = new List<(Transform t, Vector3 v, Vector3 spin)>();
            for (int i = 0; i < 28; i++)
            {
                bool isSpark = i % 3 == 0;
                float s = isSpark ? Random.Range(0.004f, 0.01f) : Random.Range(0.008f, 0.025f);
                var go = FxKit.Box(isSpark ? "Spark" : "Key Shard", null, at, new Vector3(s, s * Random.Range(1f, 2.5f), s), isSpark ? spark : iron, false, Random.rotation);
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pieces.Add((go.transform, Random.insideUnitSphere * Random.Range(0.6f, 2.2f) + Vector3.up * 0.4f, Random.insideUnitSphere * 720f));
            }
            var burst = new GameObject("Key Burst").AddComponent<Light>();
            burst.transform.position = at;
            burst.type = LightType.Point;
            burst.color = new Color(0.55f, 0.92f, 1f);
            burst.range = 4f;
            for (float t = 0f; t < 2f; t += Time.deltaTime)
            {
                float drag = t < 0.25f ? 1f : Mathf.Lerp(0.15f, 0.6f, (t - 0.25f) / 1.75f);   // they hang in the air a moment
                for (int i = 0; i < pieces.Count; i++)
                {
                    var p = pieces[i];
                    if (p.t == null) continue;
                    p.v += Vector3.down * (t < 0.6f ? 0.3f : 6f) * Time.deltaTime;
                    p.t.position += p.v * drag * Time.deltaTime;
                    p.t.Rotate(p.spin * drag * Time.deltaTime, Space.World);
                    if (t > 1.3f) p.t.localScale *= 1f - Time.deltaTime * 2.5f;
                    pieces[i] = p;
                }
                burst.intensity = Mathf.Lerp(5f, 0f, t / 0.8f);
                yield return null;
            }
            foreach (var p in pieces) if (p.t != null) Destroy(p.t.gameObject);
            Destroy(burst.gameObject);
        }

        // ------------------------------------------------------------------ 3. the chamber

        static readonly Vector3 ChamberOrigin = new Vector3(3000f, -2200f, 3000f);   // far from everything
        const float ChamberSize = 9f, ChamberHeight = 7f;
        /// <summary>You arrive this far above the floor (and drop onto it while the screen is still black).</summary>
        const float ArriveHeight = 4.1f;
        /// <summary>The Essence floats this far above the top of its pedestal.</summary>
        const float AbovePedestal = 1.5f;
        Collider floorSolid;
        Renderer pedestalTop;
        /// <summary>The top of the chamber's floor, measured from the floor itself.</summary>
        float FloorTop => floorSolid != null ? floorSolid.bounds.max.y : ChamberOrigin.y;
        /// <summary>Where the Essence floats, measured from the pedestal itself.</summary>
        float EssenceY => (pedestalTop != null ? pedestalTop.bounds.max.y : ChamberOrigin.y + 0.97f) + AbovePedestal;
        /// <summary>Where the Essence floats: well clear of the pedestal (its top is at about 1 m).</summary>
        Transform chamber, essence, essenceSpin;
        Light essenceLight;
        Pickup essencePickup;
        AudioSource chamberHum, chamberDrone;
        bool essenceTaken;
        float essencePrompt;
        readonly List<(Transform t, float r, float h, float a, float speed, Vector3 spin)> floaters = new List<(Transform, float, float, float, float, Vector3)>();
        readonly List<(Transform t, float speed)> motes = new List<(Transform, float)>();
        float transitionCooldown;

        // What the chamber changes, and puts back when you leave.
        bool fogWas; Color fogColorWas; FogMode fogModeWas; float fogDensityWas, fogStartWas, fogEndWas;
        UnityEngine.Rendering.AmbientMode ambientModeWas; Color ambientWas, skyWas, equatorWas, groundWas; float ambientIWas;
        readonly List<Light> sunsOff = new List<Light>();

        void BuildChamber()
        {
            if (chamber != null) return;
            chamber = new GameObject("Reality Essence Chamber").transform;
            chamber.position = ChamberOrigin;
            Vector3 o = ChamberOrigin;
            float h = ChamberSize * 0.5f, t = 0.4f;
            var stone = FxKit.Surface("Maint_Wall", new Color(0.18f, 0.18f, 0.2f), new Vector2(3f, 2f), new Color(0.1f, 0.1f, 0.11f));
            var floor = FxKit.Surface("Maint_Floor", new Color(0.2f, 0.2f, 0.22f), new Vector2(3f, 3f), new Color(0.1f, 0.1f, 0.11f));
            // The floor you see, and one thick solid floor under it (wider than the room) that you stand on.
            FxKit.Box("Floor", chamber, o + new Vector3(0f, -t * 0.5f, 0f), new Vector3(ChamberSize + 2 * t, t, ChamberSize + 2 * t), floor);
            var slab = new GameObject("Floor Solid");
            slab.transform.SetParent(chamber, false);
            slab.transform.position = o + new Vector3(0f, -1f, 0f);
            var sc = slab.AddComponent<BoxCollider>();
            sc.size = new Vector3(ChamberSize + 6f, 2f, ChamberSize + 6f);
            floorSolid = sc;
            FxKit.Box("Ceiling", chamber, o + new Vector3(0f, ChamberHeight + t * 0.5f, 0f), new Vector3(ChamberSize + 2 * t, t, ChamberSize + 2 * t), stone);
            FxKit.Box("Wall L", chamber, o + new Vector3(-h - t * 0.5f, ChamberHeight * 0.5f, 0f), new Vector3(t, ChamberHeight, ChamberSize), stone);
            FxKit.Box("Wall R", chamber, o + new Vector3(h + t * 0.5f, ChamberHeight * 0.5f, 0f), new Vector3(t, ChamberHeight, ChamberSize), stone);
            FxKit.Box("Wall Far", chamber, o + new Vector3(0f, ChamberHeight * 0.5f, h + t * 0.5f), new Vector3(ChamberSize, ChamberHeight, t), stone);
            FxKit.Box("Wall Near", chamber, o + new Vector3(0f, ChamberHeight * 0.5f, -h - t * 0.5f), new Vector3(ChamberSize, ChamberHeight, t), stone);
            // The way back: a doorway full of dim, warm light (the maintenance room).
            var warm = FxKit.Mat(Color.black, 0f, new Color(0.35f, 0.25f, 0.15f));
            var frame = FxKit.Mat(new Color(0.08f, 0.08f, 0.09f), 0.3f);
            FxKit.Box("Way Back", chamber, o + new Vector3(0f, 1.025f, -h + 0.01f), new Vector3(0.95f, 2.05f, 0.02f), warm, false);
            FxKit.Box("Way Back Frame L", chamber, o + new Vector3(-0.525f, 1.05f, -h + 0.04f), new Vector3(0.1f, 2.15f, 0.08f), frame);
            FxKit.Box("Way Back Frame R", chamber, o + new Vector3(0.525f, 1.05f, -h + 0.04f), new Vector3(0.1f, 2.15f, 0.08f), frame);
            FxKit.Box("Way Back Frame Top", chamber, o + new Vector3(0f, 2.1f, -h + 0.04f), new Vector3(1.15f, 0.1f, 0.08f), frame);
            var spill = new GameObject("Way Back Light").AddComponent<Light>();
            spill.transform.SetParent(chamber, false);
            spill.transform.position = o + new Vector3(0f, 1.2f, -h + 0.5f);
            spill.type = LightType.Point;
            spill.color = new Color(1f, 0.75f, 0.5f);
            spill.range = 2.5f;
            spill.intensity = 0.5f;

            // The pedestal.
            var ped = FxKit.Mat(new Color(0.12f, 0.12f, 0.13f), 0.35f);
            var trim = FxKit.Mat(new Color(0.1f, 0.15f, 0.16f), 0.6f, new Color(0.2f, 0.7f, 0.8f) * 0.6f);
            Cyl("Pedestal Base", o + new Vector3(0f, 0.08f, 0f), new Vector3(1.1f, 0.08f, 1.1f), ped);
            Cyl("Pedestal Column", o + new Vector3(0f, 0.5f, 0f), new Vector3(0.45f, 0.38f, 0.45f), ped);
            pedestalTop = Cyl("Pedestal Top", o + new Vector3(0f, 0.92f, 0f), new Vector3(0.75f, 0.05f, 0.75f), ped).GetComponent<Renderer>();
            Cyl("Pedestal Ring", o + new Vector3(0f, 0.975f, 0f), new Vector3(0.6f, 0.006f, 0.6f), trim);

            // The Essence: a bright core in a slowly turning crystal shell.
            essence = new GameObject("Reality Essence").transform;
            essence.SetParent(chamber, false);
            Physics.SyncTransforms();
            essence.position = new Vector3(o.x, EssenceY, o.z);
            var col = essence.gameObject.AddComponent<SphereCollider>();
            col.radius = 0.35f;
            var coreMat = FxKit.Mat(Color.white, 0.9f, new Color(0.7f, 0.95f, 1f) * 5f);
            var shellMat = FxKit.Mat(new Color(0.55f, 0.85f, 0.95f), 0.95f, new Color(0.2f, 0.6f, 0.75f) * 1.6f);
            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(core.GetComponent<Collider>());
            core.name = "Core";
            core.transform.SetParent(essence, false);
            core.transform.localScale = Vector3.one * 0.16f;
            core.GetComponent<MeshRenderer>().sharedMaterial = coreMat;
            essenceSpin = new GameObject("Shell").transform;
            essenceSpin.SetParent(essence, false);
            for (int i = 0; i < 2; i++)
            {
                var shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(shell.GetComponent<Collider>());
                shell.name = "Facet";
                shell.transform.SetParent(essenceSpin, false);
                shell.transform.localScale = Vector3.one * 0.24f;
                shell.transform.localRotation = i == 0 ? Quaternion.Euler(45f, 0f, 45f) : Quaternion.Euler(0f, 45f, 35.26f);
                var mr = shell.GetComponent<MeshRenderer>();
                mr.sharedMaterial = shellMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            essencePickup = essence.gameObject.AddComponent<Pickup>();
            essencePickup.itemId = EssenceId;
            essencePickup.displayName = "Reality Essence";
            essencePickup.uniqueId = EssenceId;
            essencePickup.previewEuler = new Vector3(10f, 20f, 0f);
            essencePickup.enabled = false;   // taken with its own little scene, not the ordinary pick-up

            var lg = new GameObject("Essence Light");
            lg.transform.SetParent(chamber, false);
            lg.transform.position = essence.position;
            essenceLight = lg.AddComponent<Light>();
            essenceLight.type = LightType.Point;
            essenceLight.color = new Color(0.45f, 0.9f, 1f);
            essenceLight.range = 6f;
            essenceLight.intensity = 2.2f;
            essenceLight.shadows = LightShadows.Soft;
            var top = new GameObject("Pedestal Light").AddComponent<Light>();
            top.transform.SetParent(chamber, false);
            top.transform.position = o + new Vector3(0f, ChamberHeight - 0.2f, 0f);
            top.transform.rotation = Quaternion.LookRotation(Vector3.down);
            top.type = LightType.Spot;
            top.spotAngle = 28f;
            top.range = 9.5f;
            top.intensity = 1.2f;
            top.color = new Color(0.7f, 0.8f, 1f);

            // Bits of stone floating round it, and motes of light drifting up.
            var chip = FxKit.Surface("Maint_Wall", new Color(0.3f, 0.3f, 0.32f), Vector2.one, new Color(0.2f, 0.2f, 0.22f));
            for (int i = 0; i < 16; i++)
            {
                float s = Random.Range(0.03f, 0.11f);
                var go = FxKit.Box("Fragment", chamber, o, new Vector3(s, s * Random.Range(0.5f, 1.4f), s * Random.Range(0.5f, 1.2f)), chip, false, Random.rotation);
                floaters.Add((go.transform, Random.Range(0.45f, 1.3f), Random.Range(1.3f, 2.9f), Random.value * 360f, Random.Range(8f, 22f) * (Random.value < 0.5f ? 1f : -1f), Random.insideUnitSphere * 40f));
            }
            var moteMat = FxKit.Mat(Color.black, 0f, new Color(0.5f, 0.95f, 1f) * 2.5f);
            for (int i = 0; i < 30; i++)
            {
                var go = FxKit.Box("Mote", chamber, o + new Vector3(Random.Range(-1.2f, 1.2f), Random.Range(0.3f, 3f), Random.Range(-1.2f, 1.2f)), Vector3.one * Random.Range(0.008f, 0.018f), moteMat, false);
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                motes.Add((go.transform, Random.Range(0.08f, 0.25f)));
            }

            chamberHum = FxKit.Source(chamber.gameObject, FxKit.Hum(), 0f, true, GameAudio.Channel.Ambience);
            chamberHum.spatialBlend = 1f;
            chamberHum.minDistance = 0.8f;
            chamberHum.maxDistance = 9f;
            chamberHum.rolloffMode = AudioRolloffMode.Linear;
            chamberHum.transform.position = essence.position;
            chamberDrone = FxKit.Source(chamber.gameObject, GameAudio.I != null ? GameAudio.I.horrorDrone : null, 0f, true, GameAudio.Channel.Ambience);
            chamberDrone.pitch = 0.55f;
            Physics.SyncTransforms();
        }

        /// <summary>Where you arrive in the chamber: just inside the doorway, facing the Essence.</summary>
        static Vector3 ChamberEntry => ChamberOrigin + new Vector3(0f, 0f, -ChamberSize * 0.5f + 1.3f);

        /// <summary>How high above the floor the player's feet are (negative: sunk into it).</summary>
        float FeetAboveChamberFloor()
        {
            if (fpc == null || controller == null) return 0f;
            float sy = Mathf.Abs(fpc.transform.lossyScale.y);
            float feet = fpc.transform.position.y + (controller.center.y - controller.height * 0.5f) * sy;
            return feet - FloorTop;
        }

        /// <summary>Nothing may shift the chamber: if something has, it goes back (and says so in the Console).</summary>
        void KeepChamberInPlace()
        {
            if (chamber == null || (chamber.position - ChamberOrigin).sqrMagnitude < 0.0001f) return;
            Debug.LogWarning("[RealityEssenceQuest] The chamber had moved to " + chamber.position + "; putting it back.");
            chamber.position = ChamberOrigin;
            chamber.rotation = Quaternion.identity;
            Physics.SyncTransforms();
        }

        GameObject Cyl(string name, Vector3 at, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(chamber, false);
            go.transform.position = at;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            // A cylinder's own collider is a capsule, which balloons on a flat disc: a box that fits instead.
            Destroy(go.GetComponent<Collider>());
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 2f, 1f);
            return go;
        }

        /// <summary>Walking through a doorway: a short fade, and you're on the other side.</summary>
        IEnumerator GoInto(bool intoChamber)
        {
            if (transitionCooldown > Time.time) yield break;
            transitionCooldown = Time.time + 2f;
            doorBusy = true;
            FirstPersonController.InputBlocked = true;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f) { fade = t; yield return null; }
            fade = 1f;
            yield return new WaitForSeconds(0.3f);

            if (intoChamber)
            {
                BuildChamber();
                KeepChamberInPlace();
                EnterChamberLook(true);
                Move(ChamberEntry, Vector3.forward, FloorTop + ArriveHeight);
                InChamber = true;
                GameAudio.Silenced = true;
            }
            else
            {
                EnterChamberLook(false);
                Move(doorPoint + doorNormal * 1.2f, doorNormal);
                InChamber = false;
                GameAudio.Silenced = false;
            }
            // Still black: let physics catch up, then drop onto the floor.
            for (int i = 0; i < 4; i++) yield return new WaitForFixedUpdate();
            float fall = 0f;
            for (float t = 0f; t < 2.5f && controller != null && controller.enabled; t += Time.deltaTime)
            {
                fall += 18f * Time.deltaTime;
                controller.Move(Vector3.down * fall * Time.deltaTime);
                if (t > 0.1f && controller.isGrounded) break;
                yield return null;
            }
            if (intoChamber)
            {
                float feet = FeetAboveChamberFloor();
                Debug.Log("[RealityEssenceQuest] In the chamber: feet " + feet.ToString("0.00") + " m above its floor (floor top " + FloorTop.ToString("0.00") + ").");
                // Not standing on it (in it, under it, or stuck in the air): stand on it.
                if (feet < -0.1f || feet > 0.3f) Move(ChamberEntry, Vector3.forward, FloorTop);
            }
            if (fpc != null) fpc.Halt();
            FirstPersonController.InputBlocked = false;
            yield return new WaitForSeconds(1.4f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1f) { fade = 1f - t; yield return null; }
            fade = 0f;
            doorBusy = false;
        }

        void Move(Vector3 feet, Vector3 facing, float? floorY = null)
        {
            if (fpc == null) return;
            Physics.SyncTransforms();
            // Stand exactly on the floor: a known height (the chamber), or whatever floor is there.
            if (floorY.HasValue)
                feet.y = floorY.Value;
            else if (Physics.Raycast(feet + Vector3.up * 1.5f, Vector3.down, out var ground, 4f, ~0, QueryTriggerInteraction.Ignore) &&
                ground.collider.GetComponentInParent<FirstPersonController>() == null)
                feet = ground.point;
            else
                Debug.LogWarning("[RealityEssenceQuest] No floor found under " + feet);
            float sy = Mathf.Abs(fpc.transform.lossyScale.y);
            float lift = controller != null ? (controller.height * 0.5f - controller.center.y) * sy + controller.skinWidth + 0.1f : 1f;
            if (controller != null) controller.enabled = false;
            fpc.transform.SetPositionAndRotation(feet + Vector3.up * lift, Quaternion.LookRotation(facing));
            if (controller != null) controller.enabled = true;
            Physics.SyncTransforms();
            fpc.Halt();
            fpc.ResetLook();
        }

        /// <summary>The chamber's own darkness and sound (and the office's back when you leave).</summary>
        void EnterChamberLook(bool enter)
        {
            if (enter)
            {
                fogWas = RenderSettings.fog; fogColorWas = RenderSettings.fogColor; fogModeWas = RenderSettings.fogMode;
                fogDensityWas = RenderSettings.fogDensity; fogStartWas = RenderSettings.fogStartDistance; fogEndWas = RenderSettings.fogEndDistance;
                ambientModeWas = RenderSettings.ambientMode; ambientWas = RenderSettings.ambientLight; skyWas = RenderSettings.ambientSkyColor;
                equatorWas = RenderSettings.ambientEquatorColor; groundWas = RenderSettings.ambientGroundColor; ambientIWas = RenderSettings.ambientIntensity;
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogDensity = 0.09f;
                RenderSettings.fogColor = new Color(0.01f, 0.015f, 0.02f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.025f, 0.03f, 0.04f);
                sunsOff.Clear();
                foreach (var l in FindObjectsOfType<Light>())
                    if (l.type == LightType.Directional && l.enabled) { l.enabled = false; sunsOff.Add(l); }
                if (chamberHum != null) chamberHum.volume = 0.45f;
                if (chamberDrone != null) chamberDrone.volume = 0.22f;
            }
            else
            {
                RenderSettings.fog = fogWas; RenderSettings.fogColor = fogColorWas; RenderSettings.fogMode = fogModeWas;
                RenderSettings.fogDensity = fogDensityWas; RenderSettings.fogStartDistance = fogStartWas; RenderSettings.fogEndDistance = fogEndWas;
                RenderSettings.ambientMode = ambientModeWas; RenderSettings.ambientLight = ambientWas; RenderSettings.ambientSkyColor = skyWas;
                RenderSettings.ambientEquatorColor = equatorWas; RenderSettings.ambientGroundColor = groundWas; RenderSettings.ambientIntensity = ambientIWas;
                foreach (var l in sunsOff) if (l != null) l.enabled = true;
                sunsOff.Clear();
                if (chamberHum != null) chamberHum.volume = 0f;
                if (chamberDrone != null) chamberDrone.volume = 0f;
            }
        }

        void ChamberUpdate()
        {
            if (chamber == null) return;
            float t = Time.time;
            if (essence != null && !essenceTaken && !Cinematic)
            {
                essence.position = new Vector3(ChamberOrigin.x, EssenceY + Mathf.Sin(t * 1.3f) * 0.05f, ChamberOrigin.z);
                if (essenceLight != null) essenceLight.transform.position = essence.position;
                essenceSpin.Rotate(new Vector3(12f, 30f, 7f) * Time.deltaTime, Space.Self);
                if (essenceLight != null) essenceLight.intensity = 2.2f + 0.4f * Mathf.Sin(t * 2.1f);
            }
            for (int i = 0; i < floaters.Count; i++)
            {
                var f = floaters[i];
                if (f.t == null) continue;
                float a = (f.a + f.speed * t) * Mathf.Deg2Rad;
                f.t.position = ChamberOrigin + new Vector3(Mathf.Cos(a) * f.r, f.h + Mathf.Sin(t * 0.7f + f.a) * 0.08f, Mathf.Sin(a) * f.r);
                f.t.Rotate(f.spin * Time.deltaTime, Space.Self);
            }
            foreach (var (m, speed) in motes)
            {
                if (m == null) continue;
                m.position += Vector3.up * speed * Time.deltaTime;
                if (m.position.y > ChamberOrigin.y + 3.8f)
                    m.position = ChamberOrigin + new Vector3(Random.Range(-1.2f, 1.2f), 0.4f, Random.Range(-1.2f, 1.2f));
            }

            if (!InChamber || fpc == null) return;
            KeepChamberInPlace();
            Vector3 off = fpc.transform.position - ChamberOrigin;
            // Never in or under the floor: sunk into it, or below or around the chamber, puts you back at the doorway.
            if (!doorBusy && !Cinematic && off.y > -200f && new Vector2(off.x, off.z).magnitude < 60f &&
                (FeetAboveChamberFloor() < -0.25f || Mathf.Abs(off.x) > ChamberSize * 0.5f + 0.5f || Mathf.Abs(off.z) > ChamberSize * 0.5f + 0.5f))
            {
                Debug.LogWarning("[RealityEssenceQuest] Below the chamber floor (feet " + FeetAboveChamberFloor().ToString("0.00") + "): back to the doorway.");
                Move(ChamberEntry, Vector3.forward, FloorTop + 0.05f);
                return;
            }
            // However you ended up out of it (far away), you're out of it.
            if (!doorBusy && off.magnitude > 250f)
            {
                EnterChamberLook(false);
                InChamber = false;
                GameAudio.Silenced = false;
                return;
            }
            var cam = Cam;
            bool looking = false;
            if (!essenceTaken && !Cinematic && cam != null && !FirstPersonController.InputBlocked && !MainMenu.Showing &&
                Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, 2.6f, ~0, QueryTriggerInteraction.Ignore))
                looking = hit.collider.transform == essence;
            essencePrompt = Mathf.MoveTowards(essencePrompt, looking ? 1f : 0f, Time.deltaTime * 8f);
            if (looking && Input.GetKeyDown(GameSettings.Interact) && !Dialogue.IsOpen) StartCoroutine(TakeEssence());

            // Back out through the doorway.
            if (!doorBusy && !Cinematic && !FirstPersonController.InputBlocked)
            {
                Vector3 rel = fpc.transform.position - ChamberOrigin;
                if (rel.z < -ChamberSize * 0.5f + 0.75f && Mathf.Abs(rel.x) < 0.55f) StartCoroutine(GoInto(false));
            }
        }

        /// <summary>The camera settles on the Essence; it drifts to you and sinks into your hand.</summary>
        IEnumerator TakeEssence()
        {
            Cinematic = true;
            essenceTaken = true;
            FirstPersonController.InputBlocked = true;
            var main = Camera.main;
            var rig = FxKit.CineRig(out var cine);
            Quaternion startRot = rig.rotation;
            Vector3 eye = rig.position;

            // Look at it.
            Quaternion look = Quaternion.LookRotation(essence.position - eye);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.1f)
            {
                rig.rotation = Quaternion.Slerp(startRot, look, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            yield return new WaitForSeconds(0.4f);

            // It comes to you.
            var rise = FxKit.Source(gameObject, FxKit.Rise(), 0.7f, false);
            Vector3 from = essence.position;
            Vector3 scale = essence.localScale;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.9f)
            {
                float e = t * t * (3f - 2f * t);
                Vector3 hand = rig.position + rig.forward * 0.45f - rig.up * 0.18f + rig.right * 0.14f;
                essence.position = Vector3.Lerp(from, hand, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * 0.15f;
                essence.localScale = scale * Mathf.Lerp(1f, 0.45f, e);
                essenceSpin.Rotate(new Vector3(40f, 160f, 20f) * Time.deltaTime * (1f + 4f * e), Space.Self);
                if (essenceLight != null)
                {
                    essenceLight.transform.position = essence.position;
                    essenceLight.intensity = Mathf.Lerp(2.2f, 7f, e);
                }
                if (chamberHum != null) chamberHum.pitch = 1f + e * 0.6f;
                rig.rotation = Quaternion.Slerp(rig.rotation, Quaternion.LookRotation(essence.position - rig.position), Time.deltaTime * 4f);
                yield return null;
            }

            // Into your hand: a flash.
            Flash(new Color(0.65f, 0.95f, 1f), 0.85f);
            FxKit.OneShot(FxKit.Boom(), 0.5f, 1.4f);
            if (essenceLight != null) essenceLight.intensity = 0.6f;
            if (chamberHum != null) { chamberHum.pitch = 0.9f; chamberHum.volume = 0.2f; }
            essence.localScale = scale;
            essence.SetParent(null, true);
            yield return new WaitForSeconds(0.15f);

            // Back to your own eyes, with the Essence in your hand.
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.6f)
            {
                rig.rotation = Quaternion.Slerp(rig.rotation, startRot, t);
                yield return null;
            }
            FxKit.ReleaseCine(rig, main);
            if (Inventory.Instance != null) Inventory.Instance.ForceGive(essencePickup);
            Current = Step.EssenceTaken;
            FirstPersonController.InputBlocked = false;
            Cinematic = false;
            yield return new WaitForSeconds(0.4f);
            Dialogue.Say(new[] { "It's warm. It's... humming. Like it's alive.", "I should get back to The Interloper's computer." });
        }

        // ------------------------------------------------------------------ the Essence in your hand

        Transform glowFor;
        Light handLight;

        void HeldGlow()
        {
            var inv = Inventory.Instance;
            var view = inv != null && inv.Has(EssenceId) ? inv.HeldView : null;
            if (view != glowFor)
            {
                glowFor = view;
                handLight = null;
                if (view != null)
                {
                    handLight = new GameObject("Essence Glow").AddComponent<Light>();
                    handLight.transform.SetParent(view, false);
                    handLight.type = LightType.Point;
                    handLight.color = new Color(0.45f, 0.9f, 1f);
                    handLight.range = 1.6f;
                }
            }
            if (handLight != null)
                handLight.intensity = Mathf.MoveTowards(handLight.intensity, 0.7f + 0.15f * Mathf.Sin(Time.time * 2.4f), Time.deltaTime * 8f);
        }

        // ------------------------------------------------------------------ 6. using it at the exit door

        void ActivationUpdate()
        {
            if (Current == Step.Broken || !Holding(EssenceId)) return;
            if (FirstPersonController.InputBlocked || MainMenu.Showing || Dialogue.IsOpen || Choice.IsOpen || Cinematic) return;
            if (!Input.GetMouseButtonDown(0) || Time.time < nextClick) return;
            nextClick = Time.time + 0.7f;   // one press, one use

            if (Current != Step.Instructed)
            {
                Think("It's humming... but nothing happens. The Interloper might know what to do with it.");
                return;
            }
            var loop = FindObjectOfType<LevelLoop>();
            var door = loop != null ? loop.exitDoor : null;
            var cam = Cam;
            if (door == null || cam == null) return;
            Vector3 to = door.ClosedCenter - cam.transform.position;
            Vector3 flat = new Vector3(to.x, 0f, to.z);
            if (flat.magnitude > 4.5f) { Think("Nothing. I need to be right in front of the exit door."); return; }
            if (Vector3.Angle(cam.transform.forward, to) > 22f) { Think("Nothing. I have to look straight at the door."); return; }

            // It works.
            Activations++;
            FxKit.OneShot(FxKit.Tone(Activations - 1), 0.8f);
            FxKit.OneShot(FxKit.Boom(), 0.35f + 0.15f * Activations, 1.5f - 0.2f * Activations);
            Flash(new Color(0.6f, 0.95f, 1f), 0.25f + 0.12f * Activations);
            if (handLight != null) handLight.intensity = 6f;
            StartCoroutine(Shudder(door.transform, 0.35f + 0.15f * Activations, 1.2f * Activations));
            if (Activations == 1) Think("The door... it moved. Again.");
            if (Activations >= ActivationsNeeded)
            {
                Current = Step.Broken;
                RealityCollapse.Play(door);
            }
        }

        IEnumerator Shudder(Transform door, float seconds, float degrees)
        {
            Quaternion rest = door.localRotation;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                door.localRotation = rest * Quaternion.Euler(Random.Range(-1f, 1f) * degrees * 0.3f, Random.Range(-1f, 1f) * degrees, 0f);
                yield return null;
            }
            door.localRotation = rest;
        }

        // ------------------------------------------------------------------ on screen

        void OnGUI()
        {
            if (MainMenu.AtStart) return;
            float s = Screen.height / 720f;
            var full = new Rect(0, 0, Screen.width, Screen.height);
            if (Event.current.type != EventType.Repaint) return;
            GUI.depth = 5;

            if (Time.time < flashUntil)
            {
                float a = flashStrength * (flashUntil - Time.time) / 0.6f;
                GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(flashColor.r, flashColor.g, flashColor.b, a), 0f, 0f);
            }
            if (fade > 0.001f) GUI.DrawTexture(full, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, fade), 0f, 0f);

            if (hintStyle == null)
            {
                var font = Resources.Load<Font>("Fonts/MAIN FONT");
                hintStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true, font = font };
                promptStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold, font = font };
            }

            Prompt(doorPrompt, "Hidden door", s);
            Prompt(essencePrompt, "Reality Essence", s);
        }

        void Prompt(float pop, string label, float s)
        {
            if (pop <= 0.01f) return;
            var prev = GUI.color;
            float u = Screen.height;
            float size = u * 0.06f * (0.8f + 0.2f * pop);
            var pr = new Rect(Screen.width * 0.5f - size * 0.5f, Screen.height * 0.5f + u * 0.035f, size, size);
            GUI.color = new Color(1f, 1f, 1f, pop);
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");
            GameSettings.DrawKeyPrompt(pr, keyIcon);
            GUI.color = prev;
            promptStyle.fontSize = Mathf.RoundToInt(u * 0.022f);
            GameSettings.Paint(promptStyle, new Color(1f, 1f, 1f, pop * 0.9f));
            GUI.Label(new Rect(0f, pr.yMax + u * 0.005f, Screen.width, u * 0.04f), label, promptStyle);
        }
    }
}
