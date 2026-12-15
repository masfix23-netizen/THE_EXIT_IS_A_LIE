using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Sets up the game's audio (see GameAudio):
    ///  • the Audio Mixer: Master > Music, Ambience, SFX, Dialogue, UI, with sensible levels and each group's
    ///    volume exposed ("MasterVolume", "MusicVolume"...) for a settings menu. An existing mixer is reused.
    ///  • import settings for the clips in Assets/Sounds (music streams, footsteps are decoded so they can be cut up),
    ///  • the "[Audio] Game audio" object with every clip filled in.
    /// Nothing in the scene is moved. Runs once by itself; the menu item rebuilds it.
    /// </summary>
    [InitializeOnLoad]
    public static class AudioBuilder
    {
        const int Version = 1;
        static string DoneKey => "FindTheExit.AudioBuilt.v" + Version + ":" + Application.dataPath;
        const string Tag = "[Audio] ";
        const string SoundDir = "Assets/Sounds/";
        const string MixerPath = "Assets/FindTheExit/Audio/Game Mixer.mixer";
        const string ReportPath = "Logs/AudioReport.txt";

        // Group, default level (dB).
        static readonly (string name, float db)[] Groups =
        {
            ("Music", -6f), ("Ambience", -8f), ("SFX", 0f), ("Dialogue", 0f), ("UI", -4f)
        };

        static AudioBuilder()
        {
            if (Application.isBatchMode) return;
            if (!AutoBuildSwitch.Enabled) return;
            EditorApplication.delayCall += AutoBuildOnce;
        }

        static void AutoBuildOnce()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += AutoBuildOnce; return; }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorPrefs.GetBool(DoneKey, false)) return;
            var scene = SceneManager.GetActiveScene();
            if (!scene.isLoaded || Object.FindObjectOfType<FirstPersonController>() == null) return;
            EditorPrefs.SetBool(DoneKey, true);
            string result = Build(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(ReportPath, result);
            Debug.Log("[Find The Exit] " + result);
        }

        [MenuItem("Find The Exit/Set Up Audio (rebuilds it)")]
        public static void BuildMenu()
        {
            var scene = SceneManager.GetActiveScene();
            string result = Build(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(ReportPath, result);
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        public static string Build(Scene scene)
        {
            var report = new StringBuilder("Audio set-up:\n");

            // ---- the mixer
            var mixer = MakeMixer(report);
            AudioMixerGroup Group(string n) => mixer != null ? mixer.FindMatchingGroups(n).FirstOrDefault(g => g.name == n) : null;

            // ---- the clips
            var missing = new List<string>();
            AudioClip Clip(string file, string what, AudioClipLoadType load, bool optional = false)
            {
                string path = SoundDir + file;
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) { if (!optional) missing.Add(what + " (" + file + ")"); return null; }
                var s = importer.defaultSampleSettings;
                bool changed = s.loadType != load;
                s.loadType = load;
                if (load == AudioClipLoadType.Streaming) s.compressionFormat = AudioCompressionFormat.Vorbis;
                importer.defaultSampleSettings = s;
                if (importer.loadInBackground != (load == AudioClipLoadType.Streaming)) { importer.loadInBackground = load == AudioClipLoadType.Streaming; changed = true; }
                if (changed) importer.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            }

            foreach (var root in scene.GetRootGameObjects())
                if (root.name.StartsWith(Tag)) Undo.DestroyObjectImmediate(root);
            var go = new GameObject(Tag + "Game audio");
            Undo.RegisterCreatedObjectUndo(go, "Game audio");
            var a = go.AddComponent<GameAudio>();

            a.mixer = mixer;
            a.musicGroup = Group("Music");
            a.ambienceGroup = Group("Ambience");
            a.sfxGroup = Group("SFX");
            a.dialogueGroup = Group("Dialogue");
            a.uiGroup = Group("UI");

            a.officeMusic = Clip("Office Music.mp3", "Office music", AudioClipLoadType.Streaming);
            a.tensionMusic = Clip("Dark Tension Music.mp3", "Abandoned / Supervisor / Observation music", AudioClipLoadType.Streaming);
            a.endingMusic = Clip("EndingORCredits.mp3", "Ending / credits music", AudioClipLoadType.Streaming);
            a.ventilation = Clip("Office ventilation loop.mp3", "Office ventilation loop", AudioClipLoadType.CompressedInMemory);
            a.fluorescentBuzz = Clip("Fluorescent light buzz.mp3", "Fluorescent light buzz", AudioClipLoadType.DecompressOnLoad);
            a.horrorDrone = Clip("Low horror ambient drone.mp3", "Low horror ambient drone", AudioClipLoadType.CompressedInMemory);
            a.pipeCreak = Clip("Metal pipe creaking.mp3", "Metal pipe creaking", AudioClipLoadType.CompressedInMemory);
            a.carpetFootsteps = Clip("Carpet footsteps.mp3", "Carpet footsteps", AudioClipLoadType.DecompressOnLoad);
            a.doorOpen = Clip("Door opening.mp3", "Door opening", AudioClipLoadType.DecompressOnLoad);
            a.doorClose = Clip("Door Closing.mp3", "Door closing", AudioClipLoadType.DecompressOnLoad);
            a.doorUnlock = Clip("Door Unlocking.mp3", "Door unlocking", AudioClipLoadType.DecompressOnLoad);
            a.phoneRing = Clip("Telephone ringing.mp3", "Telephone ringing", AudioClipLoadType.CompressedInMemory);
            a.printer = Clip("Printer operating.mp3", "Printer operating", AudioClipLoadType.CompressedInMemory);
            a.computerNotification = Clip("Computer notification.mp3", "Computer notification", AudioClipLoadType.DecompressOnLoad);
            a.electricalSwitch = Clip("Electrical switch.mp3", "Electrical switch", AudioClipLoadType.DecompressOnLoad);
            a.cctvStatic = Clip("CCTV static.mp3", "CCTV static", AudioClipLoadType.CompressedInMemory);
            // Not in the project (yet): looked for under a few likely names.
            a.electricalBuzz = FindByName("electrical buzz", "electric buzz", "electrical buzzing");
            a.supervisorChime = FindByName("supervisor communication chime", "communication chime", "supervisor chime", "chime");

            report.AppendLine("• Made \"" + go.name + "\" with " + (16 - missing.Count) + " of your clips:");
            report.AppendLine("    music: office / tension (abandoned dept, observation, Supervisor's office, maintenance) / ending + credits;");
            report.AppendLine("    ambience: ventilation (office areas), horror drone (horror areas), pipe creaks (maintenance + abandoned dept), light buzz;");
            report.AppendLine("    footsteps, doors (open / close / unlock), telephone, printer, computer notification, electrical switch, CCTV static.");
            if (missing.Count > 0) report.AppendLine("• COULDN'T FIND: " + string.Join(", ", missing) + ".");
            report.AppendLine(a.electricalBuzz != null ? "• Electrical buzzing: " + a.electricalBuzz.name + "."
                : "• No \"Electrical buzzing\" clip in the project: the fluorescent buzz is played deeper instead. Drop the clip into Game audio > Electrical Buzz to use it.");
            report.AppendLine(a.supervisorChime != null ? "• Supervisor chime: " + a.supervisorChime.name + "."
                : "• No \"Supervisor communication chime\" clip in the project: a soft two-note chime made in code plays instead. Drop the clip into Game audio > Supervisor Chime to use it.");
            report.AppendLine("• Not used (as you asked, or not in your list): Game Menu.ogg, ending2.mp3, the Kenney UI clicks.");

            // Sources already saved in the scene go to the SFX group (all the others are made while playing and routed then).
            int routed = 0;
            if (a.sfxGroup != null)
                foreach (var s in Object.FindObjectsOfType<AudioSource>(true))
                    if (s.outputAudioMixerGroup == null) { Undo.RecordObject(s, "Route audio"); s.outputAudioMixerGroup = a.sfxGroup; routed++; }
            if (routed > 0) report.AppendLine("• Sent " + routed + " audio source(s) already in the scene to the SFX group.");

            EditorUtility.SetDirty(a);
            EditorSceneManager.MarkSceneDirty(scene);
            report.AppendLine("\nThe scene has been saved. Find The Exit > Set Up Audio rebuilds this.");
            return report.ToString();
        }

        static AudioClip FindByName(params string[] names)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var n = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                if (names.Any(x => n == x || n.Replace("_", " ") == x)) return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            }
            return null;
        }

        // ------------------------------------------------------------------ the mixer

        static AudioMixer MakeMixer(StringBuilder report)
        {
            // Reuse a mixer that's already in the project.
            var existingPath = AssetDatabase.FindAssets("t:AudioMixer").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            AudioMixer mixer = existingPath != null ? AssetDatabase.LoadAssetAtPath<AudioMixer>(existingPath) : null;

            // Unity has no public way to build a mixer from code, so this uses the editor's own (internal) mixer tools.
            var editorAsm = typeof(Editor).Assembly;
            var ctrlType = editorAsm.GetType("UnityEditor.Audio.AudioMixerController");
            var groupType = editorAsm.GetType("UnityEditor.Audio.AudioMixerGroupController");
            const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            try
            {
                if (mixer == null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(MixerPath));
                    mixer = ctrlType.GetMethod("CreateMixerControllerAtPath", All).Invoke(null, new object[] { MixerPath }) as AudioMixer;
                    report.AppendLine("• Made the Audio Mixer: " + MixerPath + ".");
                }
                else report.AppendLine("• Reused your Audio Mixer: " + existingPath + ".");
                if (mixer == null) throw new Exception("no mixer");

                var master = ctrlType.GetProperty("masterGroup", All).GetValue(mixer);
                var snapshot = ctrlType.GetProperty("TargetSnapshot", All)?.GetValue(mixer) ?? ctrlType.GetProperty("startSnapshot", All)?.GetValue(mixer);
                var made = new List<string>();
                foreach (var (name, db) in Groups)
                {
                    object group = mixer.FindMatchingGroups(name).FirstOrDefault(g => g.name == name);
                    if (group == null)
                    {
                        group = ctrlType.GetMethod("CreateNewGroup", All).Invoke(mixer, new object[] { name, false });
                        ctrlType.GetMethod("AddChildToParent", All).Invoke(mixer, new[] { group, master });
                        groupType.GetMethod("SetValueForVolume", All)?.Invoke(group, new[] { mixer, snapshot, (object)db });
                        made.Add(name + " (" + db + " dB)");
                    }
                    Expose(mixer, group, name + "Volume", ctrlType, groupType, editorAsm);
                }
                Expose(mixer, master, "MasterVolume", ctrlType, groupType, editorAsm);
                EditorUtility.SetDirty(mixer);
                AssetDatabase.SaveAssets();
                if (made.Count > 0) report.AppendLine("• Mixer groups under Master: " + string.Join(", ", made) + ".");
                report.AppendLine("• Each group's volume is exposed as MasterVolume, MusicVolume, AmbienceVolume, SFXVolume, DialogueVolume and UIVolume (GameAudio.SetVolume uses them).");
            }
            catch (Exception e)
            {
                report.AppendLine("• COULDN'T finish the Audio Mixer automatically (" + (e.InnerException ?? e).Message + "). " +
                                  "Make one with groups Music, Ambience, SFX, Dialogue and UI under Master, then run Find The Exit > Set Up Audio again.");
            }
            return mixer;
        }

        /// <summary>Exposes a group's volume under a name, if it isn't already.</summary>
        static void Expose(AudioMixer mixer, object group, string name, Type ctrlType, Type groupType, Assembly editorAsm)
        {
            const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            if (mixer.GetFloat(name, out _)) return;   // already exposed
            var guid = groupType.GetMethod("GetGUIDForVolume", All).Invoke(group, null);
            var pathType = editorAsm.GetType("UnityEditor.Audio.AudioGroupParameterPath");
            var path = Activator.CreateInstance(pathType, group, guid);
            ctrlType.GetMethod("AddExposedParameter", All).Invoke(mixer, new[] { path });

            // It's exposed as "MyExposedParam": rename it.
            var prop = ctrlType.GetProperty("exposedParameters", All);
            var list = (Array)prop.GetValue(mixer);
            for (int i = 0; i < list.Length; i++)
            {
                var p = list.GetValue(i);
                var gField = p.GetType().GetField("guid", All);
                if (!gField.GetValue(p).Equals(guid)) continue;
                p.GetType().GetField("name", All).SetValue(p, name);
                list.SetValue(p, i);
            }
            prop.SetValue(mixer, list);
            ctrlType.GetMethod("OnChangedExposedParameter", All)?.Invoke(mixer, null);
        }
    }
}
