using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The office printer for the Supervisor's printing job. Hold the printer paper and press E to load it,
    /// then press E to print each page. A page slides out each time (with a whirr made in code).
    /// </summary>
    public class Printer : Interactable
    {
        public const string PaperId = "printer_paper";
        [Tooltip("A sheet of paper inside the printer (hidden). Copies of it slide out when you print.")]
        public Transform pageTemplate;
        [Tooltip("How far a page slides out (in the printer's own space).")]
        public Vector3 pageTravel = new Vector3(0f, 0f, 0.3f);
        public int pagesWanted = 3;

        public static bool HasPaper { get; private set; }
        public static int Printed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { HasPaper = false; Printed = 0; }

        AudioSource source;
        static AudioClip whirr;
        float PrintSeconds => whirr != null ? Mathf.Clamp(whirr.length, 1.4f, 3f) : 1.4f;
        bool busy;

        protected override bool SupervisorNotices => false;   // the printing job has its own reactions

        void Start()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 1f;
            source.maxDistance = 12f;
            GameAudio.Route(source, GameAudio.Channel.SFX);
            // Your "Printer operating" recording (from GameAudio), or a whirr made in code if there isn't one.
            if (GameAudio.I != null && GameAudio.I.printer != null) whirr = GameAudio.I.printer;
            else if (whirr == null) whirr = MakeWhirr();
        }

        protected override void Use()
        {
            var task = PrintAndPhoneTask.Instance;
            if (task == null || !task.WantsPrinting)
            {
                Dialogue.Say(Printed >= pagesWanted ? "It's done its job for today." : "A printer. Nothing to print.");
                return;
            }
            if (busy) return;
            if (!HasPaper)
            {
                if (Inventory.Instance != null && Inventory.Instance.Has(PaperId))
                {
                    Inventory.Instance.Consume(PaperId);
                    HasPaper = true;
                    Dialogue.Say("There. Paper's in. Now to print his document.");
                }
                else Dialogue.Say("It's out of paper. I need to find some and bring it here.");
                return;
            }
            StartCoroutine(PrintPage());
        }

        IEnumerator PrintPage()
        {
            busy = true;
            // The printer runs while the page comes out, then stops (with a quick fade).
            source.clip = whirr;
            source.volume = 1f;
            source.time = 0f;
            source.Play();
            if (pageTemplate != null)
            {
                var page = Instantiate(pageTemplate, pageTemplate.parent);
                page.gameObject.SetActive(true);
                Vector3 from = pageTemplate.localPosition + Vector3.up * (Printed * 0.003f);
                for (float t = 0f; t < 1f; t += Time.deltaTime / PrintSeconds)
                {
                    page.localPosition = from + pageTravel * Mathf.SmoothStep(0f, 1f, t);
                    yield return null;
                }
                page.localPosition = from + pageTravel;
            }
            else yield return new WaitForSeconds(PrintSeconds);
            for (float v = 1f; v > 0f; v -= Time.deltaTime / 0.3f) { source.volume = v; yield return null; }
            source.Stop();

            Printed++;
            busy = false;
            Dialogue.Say("*whirr* Page " + Printed + " of " + pagesWanted + ".");
            if (Printed >= pagesWanted && PrintAndPhoneTask.Instance != null) PrintAndPhoneTask.Instance.PrintingDone();
        }

        /// <summary>A rattly motor noise with a feed "chunk" at the start.</summary>
        static AudioClip MakeWhirr()
        {
            const int rate = 22050;
            int n = (int)(rate * 1.4f);
            var data = new float[n];
            var rnd = new System.Random(3);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = Mathf.Clamp01(t * 12f) * Mathf.Clamp01((1.4f - t) * 6f);
                float motor = Mathf.Sin(2f * Mathf.PI * 140f * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 280f * t + Mathf.Sin(t * 40f)) * 0.2f;
                float noise = ((float)rnd.NextDouble() * 2f - 1f) * 0.25f;
                float chunk = t < 0.08f ? ((float)rnd.NextDouble() * 2f - 1f) * 0.6f : 0f;
                data[i] = (motor + noise) * env * 0.35f + chunk;
            }
            var clip = AudioClip.Create("Printer", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
