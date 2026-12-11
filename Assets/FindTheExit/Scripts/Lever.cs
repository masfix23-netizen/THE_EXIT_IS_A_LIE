using UnityEngine;

namespace FindTheExit
{
    public class Lever : Interactable
    {
        public Transform handle;
        public float upAngle = -40f;
        public float downAngle = 40f;

        public static bool IsPulled = false;

        float angle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IsPulled = false;
        }

        void Start()
        {
            angle = IsPulled ? downAngle : upAngle;
        }

        protected override void Use()
        {
            if (IsPulled)
            {
                Dialogue.Say("It's stuck down now.");
                return;
            }

            IsPulled = true;
            GameAudio.Switch(transform.position);
            // The door it opens unlocks "somewhere far away" (so you barely hear it, if at all).
            foreach (var d in FindObjectsOfType<ExitDoor>())
                if (d.lockedUntilLever && !GameAudio.InCopy(d)) GameAudio.PlayAt(GameAudio.I != null ? GameAudio.I.doorUnlock : null, d.transform.position, 0.9f, GameAudio.Channel.SFX, 3f, 45f);
            Dialogue.Say(new string[] { "That sounded like a door unlocking... somewhere far away." });
        }

        protected override void Update()
        {
            base.Update();

            float target = IsPulled ? downAngle : upAngle;
            angle = Mathf.MoveTowards(angle, target, 240f * Time.deltaTime);
            if (handle != null) handle.localRotation = Quaternion.Euler(angle, 0f, 0f);
        }
    }
}
