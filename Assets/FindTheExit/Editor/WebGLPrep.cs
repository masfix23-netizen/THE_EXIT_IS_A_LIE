using System.IO;
using UnityEditor;
using UnityEngine;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Helpers for the browser (WebGL) version. Nothing here runs by itself: they're menu items you choose.
    ///  - Simulate WebGL In Editor: play in the Editor with the browser behaviour (P/Tab pause, no Quit buttons,
    ///    lighter effects), to check it without a build.
    ///  - Optimise Textures For WebGL: adds a WebGL-only import override to every texture (smaller maximum size,
    ///    compressed). The Windows textures are left exactly as they are.
    ///  - Build WebGL (Development) / Build WebGL (Release): builds the game into Builds/WebGL(-Dev).
    /// </summary>
    public static class WebGLPrep
    {
        const string Menu = "The Exit Is A Lie/WebGL/";

        [MenuItem(Menu + "Simulate WebGL In Editor")]
        static void ToggleSimulate()
        {
            bool on = !EditorPrefs.GetBool(WebPlatform.SimulateKey, false);
            EditorPrefs.SetBool(WebPlatform.SimulateKey, on);
            Debug.Log("[WebGL] Simulating the browser version in the Editor: " + (on ? "ON" : "OFF"));
        }

        [MenuItem(Menu + "Simulate WebGL In Editor", true)]
        static bool ToggleSimulateCheck()
        {
            Menu_SetChecked(Menu + "Simulate WebGL In Editor", EditorPrefs.GetBool(WebPlatform.SimulateKey, false));
            return true;
        }

        static void Menu_SetChecked(string path, bool on) => UnityEditor.Menu.SetChecked(path, on);

        [MenuItem(Menu + "Optimise Textures For WebGL")]
        static void OptimiseTextures()
        {
            if (!EditorUtility.DisplayDialog("Optimise textures for WebGL",
                    "Adds a WebGL-only override to every texture in Assets: at most 1024 px (2048 for big atlases), compressed, " +
                    "UI textures uncompressed. Windows import settings are not changed.\n\nThis re-imports textures and can take a while.",
                    "Optimise", "Cancel")) return;
            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" });
            int changed = 0;
            try
            {
                AssetDatabase.StartAssetEditing();
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (EditorUtility.DisplayCancelableProgressBar("WebGL textures", path, i / (float)guids.Length)) break;
                    if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                    var web = ti.GetPlatformTextureSettings("WebGL");
                    bool ui = ti.textureType == TextureImporterType.Sprite || ti.textureType == TextureImporterType.GUI ||
                              path.Contains("/Resources/UI/") || path.Contains("/Fonts/");
                    var full = ti.GetDefaultPlatformTextureSettings();
                    int max = ui ? Mathf.Min(full.maxTextureSize, 2048)
                                 : Mathf.Min(full.maxTextureSize, path.ToLowerInvariant().Contains("atlas") || path.Contains("palette") ? 2048 : 1024);
                    web.overridden = true;
                    web.maxTextureSize = max;
                    web.format = ui ? TextureImporterFormat.RGBA32 : TextureImporterFormat.Automatic;
                    web.textureCompression = ui ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
                    web.crunchedCompression = !ui;
                    web.compressionQuality = 50;
                    ti.SetPlatformTextureSettings(web);
                    ti.SaveAndReimport();
                    changed++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                EditorUtility.ClearProgressBar();
            }
            Debug.Log("[WebGL] Texture overrides set on " + changed + " textures.");
        }

        [MenuItem(Menu + "Build WebGL (Development)")]
        static void BuildDev() => Build(true);

        [MenuItem(Menu + "Build WebGL (Release)")]
        static void BuildRelease() => Build(false);

        static void Build(bool development)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                EditorUtility.DisplayDialog("WebGL Build Support is missing",
                    "Install it in Unity Hub: Installs > 2022.3.9f1 > (gear) > Add modules > WebGL Build Support. Then restart Unity.", "OK");
                return;
            }
            string folder = Path.Combine(Directory.GetCurrentDirectory(), "Builds", development ? "WebGL-Dev" : "WebGL");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Office.unity" },
                locationPathName = folder,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = development ? BuildOptions.Development : BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log("[WebGL] Build " + report.summary.result + " in " + report.summary.totalTime + ", " +
                      (report.summary.totalSize / (1024f * 1024f)).ToString("0.0") + " MB, " + report.summary.totalErrors + " errors -> " + folder);
            if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorUtility.RevealInFinder(folder);
        }

        // ------------------------------------------------------------------ occlusion culling (Windows and WebGL)

        const string Office = "Assets/Scenes/Office.unity";

        /// <summary>
        /// Bakes occlusion culling for the office: walls hide what's behind them, so the rooms you can't see aren't
        /// drawn. The level's static walls, floors and fittings (already marked Occluder/Occludee Static) are the
        /// occluders; everything else is hidden behind them too. The game switches it off while walls come apart.
        /// </summary>
        [MenuItem("The Exit Is A Lie/Bake Occlusion Culling")]
        static void BakeOcclusion()
        {
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            if (scene.path != Office) scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Office);
            if (!EditorUtility.DisplayDialog("Bake Occlusion Culling",
                    "This bakes occlusion culling for the Office scene and saves it. It can take several minutes.", "Bake", "Cancel"))
                return;
            StaticOcclusionCulling.smallestOccluder = 1.5f;
            StaticOcclusionCulling.smallestHole = 0.2f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            bool ok = StaticOcclusionCulling.Compute();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log(ok ? "[Occlusion] Baked and saved (" + (StaticOcclusionCulling.umbraDataSize / 1024) + " KB)." : "[Occlusion] Bake failed or was cancelled.");
        }

        [MenuItem("The Exit Is A Lie/Clear Occlusion Culling")]
        static void ClearOcclusion()
        {
            StaticOcclusionCulling.Clear();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Occlusion] Cleared.");
        }
    }
}
