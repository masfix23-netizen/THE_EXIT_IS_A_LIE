using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// A card reader (or any lock) on the wall beside a door: press E while holding the right item.
    /// The door swings open by itself once nothing else is keeping it shut.
    /// </summary>
    public class LockScanner : Interactable
    {
        public DoorLock lockToOpen;
        public string needMessage = "It's a card reader. I need a keycard.";
        public string alreadyMessage = "The light is green.";

        protected override void Use()
        {
            if (lockToOpen == null) return;
            if (lockToOpen.IsOpen)
            {
                Inventory.ShowMessage(alreadyMessage);
                return;
            }
            if (!lockToOpen.TryUnlock())
            {
                Inventory.ShowMessage(needMessage);
                return;
            }
            var door = lockToOpen.door;
            GameAudio.Door(door != null ? door.transform : transform, GameAudio.DoorSound.Unlock);
            if (door != null && !door.IsLocked)
            {
                Inventory.ShowMessage(lockToOpen.unlockMessage);
                door.Open();
            }
            else if (door != null)
                Inventory.ShowMessage(lockToOpen.unlockMessage + " " + door.StillNeeds());
        }
    }
}
