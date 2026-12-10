using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// One lock on a door: a keyhole, a padlock or a card reader. The door stays shut until all of its locks
    /// are open (plus its keypad, if it has one). Press E on the door while holding the right item to open a
    /// lock; a card reader on the wall can also be used directly (see <see cref="LockScanner"/>).
    /// Put it on any object near the door and point <see cref="door"/> at the door.
    /// </summary>
    public class DoorLock : MonoBehaviour
    {
        public ExitDoor door;
        [Tooltip("Item id that opens it (see Pickup).")]
        public string requiredItem = "keycard";
        [Tooltip("How it's described when it's still locked, e.g. \"the silver key\".")]
        public string itemName = "a key";
        [Tooltip("Keep the item after using it (a keycard is only scanned). Keys stay in their lock.")]
        public bool keepItem = false;
        public string unlockMessage = "It unlocks.";
        [Tooltip("Names this lock, so its twin in the loop copy opens too. Defaults to the item id.")]
        public string lockId;

        [Header("Looks")]
        [Tooltip("Hidden once it's open (e.g. the padlock).")]
        public GameObject[] hideWhenOpen = new GameObject[0];
        [Tooltip("Red while locked, green once open.")]
        public Renderer statusLight;

        static readonly HashSet<string> opened = new HashSet<string>();
        public static readonly List<DoorLock> All = new List<DoorLock>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => opened.Clear();

        bool isCopy, shown, shownOpen;
        MaterialPropertyBlock block;

        public bool IsOpen => opened.Contains(Id);
        string Id => string.IsNullOrEmpty(lockId) ? requiredItem : lockId;

        void Awake() => isCopy = GetComponentInParent<LevelLoopCopy>() != null;
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Update()
        {
            bool open = IsOpen;
            if (shown && open == shownOpen) return;
            shown = true;
            shownOpen = open;
            foreach (var g in hideWhenOpen) if (g != null) g.SetActive(!open);
            if (statusLight != null)
            {
                if (block == null) block = new MaterialPropertyBlock();
                Color c = open ? new Color(0.1f, 1f, 0.25f) : new Color(1f, 0.08f, 0.05f);
                statusLight.GetPropertyBlock(block);
                block.SetColor("_BaseColor", c);
                block.SetColor("_EmissionColor", c * 2f);
                statusLight.SetPropertyBlock(block);
            }
        }

        /// <summary>Opens this lock if you're holding the right item. Says what happened.</summary>
        public bool TryUnlock()
        {
            if (IsOpen || Inventory.Instance == null || !Inventory.Instance.Has(requiredItem)) return false;
            if (!keepItem) Inventory.Instance.Consume(requiredItem);
            opened.Add(Id);
            return true;
        }

        // ------------------------------------------------------------------ for the door

        /// <summary>Is any lock on this door still shut?</summary>
        public static bool AnyLocked(ExitDoor d)
        {
            foreach (var l in All)
                if (l.door == d && !l.isCopy && !l.IsOpen) return true;
            return false;
        }

        public static bool HasLocks(ExitDoor d)
        {
            foreach (var l in All)
                if (l.door == d && !l.isCopy) return true;
            return false;
        }

        /// <summary>Tries what you're holding on every lock of the door. Returns the unlock message, or null.</summary>
        public static string TryAll(ExitDoor d)
        {
            foreach (var l in All.ToArray())
                if (l.door == d && !l.isCopy && l.TryUnlock()) return l.unlockMessage;
            return null;
        }

        /// <summary>What the door still needs, e.g. "the keycard, the gold key".</summary>
        public static List<string> Missing(ExitDoor d)
        {
            var list = new List<string>();
            foreach (var l in All)
                if (l.door == d && !l.isCopy && !l.IsOpen && !list.Contains(l.itemName)) list.Add(l.itemName);
            return list;
        }
    }
}
