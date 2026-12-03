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

        /// <summary>How many times the player has gone round.</summary>
        public static int LoopCount { get; private set; }

        /// <summary>Raised after every loop with the new loop count (handy for changing things each time round).</summary>
        public static event System.Action<int> Looped;

        CharacterController controller;
        Vector3 offset;    // from the real level to the copy
        Vector3 outward;   // direction through the exit door, away from the level
        bool ready;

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
        }

        void LateUpdate()
        {
            if (!ready || !exitDoor.IsClosed) return;

            Vector3 toPlayer = player.position - exitDoor.ClosedCenter;
            toPlayer.y = 0f;
            if (Vector3.Dot(toPlayer, outward) > 0.15f && toPlayer.magnitude < range)
            {
                if (controller != null) controller.enabled = false;
                player.position -= offset;
                if (controller != null) controller.enabled = true;
                Physics.SyncTransforms();

                LoopCount++;
                Looped?.Invoke(LoopCount);
            }
        }
    }
}
