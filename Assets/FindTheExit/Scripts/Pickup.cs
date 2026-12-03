using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Something the player can pick up with E (it goes into the <see cref="Inventory"/>). Needs a collider
    /// on it or a child; a trigger collider is fine (and stops the player bumping into small things).
    /// Once taken, it disappears from both the real level and the "next loop" copy.
    /// </summary>
    public class Pickup : MonoBehaviour
    {
        [Tooltip("What kind of item this is. Doors ask for items by this id (e.g. \"old_key\").")]
        public string itemId = "item";
        public string displayName = "Item";
        [Tooltip("Identifies this particular object, so its twin in the loop copy hides too. Defaults to the item id.")]
        public string uniqueId;
        [Tooltip("Rotation of the model in the inventory slot.")]
        public Vector3 previewEuler = new Vector3(-20f, 0f, 0f);
        [Tooltip("Bigger = fills more of the slot.")]
        public float previewZoom = 1f;

        /// <summary>Set once the player has dropped it somewhere: from then on it lives wherever it was dropped.</summary>
        [HideInInspector] public bool dropped;

        public bool IsCopy { get; private set; }
        public string Id => string.IsNullOrEmpty(uniqueId) ? itemId : uniqueId;

        void Awake() => IsCopy = GetComponentInParent<LevelLoopCopy>() != null;

        void Update()
        {
            if (!dropped && Inventory.IsTaken(Id)) gameObject.SetActive(false);
        }
    }
}
