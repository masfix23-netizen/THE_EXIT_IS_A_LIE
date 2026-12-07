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
            Dialogue.Say(new string[] { "*CLUNK*", "That sounded like a door unlocking... somewhere far away." });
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
