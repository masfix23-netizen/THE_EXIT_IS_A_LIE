using System.Collections;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The start of the game: you're at home in your apartment after another long day at the office.
    /// Wander around, then go to bed. You lie down and your eyes slowly close... you blink, and there's someone
    /// in the room. Another blink and he's coming for you, arm out. Black. And you wake up on the office floor.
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
        float eyelids;     // 0 = eyes open, 1 = shut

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
            while (MainMenu.Showing) yield return null;   // the main menu first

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
        public void Sleep() => Sleep(null);

        public void Sleep(Transform bed)
        {
            if (!sleeping && Active) StartCoroutine(SleepThenWake(bed));
        }

        IEnumerator SleepThenWake(Transform bed)
        {
            sleeping = true;
            FirstPersonController.InputBlocked = true;
            Dialogue.Say(bedLines);
            yield return new WaitUntil(() => !Dialogue.IsOpen);

            if (bed != null) yield return LieDownAndHimComes(bed);
            else yield return Fade(0f, 1f, 2.5f);
            eyelids = 0f;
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

        // ------------------------------------------------------------------ going to sleep

        /// <summary>
        /// You lie down on the bed and your eyes slowly close. They open a crack: the Supervisor is standing in the
        /// room, and he's slowly coming closer... but you're too tired, and your eyes close again. Black.
        /// </summary>
        IEnumerator LieDownAndHimComes(Transform bed)
        {
            var b = WorldBounds(bed);
            Vector3 center = new Vector3(b.center.x, b.min.y, b.center.z);
            Vector3 along = b.size.x > b.size.z ? Vector3.right : Vector3.forward;   // the bed's long side
            Vector3 across = Vector3.Cross(Vector3.up, along);
            float halfLength = Vector3.Dot(b.extents, Abs(along));
            float halfWidth = Vector3.Dot(b.extents, Abs(across));

            // The headboard is the end against a wall.
            float RoomPast(Vector3 dir, float from)
            {
                var o = center + Vector3.up * 1.1f;
                float best = 6f;
                foreach (var h in Physics.RaycastAll(o, dir, 6f + from, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider.transform.IsChildOf(bed) || h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
                    best = Mathf.Min(best, h.distance - from);
                }
                return best;
            }
            Vector3 toHead = RoomPast(along, halfLength) <= RoomPast(-along, halfLength) ? along : -along;
            Vector3 toFeet = -toHead;
            Vector3 side = RoomPast(across, halfWidth) >= RoomPast(-across, halfWidth) ? across : -across;   // the open side

            // Your head on the pillow.
            Vector3 eye = center + toHead * (halfLength - 0.42f);
            float mattress = b.min.y + 0.5f;
            foreach (var h in Physics.RaycastAll(new Vector3(eye.x, b.max.y + 0.5f, eye.z), Vector3.down, b.size.y + 1f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.transform.IsChildOf(bed)) { mattress = h.point.y; break; }
            eye.y = mattress + 0.2f;
            // Lying back, looking up past your feet at the ceiling and the room.
            Quaternion lying = Quaternion.LookRotation(Vector3.Slerp(toFeet, Vector3.up, 0.6f), toHead) * Quaternion.Euler(0f, 0f, -4f);

            // Lie down.
            Vector3 p0 = pivot.position;
            Quaternion r0 = pivot.rotation;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 2.4f)
            {
                float e = Mathf.SmoothStep(0f, 1f, t);
                // Sit on the edge first, then lie back.
                Vector3 mid = Vector3.Lerp(p0, eye, 0.5f) + Vector3.up * 0.15f;
                pivot.position = Vector3.Lerp(Vector3.Lerp(p0, mid, e), Vector3.Lerp(mid, eye, e), e);
                pivot.rotation = Quaternion.Slerp(r0, lying, e);
                yield return null;
            }
            pivot.SetPositionAndRotation(eye, lying);

            // Drowsy: your eyes keep closing, you keep fighting it, then they stay shut.
            yield return new WaitForSeconds(0.8f);
            yield return Lids(0.5f, 1.8f);
            yield return Lids(0.2f, 0.9f);
            yield return Lids(0.75f, 2f);
            yield return Lids(0.45f, 1.1f);
            yield return Lids(1f, 1.6f);
            yield return new WaitForSeconds(1.6f);

            // Where he stands: on the open side of the bed, past your feet; then he comes up beside you.
            float Floor(Vector3 p)
            {
                foreach (var h in Physics.RaycastAll(p + Vector3.up * 1.5f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                    if (!h.collider.transform.IsChildOf(bed) && h.collider.GetComponentInParent<FirstPersonController>() == null && h.normal.y > 0.7f)
                        return h.point.y;
                return b.min.y;
            }
            bool Clear(Vector3 p) => !Physics.CheckCapsule(p + Vector3.up * 0.4f, p + Vector3.up * 1.7f, 0.28f, ~0, QueryTriggerInteraction.Ignore);
            float sideRoom = Mathf.Min(RoomPast(side, halfWidth), 1.2f);
            float sideOff = halfWidth + Mathf.Clamp(sideRoom * 0.5f, 0.35f, 0.55f);
            Vector3 end = center + toHead * (halfLength - 0.6f) + side * sideOff;
            Vector3 start = end;
            foreach (float back in new[] { 2.6f, 2.2f, 1.8f, 1.4f })
            {
                Vector3 s = center + toFeet * (halfLength - 0.6f) + toFeet * (back - 1.6f) + side * sideOff;
                s.y = Floor(s);
                if (Clear(s)) { start = s; break; }
            }
            if (start == end) start = center + toFeet * halfLength + side * sideOff;   // no room anywhere: right by the foot of the bed
            start.y = Floor(start);
            end.y = Floor(end);

            var him = SupervisorFigure.Spawn(start, eye - start);
            if (him == null) { yield return Fade(0f, 1f, 2f); yield break; }
            him.Play("Idle", 0f);
            him.lookAt = pivot;

            // Your eyes open a crack. Someone is standing there, in the dark, looking at you.
            yield return Lids(0.38f, 1.0f);
            var approach = StartCoroutine(Approach(him, start, end, 0.28f));
            Quaternion glance = Quaternion.Slerp(lying, Quaternion.LookRotation((him.HeadPosition - Vector3.up * 0.4f) - pivot.position, (toHead + Vector3.up).normalized), 0.2f);
            for (float t = 0f; t < 1.4f; t += Time.deltaTime)
            {
                pivot.rotation = Quaternion.Slerp(pivot.rotation, glance, Time.deltaTime * 0.8f);
                yield return null;
            }
            // ...but you're too tired to care. Your eyes keep closing while he comes closer, slowly.
            yield return Lids(0.6f, 1.3f);
            yield return Lids(0.45f, 0.9f);
            yield return Lids(1f, 2.6f);
            yield return new WaitForSeconds(1.5f);
            StopCoroutine(approach);
            yield return Fade(0f, 1f, 0.6f);
            Destroy(him.gameObject);
        }

        /// <summary>He drifts slowly from start toward end (standing, not walking), facing you all the way.</summary>
        IEnumerator Approach(SupervisorFigure him, Vector3 start, Vector3 end, float speed)
        {
            Vector3 pos = start;
            while (him != null)
            {
                Vector3 to = end - pos;
                to.y = 0f;
                if (to.magnitude > 0.02f) pos += to.normalized * Mathf.Min(to.magnitude, speed * Time.deltaTime);
                pos.y = Mathf.Lerp(pos.y, end.y, Time.deltaTime * 3f);
                Vector3 face = pivot.position - pos;
                him.Place(pos, face);
                yield return null;
            }
        }

        IEnumerator Lids(float to, float seconds)
        {
            float from = eyelids;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                eyelids = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            eyelids = to;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        static Bounds WorldBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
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
            if ((fade <= 0.001f && eyelids <= 0.001f) || Event.current.type != EventType.Repaint || MainMenu.AtStart) return;
            GUI.depth = -1000;   // on top of everything
            var old = GUI.color;
            if (eyelids > 0.001f)
            {
                // Eyelids: closing from the top and bottom, soft at the edges.
                float half = Screen.height * 0.5f * eyelids;
                float soft = Screen.height * 0.08f;
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, half), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0f, Screen.height - half, Screen.width, half), Texture2D.whiteTexture);
                for (int i = 0; i < 8; i++)
                {
                    GUI.color = new Color(0f, 0f, 0f, (1f - i / 8f) * 0.6f);
                    float h = soft / 8f;
                    GUI.DrawTexture(new Rect(0f, half + i * h, Screen.width, h), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(0f, Screen.height - half - (i + 1) * h, Screen.width, h), Texture2D.whiteTexture);
                }
                // Everything darker while you're half asleep.
                GUI.color = new Color(0f, 0f, 0f, eyelids * 0.35f);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            if (fade > 0.001f)
            {
                GUI.color = new Color(0f, 0f, 0f, fade);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            GUI.color = old;
        }
    }
}
