using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>The conference room projector: press E to switch it on.</summary>
    public class ConferenceProjector : Interactable
    {
        protected override bool SupervisorNotices => false;

        protected override void Use()
        {
            var task = ConferencePrepTask.Instance;
            if (task == null || !task.Active) { Dialogue.Say(task != null && task.ProjectorOn ? "It's humming away." : "A projector. Nothing to show."); return; }
            if (task.ProjectorOn) { Dialogue.Say("It's already on."); return; }
            GameAudio.Switch(transform.position);
            Dialogue.Say("*click* ...The fan whirs up and the slide appears on the whiteboard.");
            task.TurnOnProjector();
        }
    }
}
