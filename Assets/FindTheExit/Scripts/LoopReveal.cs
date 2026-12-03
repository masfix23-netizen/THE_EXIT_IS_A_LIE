using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Swaps two sets of objects depending on the loop: "Before" is shown until loop <see cref="firstLoop"/>,
    /// "From" is shown from that loop on. Used to keep a wall solid until a door appears in it.
    /// In the automatic "next loop" copy it shows the next loop's state, so the loop jump stays seamless.
    /// Put it on an object that is always active (not on one of the objects it switches).
    /// </summary>
    public class LoopReveal : MonoBehaviour
    {
        [Tooltip("The loop (1 = the first time through) from which the \"From\" objects appear.")]
        public int firstLoop = 3;
        [Tooltip("Shown before that loop (e.g. the solid wall).")]
        public GameObject[] before = new GameObject[0];
        [Tooltip("Shown from that loop on (e.g. the cut wall pieces and the door).")]
        public GameObject[] from = new GameObject[0];

        bool isCopy;

        public bool Revealed => LevelLoop.LoopNumber + (isCopy ? 1 : 0) >= firstLoop;

        void Awake()
        {
            isCopy = GetComponentInParent<LevelLoopCopy>() != null;
            Apply();
        }

        void OnEnable() => LevelLoop.Looped += OnLooped;
        void OnDisable() => LevelLoop.Looped -= OnLooped;
        void Start() => Apply();   // LevelLoop resets the loop count in its Awake, which may run after ours
        void OnLooped(int count) => Apply();

        public void Apply()
        {
            bool r = Revealed;
            if (before != null) foreach (var g in before) if (g != null && g.activeSelf == r) g.SetActive(!r);
            if (from != null) foreach (var g in from) if (g != null && g.activeSelf != r) g.SetActive(r);
        }
    }
}
