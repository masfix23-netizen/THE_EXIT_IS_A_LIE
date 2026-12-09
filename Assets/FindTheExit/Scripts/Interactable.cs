using UnityEngine;

namespace FindTheExit
{
    public abstract class Interactable : MonoBehaviour
    {
        public float reach = 2.3f;

        static Texture2D keyIcon;
        bool lookedAt = false;
        bool isCopy = false;

        /// <summary>True for the twin of this object in the "next loop" copy (which is never interactive).</summary>
        protected bool IsCopy => isCopy;

        protected abstract void Use();

        void Awake()
        {
            isCopy = GetComponentInParent<LevelLoopCopy>() != null;
        }

        protected virtual void Update()
        {
            lookedAt = false;
            if (isCopy || FirstPersonController.InputBlocked) return;

            lookedAt = IsLookedAt();
            if (lookedAt && Input.GetKeyDown(KeyCode.E) && !Dialogue.IsOpen)
                Use();
        }

        bool IsLookedAt()
        {
            Camera cam = Camera.main;
            if (cam == null) return false;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, reach, ~0, QueryTriggerInteraction.Ignore))
                return hit.collider.transform.IsChildOf(transform);
            return false;
        }

        protected virtual void OnGUI()
        {
            if (!lookedAt || Event.current.type != EventType.Repaint) return;
            if (keyIcon == null) keyIcon = Resources.Load<Texture2D>("UI/KeyE");

            float size = Screen.height * 0.06f;
            GUI.DrawTexture(new Rect(Screen.width / 2 - size / 2, Screen.height * 0.535f, size, size), keyIcon, ScaleMode.ScaleToFit);
        }
    }
}
