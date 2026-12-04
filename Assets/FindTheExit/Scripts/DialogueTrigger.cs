using UnityEngine;

namespace FindTheExit
{
    [RequireComponent(typeof(Collider))]
    public class DialogueTrigger : MonoBehaviour
    {
        public string speaker = "YOU";
        public bool entitySpeaks = false;
        [TextArea] public string[] lines = { "Hello?" };
        public bool onlyOnce = true;
        [Tooltip("Only works from this loop on (1 = the first time through).")]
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

            if (entitySpeaks)
                Dialogue.EntitySay(lines);
            else
                Dialogue.Say(lines, speaker);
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
