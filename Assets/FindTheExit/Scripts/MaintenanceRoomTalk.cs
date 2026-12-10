using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The Supervisor comments when you first walk into the maintenance room, and again when you pick up
    /// something from one of its side rooms (the toilet or the storage room).
    /// Added to the maintenance room automatically when the game starts.
    /// </summary>
    public class MaintenanceRoomTalk : MonoBehaviour
    {
        [TextArea] public string[] enterLines =
        {
            "Ah... so you've found the maintenance room... how wonderful.",
            "I was hoping we could stay in those offices and have you do some of your paperwork.",
            "But if you prefer the cold, dingy stone floors and walls of this place, then go ahead.",
            "Not like there's anything in there..."
        };

        [TextArea] public string[] foundLines =
        {
            "Oh... you've found... whatever that is...",
            "Maybe put it back. Who knows where it's been, or what it could do..."
        };

        readonly List<Bounds> room = new List<Bounds>();       // the main room and its side rooms
        readonly List<Bounds> sideRooms = new List<Bounds>();
        readonly List<Pickup> sideRoomThings = new List<Pickup>();
        bool entered, found, enterPending, foundPending;
        Transform player;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoAdd()
        {
            // Your own room if you've made one, otherwise the built one.
            Transform best = null;
            foreach (var t in FindObjectsOfType<Transform>())
            {
                if (t.GetComponentInParent<LevelLoopCopy>() != null) continue;
                if (t.name == "My Maintenance Room") { best = t; break; }
                if (t.name == "Secret Maintenance Room") best = t;
            }
            if (best != null && best.GetComponent<MaintenanceRoomTalk>() == null) best.gameObject.AddComponent<MaintenanceRoomTalk>();
        }

        void Start()
        {
            var fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null) player = fpc.transform;

            // The room is wherever its floors are (from the floor up to the ceiling).
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                string n = r.name;
                bool side = n.StartsWith("Room_Storage_Floor") || n.StartsWith("Room_Toilet_Floor");
                if (!side && !n.StartsWith("Room_Floor")) continue;
                var b = r.bounds;
                b.SetMinMax(b.min - Vector3.up * 0.5f, new Vector3(b.max.x, b.max.y + 3f, b.max.z));
                room.Add(b);
                if (side) sideRooms.Add(b);
            }

            // Anything you could pick up in a side room.
            foreach (var p in FindObjectsOfType<Pickup>())
            {
                // By its visible model, not its pivot (some models sit far from their pivot).
                var rs = p.GetComponentsInChildren<Renderer>();
                Vector3 at = rs.Length > 0 ? rs[0].bounds.center : p.transform.position;
                if (!p.IsCopy && Inside(sideRooms, at)) sideRoomThings.Add(p);
            }
        }

        void Update()
        {
            if (player == null) return;

            if (!entered && Inside(room, player.position)) { entered = true; enterPending = true; }

            if (!found)
                foreach (var p in sideRoomThings)
                    if (Inventory.IsTaken(p.Id)) { found = true; foundPending = true; break; }

            // Wait for the dialogue box to be free, so he doesn't talk over himself.
            if (Dialogue.IsOpen) return;
            if (enterPending) { enterPending = false; Dialogue.TriggerSay(enterLines, "", true); }
            else if (foundPending) { foundPending = false; Dialogue.TriggerSay(foundLines, "", true); }
        }

        static bool Inside(List<Bounds> boxes, Vector3 point)
        {
            foreach (var b in boxes) if (b.Contains(point)) return true;
            return false;
        }
    }
}
