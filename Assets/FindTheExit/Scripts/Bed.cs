using UnityEngine;

namespace FindTheExit
{
    /// <summary>Your bed at home: press E to go to sleep (which starts the game proper).</summary>
    public class Bed : Interactable
    {
        public string notTiredLine = "I'm not tired anymore.";

        protected override void Use()
        {
            if (Apartment.Active && Apartment.Instance != null) Apartment.Instance.Sleep(transform);
            else Dialogue.Say(notTiredLine);
        }
    }
}
