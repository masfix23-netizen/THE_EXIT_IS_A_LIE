using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Makes the level repeat forever, seamlessly.
    ///
    /// Your level has an EXIT door at the end and an entrance doorway (with a closed door in it) at the start.
    /// An automatic copy of the level ("next loop") is placed so that its entrance lines up with your exit
    /// (Find The Exit menu → Refresh Loop Copy; it also refreshes on Play and on Save).
    /// Walk through the exit into the copy's office; as soon as the exit door has swung shut behind you,
    /// you're moved back by exactly one level, to the same spot in the real level. Nothing visibly changes.
    /// </summary>
    public class LevelLoop : MonoBehaviour
    {
        public Transform player;
        [Tooltip("Root of the level you design. The loop copy is made from this.")]
        public Transform level;
        [Tooltip("The EXIT door at the end of the level.")]
        public ExitDoor exitDoor;
        [Tooltip("Hinge of the closed door in the doorway you enter by. The copy is lined up so its entrance sits where the exit door is.")]
        public Transform entrance;
        [Tooltip("Only loop if the player is within this distance of the exit door.")]
        public float range = 12f;
        [Tooltip("On the first loop the doorway behind you at the start is plain wall (you haven't come through it yet). " +
                 "From the second loop on, the door you just came through is there.")]
        public bool wallOffEntranceOnFirstLoop = true;
        [Tooltip("The wall piece that fills the entrance doorway on the first loop. Made automatically by the editor " +
                 "(Find The Exit > Refresh Loop Copy, or on Play); kept switched off in the editor.")]
        public GameObject firstLoopWall;

        /// <summary>How many times the player has gone round.</summary>
        public static int LoopCount { get; private set; }

        /// <summary>Which loop the player is on, counting from 1 (1 = the first time through).</summary>
        public static int LoopNumber => LoopCount + 1;

        /// <summary>Raised after every loop with the new loop count (handy for changing things each time round).</summary>
        public static event System.Action<int> Looped;

        CharacterController controller;
        Vector3 offset;    // from the real level to the copy
        Vector3 outward;   // direction through the exit door, away from the level
        bool ready;
        GameObject entranceWall;   // fills the entrance doorway on the first loop (made at runtime, never in the loop copy)

        void Awake() => LoopCount = 0;

        void Start()
        {
            if (player == null)
            {
                var fpc = FindObjectOfType<FirstPersonController>();
                if (fpc != null) player = fpc.transform;
            }
            if (player == null || exitDoor == null || entrance == null)
            {
                Debug.LogWarning("[Find The Exit] LevelLoop isn't set up (needs Player, Exit Door and Entrance). " +
                                 "Use the menu: Find The Exit > Set Up Loop.");
                enabled = false;
                return;
            }

            controller = player.GetComponent<CharacterController>();
            offset = exitDoor.transform.position - entrance.position;
            Vector3 fwd = exitDoor.ClosedForward;
            outward = Vector3.Dot(player.position - exitDoor.ClosedCenter, fwd) < 0f ? fwd : -fwd;
            ready = true;

            if (wallOffEntranceOnFirstLoop)
                entranceWall = firstLoopWall != null ? firstLoopWall : BuildEntranceWall(entrance, level);
            else if (firstLoopWall != null)
                firstLoopWall.SetActive(false);
            UpdateEntrance();
        }

        /// <summary>
        /// First loop: wall where the entrance door is, and no exit-sign glow from "the previous loop" behind it
        /// (you haven't been round yet). Later loops: the door and the glow are back.
        /// </summary>
        void UpdateEntrance()
        {
            bool first = LoopCount == 0;
            if (behindEntranceLights == null)
                behindEntranceLights = FindObjectsOfType<Light>(true).Where(l => l.name.EndsWith("(behind entrance)")).ToArray();
            foreach (var l in behindEntranceLights) if (l != null) l.enabled = !first;

            if (entranceWall == null) return;
            entranceWall.SetActive(first);
            entrance.gameObject.SetActive(!first);
        }

        Light[] behindEntranceLights;   // the copy's spill lights that recreate the previous loop's exit sign glow

        /// <summary>
        /// Makes a piece of wall that exactly fills the entrance doorway, continuing the texture of the wall
        /// around it. Found from the walls next to the closed entrance door, so it follows the level if it's moved.
        /// Built by the editor (in Play mode, static batching has already merged the wall meshes, so building it
        /// then only works for walls that aren't static).
        /// </summary>
        public static GameObject BuildEntranceWall(Transform entrance, Transform level)
        {
            if (entrance == null) return null;
            var panel = entrance.GetComponentInChildren<Renderer>(true);
            if (panel == null) return null;
            Bounds door = panel.bounds;

            // Box walls touching the doorway (beside it and above it).
            var walls = new List<MeshFilter>();
            var probe = door;
            probe.Expand(new Vector3(0.6f, 0.4f, 0.6f));
            var root = level != null ? level : entrance.parent;
            if (root == null) return null;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.transform.IsChildOf(entrance) || mf.sharedMesh == null || mf.sharedMesh.vertexCount != 24) continue;
                if (mf.name.StartsWith("Entrance wall (first loop only)")) continue;
                if (mf.GetComponent<MeshRenderer>() == null || mf.GetComponent<BoxCollider>() == null) continue;
                var b = mf.GetComponent<MeshRenderer>().bounds;
                if (b.Intersects(probe)) walls.Add(mf);
            }
            if (walls.Count == 0) return null;

            // Does the wall run along X (door facing Z) or along Z?
            bool alongX = door.size.x >= door.size.z;
            int a = alongX ? 0 : 2, t = alongX ? 2 : 0;
            float c = door.center[a];
            float lo = door.min[a], hi = door.max[a], top = door.max.y;
            float lowLimit = float.MinValue, highLimit = float.MaxValue, topLimit = float.MaxValue;
            float near = float.MaxValue, far = float.MinValue;
            MeshFilter biggest = null;
            float biggestArea = 0f;
            foreach (var mf in walls)
            {
                var b = mf.GetComponent<MeshRenderer>().bounds;
                if (b.size[t] > 0.6f) continue;                      // runs the other way: not part of this wall
                if (b.min.y > 1.2f)
                {
                    if (b.min[a] < c && b.max[a] > c) topLimit = Mathf.Min(topLimit, b.min.y); // piece above the doorway
                    continue;
                }
                if (b.size.y < 1.5f) continue;
                if (b.center[a] < c) lowLimit = Mathf.Max(lowLimit, b.max[a]);
                else highLimit = Mathf.Min(highLimit, b.min[a]);
                near = Mathf.Min(near, b.min[t]);
                far = Mathf.Max(far, b.max[t]);
                float area = b.size[a] * b.size.y;
                if (area > biggestArea) { biggestArea = area; biggest = mf; }
            }
            if (biggest == null) return null;
            if (lowLimit > float.MinValue && lowLimit < c) lo = lowLimit;
            if (highLimit < float.MaxValue && highLimit > c) hi = highLimit;
            if (topLimit < float.MaxValue) top = topLimit;
            // Use the thickness of the main wall piece so its faces line up with the wall.
            var mb = biggest.GetComponent<MeshRenderer>().bounds;
            near = mb.min[t]; far = mb.max[t];

            var min = new Vector3(); var max = new Vector3();
            min[a] = lo; max[a] = hi;
            min.y = Mathf.Min(0f, door.min.y); max.y = top;
            min[t] = near; max[t] = far;
            var go = WallMesh.BoxFromNeighbour(biggest, "Entrance wall (first loop only)", min, max);
            return go;
        }

        void LateUpdate()
        {
            if (!ready || !exitDoor.IsClosed) return;

            Vector3 toPlayer = player.position - exitDoor.ClosedCenter;
            if (Mathf.Abs(toPlayer.y) > 6f) return;   // somewhere else entirely (far below the level)
            toPlayer.y = 0f;
            if (Vector3.Dot(toPlayer, outward) > 0.15f && toPlayer.magnitude < range)
            {
                if (controller != null) controller.enabled = false;
                player.position -= offset;
                if (controller != null) controller.enabled = true;
                Physics.SyncTransforms();

                LoopCount++;
                UpdateEntrance();
                Looped?.Invoke(LoopCount);
            }
        }
    }
}
