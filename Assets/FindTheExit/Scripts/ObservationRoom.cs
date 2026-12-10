using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The observation room: security cameras around the building show on the monitors, the red light pulses,
    /// and the old terminal keeps an eye on you.
    /// The cameras take turns (one picture per frame), and only while you're near, so it stays cheap.
    /// </summary>
    public class ObservationRoom : MonoBehaviour
    {
        [Tooltip("The security cameras. Each draws into its own render texture, shown on a monitor.")]
        public Camera[] feeds = new Camera[0];
        [Tooltip("The monitors only update while you're inside the room (or this close to it).")]
        public float margin = 3f;

        [Header("Red light")]
        public Light alarm;
        public Renderer alarmBulb;
        public float pulseSpeed = 1.4f;

        [Header("Terminal")]
        public TextMesh terminal;

        Transform player;
        bool isCopy;
        Bounds area;   // the room's floor, a few metres high
        int next;
        float terminalTimer;
        MaterialPropertyBlock bulbBlock;

        void Start()
        {
            isCopy = GetComponentInParent<LevelLoopCopy>() != null;
            var fpc = FindObjectOfType<FirstPersonController>();
            if (fpc != null) player = fpc.transform;
            foreach (var c in feeds) if (c != null) c.enabled = false;
            area = new Bounds(transform.position, Vector3.zero);
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r.name.StartsWith("Room_Floor")) { if (area.size == Vector3.zero) area = r.bounds; else area.Encapsulate(r.bounds); }
            area.Expand(new Vector3(margin * 2f, 6f, margin * 2f));
            bulbBlock = new MaterialPropertyBlock();
        }

        void Update()
        {
            Pulse();
            WriteTerminal();
            if (!isCopy) NextFeed();
        }

        // One camera per frame takes a picture; the rest stay off.
        void NextFeed()
        {
            foreach (var c in feeds) if (c != null) c.enabled = false;
            if (feeds.Length == 0 || player == null) return;
            if (!area.Contains(player.position)) return;
            next = (next + 1) % feeds.Length;
            if (feeds[next] != null) feeds[next].enabled = true;
        }

        void Pulse()
        {
            float p = 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed * Mathf.PI);
            p *= p;
            if (alarm != null) alarm.intensity = Mathf.Lerp(0.15f, 2.2f, p);
            if (alarmBulb != null)
            {
                alarmBulb.GetPropertyBlock(bulbBlock);
                bulbBlock.SetColor("_EmissionColor", new Color(1f, 0.05f, 0.03f) * Mathf.Lerp(0.4f, 4f, p));
                alarmBulb.SetPropertyBlock(bulbBlock);
            }
        }

        void WriteTerminal()
        {
            if (terminal == null || (terminalTimer -= Time.deltaTime) > 0f) return;
            terminalTimer = 0.5f;
            bool cursor = Mathf.FloorToInt(Time.time * 2f) % 2 == 0;
            terminal.text =
                "> WATCHING EMPLOYEE\n" +
                "  STATUS : NOT WORKING\n" +
                "  LOOP   : " + LevelLoop.LoopNumber.ToString("00") + "\n" +
                "  EXIT   : NOT FOUND\n" +
                "> " + (cursor ? "_" : " ");
        }
    }
}
