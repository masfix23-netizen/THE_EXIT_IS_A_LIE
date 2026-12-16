using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// The Master Key on the Supervisor's desk, in the one beam of light in his dark office
    /// (<see cref="SupervisorOfficeLights"/>). Pick it up and the bulb bursts: pitch dark. He's standing behind you,
    /// and stays behind you until you turn and look at him; then a flash, he's gone, and the lights flicker on.
    /// The Interloper's computer dies for good, and from then on the loop comes apart (<see cref="RealityDistortion"/>).
    /// Made by itself when the game scene loads; nothing to set up.
    /// </summary>
    public class MasterKeyEvent : MonoBehaviour
    {
        public const string KeyId = "master_key";

        /// <summary>You've picked the Master Key up.</summary>
        public static bool KeyTaken { get; private set; }
        /// <summary>LevelLoop.LoopCount when you took it (the distortion counts loops from here).</summary>
        public static int LoopTaken { get; private set; } = -1;
        /// <summary>The scare is playing.</summary>
        public static bool Playing { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { KeyTaken = false; LoopTaken = -1; Playing = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindObjectOfType<FirstPersonController>() == null) return;
            var go = new GameObject("Master Key Event");
            go.AddComponent<SupervisorOfficeLights>();
            go.AddComponent<MasterKeyEvent>();
            go.AddComponent<RealityDistortion>();
        }

        FirstPersonController fpc;

        void Start()
        {
            fpc = FindObjectOfType<FirstPersonController>();
            Inventory.PickedUp += OnPickedUp;
        }

        void OnDestroy() => Inventory.PickedUp -= OnPickedUp;

        void OnPickedUp(Pickup p)
        {
            if (p == null || p.itemId != KeyId || KeyTaken) return;
            KeyTaken = true;
            LoopTaken = LevelLoop.LoopCount;
            HelperComputer.PoweredOff = true;   // the power to the Interloper's computer dies with the light
            StartCoroutine(Scare(p));
        }

        /// <summary>
        /// The beam over the desk bursts: pitch dark. He's standing behind you, and stays behind you (wherever you
        /// go) until you turn and look at him. Then: a flash, he's gone, and the lights flicker back on.
        /// </summary>
        IEnumerator Scare(Pickup key)
        {
            Playing = true;
            var lights = SupervisorOfficeLights.Instance;
            var cam = Camera.main;

            // The bulb flares... and bursts.
            Vector3 burstAt = lights != null ? lights.BreakBeam(key.transform.position) : key.transform.position + Vector3.up * 2f;
            GameAudio.PlayAt(FxKit.Shatter(false), burstAt, 1f, GameAudio.Channel.SFX, 1.5f, 20f, 0.02f);
            if (GameAudio.I != null) GameAudio.PlayAt(GameAudio.I.electricalSwitch, burstAt, 0.8f, GameAudio.Channel.SFX, 1f, 14f);
            SpawnGlass(burstAt);
            if (lights != null) { lights.SetOffice(0f); lights.SnapAmbient(0.06f); }

            // Dark nearby, too (light spilling in from outside would spoil it).
            var dimmed = new List<(Light l, float i)>();
            Vector3 me = cam != null ? cam.transform.position : key.transform.position;
            foreach (var l in FindObjectsOfType<Light>())
            {
                if (!l.enabled || l.type == LightType.Directional || l.name == "Eye glow") continue;
                if (l.transform.parent != null && l.transform.parent.name == "Supervisor's Office") continue;
                if (Vector3.Distance(l.transform.position, me) > 16f) continue;
                dimmed.Add((l, l.intensity));
                l.intensity *= 0.15f;
            }

            yield return new WaitForSeconds(1.2f);
            Dialogue.Say("...");

            // He's behind you. Always behind you, until you look.
            SupervisorFigure him = null;
            float lookedFor = 0f;
            while (true)
            {
                cam = Camera.main;
                if (cam == null) { yield return null; continue; }
                Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                if (fwd.sqrMagnitude < 0.01f) fwd = fpc != null ? fpc.transform.forward : Vector3.forward;

                if (him == null || (!Visible(him, cam, 100f) && Vector3.Distance(Flat(him.transform.position), Flat(cam.transform.position)) > 2.6f))
                    him = PlaceBehind(him, cam, fwd);
                if (him == null) { yield return null; continue; }

                if (Visible(him, cam, 24f)) { lookedFor += Time.deltaTime; if (lookedFor > 0.05f) break; }
                else lookedFor = 0f;
                yield return null;
            }

            // You see him. A split second, in a flash.
            if (lights != null) lights.SetOffice(0.55f);
            GameAudio.Static(him.HeadPosition, 0.4f, 0.7f);
            FxKit.OneShot(FxKit.Boom(), 0.8f, 1.3f);
            yield return new WaitForSeconds(0.2f);
            if (lights != null) lights.SetOffice(0f);
            Destroy(him.gameObject);
            yield return new WaitForSeconds(0.35f);

            // ...and the lights stutter back on.
            foreach (var (l, i) in dimmed) if (l != null) l.intensity = i;
            if (lights != null) yield return lights.FlickerOn();
            Playing = false;
            yield return new WaitForSeconds(0.6f);
            Dialogue.Say(new[] { "He was right behind me.", "I've got the key. I need to get out of here." });
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Is he within angle degrees of where you're looking, with nothing in between?</summary>
        static bool Visible(SupervisorFigure him, Camera cam, float angle)
        {
            Vector3 head = him.HeadPosition - Vector3.up * 0.3f;
            Vector3 to = head - cam.transform.position;
            if (Vector3.Angle(cam.transform.forward, to) > angle) return false;
            foreach (var h in Physics.RaycastAll(cam.transform.position, to.normalized, to.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(him.transform)) continue;
                if (h.collider.GetComponentInParent<FirstPersonController>() != null) continue;
                return false;
            }
            return true;
        }

        /// <summary>Puts him (or moves him) a step or two behind you, somewhere he fits.</summary>
        SupervisorFigure PlaceBehind(SupervisorFigure him, Camera cam, Vector3 fwd)
        {
            var cc = fpc != null ? fpc.GetComponent<CharacterController>() : null;
            float floor = cc != null ? fpc.transform.position.y + cc.center.y - cc.height * 0.5f : cam.transform.position.y - 1.6f;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            foreach (float d in new[] { 1.6f, 1.3f, 1.0f })
                foreach (float s in new[] { 0f, 0.5f, -0.5f })
                {
                    Vector3 feet = cam.transform.position - fwd * d + right * s;
                    feet.y = floor;
                    if (Physics.CheckCapsule(feet + Vector3.up * 0.4f, feet + Vector3.up * 1.7f, 0.25f, ~0, QueryTriggerInteraction.Ignore) &&
                        (him == null || !OnlyHim(feet, him))) continue;
                    if (Physics.Linecast(cam.transform.position, feet + Vector3.up * 1.2f, out var hit, ~0, QueryTriggerInteraction.Ignore) &&
                        (him == null || !hit.collider.transform.IsChildOf(him.transform)) && hit.collider.GetComponentInParent<FirstPersonController>() == null)
                        continue;   // a wall in between: not there
                    Vector3 face = cam.transform.position - feet;
                    if (him == null)
                    {
                        him = SupervisorFigure.Spawn(feet, face);
                        if (him == null) return null;
                        him.Play("Idle", 0f);
                        him.lookAt = cam.transform;
                    }
                    else him.Place(feet, face);
                    return him;
                }
            return him;
        }

        static bool OnlyHim(Vector3 feet, SupervisorFigure him)
        {
            foreach (var c in Physics.OverlapCapsule(feet + Vector3.up * 0.4f, feet + Vector3.up * 1.7f, 0.25f, ~0, QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(him.transform)) return false;
            return true;
        }

        /// <summary>A handful of bits of bulb glass falling (just for show; gone in a couple of seconds).</summary>
        void SpawnGlass(Vector3 at)
        {
            var mat = FxKit.Mat(new Color(0.9f, 0.9f, 0.85f), 0.9f, new Color(0.3f, 0.28f, 0.2f));
            for (int i = 0; i < 14; i++)
            {
                var g = FxKit.Box("Glass", null, at, Vector3.one * Random.Range(0.01f, 0.03f), mat, false, Random.rotation);
                g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                StartCoroutine(Fall(g.transform, Random.insideUnitSphere * 1.6f + Vector3.down * 0.5f, Random.insideUnitSphere * 720f));
            }
        }

        IEnumerator Fall(Transform t, Vector3 v, Vector3 spin)
        {
            float floorY = t.position.y - 3f;
            if (Physics.Raycast(t.position, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)) floorY = hit.point.y + 0.01f;
            for (float age = 0f; age < 2.2f && t != null; age += Time.deltaTime)
            {
                v += Vector3.down * 9.8f * Time.deltaTime;
                var p = t.position + v * Time.deltaTime;
                if (p.y < floorY) { p.y = floorY; v = new Vector3(v.x * 0.3f, -v.y * 0.25f, v.z * 0.3f); spin *= 0.4f; }
                t.position = p;
                t.Rotate(spin * Time.deltaTime, Space.World);
                yield return null;
            }
            if (t != null) Destroy(t.gameObject);
        }
    }
}
