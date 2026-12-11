namespace FindTheExit
{
    /// <summary>A security monitor in the observation room: using it gives a burst of CCTV static (added by GameAudio).</summary>
    public class CctvMonitor : Interactable
    {
        float until;

        protected override void Use()
        {
            if (UnityEngine.Time.time < until) return;   // not again while it's still hissing
            until = UnityEngine.Time.time + 1.2f;
            GameAudio.Static(transform.position, 1.2f, 0.55f);
        }
    }
}
