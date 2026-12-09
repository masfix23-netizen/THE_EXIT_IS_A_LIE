using UnityEngine;

namespace FindTheExit
{
    [RequireComponent(typeof(Collider))]
    public class DialogueTrigger : MonoBehaviour
    {
        public string speaker = "YOU";
        public bool entitySpeaks = false;
        [TextArea] public string[] lines = { "Is that an exit?" };
        public bool onlyOnce = true;
        [Tooltip("Must have a trigger")]
        public int fromLoop = 1;

        bool used = false;

        
        void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (used) return;
            if (other.GetComponent<FirstPersonController>() == null) return;   
            if (GetComponentInParent<LevelLoopCopy>() != null) return;          
            if (LevelLoop.LoopNumber < fromLoop) return;

            Dialogue.TriggerSay(lines, speaker, entitySpeaks);
            if (onlyOnce) used = true;
        }

        
        void OnDrawGizmos()
        {
            Collider col = GetComponent<Collider>();
            if (col == null) return;
            Gizmos.color = new Color(1f, 0.8f, 0f, 0.25f);
            Gizmos.DrawCube(col.bounds.center, col.bounds.size);
        }
    }
}
