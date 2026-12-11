using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The start of the game: you're at home in your apartment after another long day at the office.
    /// Wander around, then go to bed. The screen fades to black... and you wake up on the office floor.
    /// Put this on the apartment's root; "spawn" is where you start.
    /// </summary>
    public class Apartment : MonoBehaviour
    {
        public Transform spawn;

        [TextArea] public string[] homeLines =
        {
            "...Home. Finally.",
            "Another ten hours at the office. Same grey desk. Same flickering lights. Same hallways.",
            "Filing reports nobody reads, for a boss I've never even met.",
            "Some days those corridors feel like they go on forever.",
            "I'm so tired of it.",
            "I should get some sleep. Same thing again tomorrow."
        };

        [TextArea] public string[] nudgeLines =
        {
            "I can barely keep my eyes open. I should go to bed.",
            "The bed's in the bedroom. Come on.",
            "Work starts early tomorrow. I really need to sleep."
        };

        [TextArea] public string[] bedLines =
        {
            "Same thing again tomorrow...",
            "...and the day after that."
        };

        [TextArea] public string[] wakeLines =
        {
            "...ugh. My head.",
            "Wait. This is... the office?",
            "How did I get here? I was in bed..."
        };

        [Tooltip("Seconds between reminders to go to bed.")]
        public float nudgeEvery = 70f;

        /// <summary>True while you're still at home (the office waits until you've slept).</summary>
        public static bool Active { get; private set; }
        public static Apartment Instance { get; private set; }

        FirstPersonController fpc;
        CharacterController controller;
        Transform pivot;
        Vector3 officePos, pivotRest;
        Quaternion officeRot;
        bool sleeping;
        float fade = 1f;   // 0 = clear, 1 = black

        void Awake()
        {
            Instance = this;
            Active = spawn != null;
            fade = Active ? 1f : 0f;
        }

        void OnDestroy()
        {
            if (Instance == this) { Instance = null; Active = false; }
        }

        IEnumerator Start()
        {
            fpc = FindObjectOfType<FirstPersonController>();
            if (fpc == null || spawn == null) { Active = false; fade = 0f; yield break; }
            controller = fpc.GetComponent<CharacterController>();
            pivot = fpc.cameraPivot != null ? fpc.cameraPivot : Camera.main.transform;
            officePos = fpc.transform.position;
            officeRot = fpc.transform.rotation;
            pivotRest = pivot.localPosition;

            // Let everything else start with you in the office first (the loop works out its directions from there).
            yield return null;
            MovePlayer(spawn.position, spawn.rotation);

            yield return Fade(1f, 0f, 2.5f);
            yield return new WaitForSeconds(0.8f);
            Dialogue.Say(homeLines);
            yield return new WaitUntil(() => !Dialogue.IsOpen);
            EntityIntro.ShowControlsFor(12f);

            // Keep reminding you to go to bed.
            float timer = 0f;
            int next = 0;
            while (!sleeping)
            {
                timer += Time.deltaTime;
                if (timer > nudgeEvery && !Dialogue.IsOpen)
                {
                    Dialogue.Say(nudgeLines[next++ % nudgeLines.Length]);
                    timer = 0f;
                }
                yield return null;
            }
        }

        /// <summary>Called by the bed.</summary>
        public void Sleep()
        {
            if (!sleeping && Active) StartCoroutine(SleepThenWake());
        }

        IEnumerator SleepThenWake()
        {
            sleeping = true;
            FirstPersonController.InputBlocked = true;
            Dialogue.Say(bedLines);
            yield return new WaitUntil(() => !Dialogue.IsOpen);

            yield return Fade(0f, 1f, 2.5f);
            yield return new WaitForSeconds(2f);

            // Into the office, lying on the floor. (Still "Active" until you're up, so the Supervisor waits.)
            MovePlayer(officePos, officeRot);
            fpc.ResetLook();
            float floorY = fpc.transform.position.y + controller.center.y - controller.height * 0.5f;
            float eyeHeight = fpc.transform.TransformPoint(pivotRest).y - floorY;
            pivot.localPosition = pivotRest + Vector3.down * (eyeHeight - 0.22f);
            pivot.localRotation = Quaternion.Euler(-20f, 15f, 80f);

            yield return new WaitForSeconds(1f);
            // Eyes opening: a couple of slow blinks.
            yield return Fade(1f, 0.55f, 1.4f);
            yield return Fade(0.55f, 1f, 0.5f);
            yield return Fade(1f, 0f, 1.8f);

            Dialogue.Say(wakeLines);
            yield return new WaitUntil(() => !Dialogue.IsOpen);

            // Get up.
            Vector3 p0 = pivot.localPosition;
            Quaternion r0 = pivot.localRotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 2.2f)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                pivot.localPosition = Vector3.Lerp(p0, pivotRest, e);
                pivot.localRotation = Quaternion.Slerp(r0, Quaternion.identity, e);
                yield return null;
            }
            pivot.localPosition = pivotRest;
            pivot.localRotation = Quaternion.identity;
            FirstPersonController.InputBlocked = false;
            Active = false;   // now the office (and the Supervisor) can start
        }

        void MovePlayer(Vector3 pos, Quaternion rot)
        {
            if (controller != null) controller.enabled = false;
            fpc.transform.SetPositionAndRotation(pos, rot);
            if (controller != null) controller.enabled = true;
            Physics.SyncTransforms();
        }

        IEnumerator Fade(float from, float to, float seconds)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                fade = Mathf.Lerp(from, to, t);
                yield return null;
            }
            fade = to;
        }

        void OnGUI()
        {
            if (fade <= 0.001f || Event.current.type != EventType.Repaint) return;
            GUI.depth = -1000;   // on top of everything
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, fade);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
