using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The office's main trash bin. Look at it while holding trash and press E to throw the trash away.
    /// </summary>
    public class TrashBin : Interactable
    {
        protected override void Use()
        {
            if (Inventory.Instance != null && Inventory.Instance.Consume(TrashTask.TrashId))
            {
                if (TrashTask.Instance != null) TrashTask.Instance.TrashBinned();
            }
            else
            {
                Dialogue.TriggerSay(new[] { "It's the main trash bin." }, "YOU", false);
            }
        }
    }
}
