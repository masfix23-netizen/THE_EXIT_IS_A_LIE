using UnityEngine;

namespace FindTheExit
{
    public class Note : Interactable
    {
        [TextArea] public string[] lines = { "It's a note." };

        protected override void Use()
        {
            Dialogue.Say(lines);
        }
    }
}
