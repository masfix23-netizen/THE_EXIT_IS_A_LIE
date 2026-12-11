using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>A coffee stain or a bit of rubbish in the conference room: press E to clean it up.</summary>
    public class ConferenceMess : Interactable
    {
        public string cleanedLine = "Cleaned that up.";

        protected override bool SupervisorNotices => false;

        protected override void Use()
        {
            gameObject.SetActive(false);
            Dialogue.Say(cleanedLine);
            if (ConferencePrepTask.Instance != null) ConferencePrepTask.Instance.Changed();
        }
    }
}
