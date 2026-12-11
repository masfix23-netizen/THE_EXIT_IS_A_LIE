using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>A conference room chair that's been pushed about: press E to tuck it back in.</summary>
    public class ConferenceChair : Interactable
    {
        Vector3 homePos;
        Quaternion homeRot;
        public bool Tidy { get; private set; } = true;

        protected override bool SupervisorNotices => false;

        public void MessUp(Vector3 pos, Quaternion rot)
        {
            homePos = transform.position;
            homeRot = transform.rotation;
            transform.SetPositionAndRotation(pos, rot);
            Tidy = false;
        }

        protected override void Use()
        {
            if (Tidy) { Dialogue.Say("That one's neat already."); return; }
            Tidy = true;
            StartCoroutine(Slide());
        }

        IEnumerator Slide()
        {
            Vector3 p = transform.position;
            Quaternion r = transform.rotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.6f)
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                transform.SetPositionAndRotation(Vector3.Lerp(p, homePos, k), Quaternion.Slerp(r, homeRot, k));
                yield return null;
            }
            transform.SetPositionAndRotation(homePos, homeRot);
            if (ConferencePrepTask.Instance != null) ConferencePrepTask.Instance.Changed();
        }
    }
}
