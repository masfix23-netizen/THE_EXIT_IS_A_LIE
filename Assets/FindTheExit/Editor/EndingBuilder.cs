using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// Adds the performance review + ENDING 1/3 (see PerformanceReview and EndingCutscene): one object at the
    /// top of the scene that knows the Supervisor's door, desk and visitor chairs, and the desk you end up at.
    /// Nothing in the scene is moved. Runs once by itself; the menu item rebuilds it.
    /// </summary>
    [InitializeOnLoad]
    public static class EndingBuilder
    {
        const int Version = 1;
        static string DoneKey => "FindTheExit.EndingBuilt.v" + Version + ":" + Application.dataPath;
        const string Tag = "[Ending] ";
        const string ReportPath = "Logs/EndingReport.txt";

        static EndingBuilder()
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
            if (!scene.isLoaded || FindLevel() == null) return;
            EditorPrefs.SetBool(DoneKey, true);
            string result = Build(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(ReportPath, result);
            Debug.Log("[Find The Exit] " + result);
        }

        [MenuItem("Find The Exit/Build Performance Review + Ending (rebuilds it)")]
        public static void BuildMenu()
        {
            var scene = SceneManager.GetActiveScene();
            string result = Build(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(ReportPath, result);
            EditorUtility.DisplayDialog("Find The Exit", result, "OK");
        }

        static Transform FindLevel()
        {
            var loop = Object.FindObjectsOfType<LevelLoop>(true).FirstOrDefault(l => l.GetComponentInParent<LevelLoopCopy>(true) == null);
            return loop != null ? loop.level : null;
        }

        static Transform Named(Transform under, string name) =>
            under == null ? null : under.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        public static string Build(Scene scene)
        {
            var level = FindLevel();
            if (level == null) return "Couldn't find the level.";
            foreach (var root in scene.GetRootGameObjects())
                if (root.name.StartsWith(Tag)) Undo.DestroyObjectImmediate(root);

            var report = new StringBuilder("The performance review + ENDING 1/3 (nothing in the scene was moved):\n");
            var go = new GameObject(Tag + "Performance review + ending");
            Undo.RegisterCreatedObjectUndo(go, "Performance review");
            var review = go.AddComponent<PerformanceReview>();

            var office = level.Find("Supervisor's Office") ?? Named(level, "Supervisor's Office");
            review.office = office;
            review.reveal = office != null ? office.GetComponent<LoopReveal>() : null;
            review.door = office != null ? office.GetComponentsInChildren<ExitDoor>(true).FirstOrDefault(d => d.name.Contains("Supervisor")) : null;
            review.desk = Named(office, "Supervisor's desk");
            if (review.desk != null)
            {
                var db = FinalRoomsBuilder.MeshBounds(review.desk.gameObject);
                // The visitor chairs: the ones right by his desk, on the side away from his own chair.
                review.seats = office.GetComponentsInChildren<Transform>(true)
                    .Where(t => t.name == "office_chair")
                    .Where(t => { var c = FinalRoomsBuilder.MeshBounds(t.gameObject).center; c.y = db.center.y; return Vector3.Distance(c, db.center) < 2.2f; })
                    .ToArray();
            }
            report.AppendLine(review.door != null ? "• Found the Supervisor's door: if you've been loyal, he opens it for you when his office appears." : "• COULDN'T FIND the Supervisor's door.");
            report.AppendLine(review.reveal != null ? "• It waits for his office to appear (its loop)." : "• (No loop reveal on his office: he opens the door as soon as you're loyal and near it.)");
            report.AppendLine(review.desk != null ? "• Found his desk, and " + (review.seats?.Length ?? 0) + " chair(s) in front of it to sit in for the review." : "• COULDN'T FIND his desk.");

            var ws = Named(level.Find("Office"), "Workstation_1");
            review.endingDesk = Named(ws, "Desk");
            review.endingChair = Named(ws, "Office_Chair_Blue");
            report.AppendLine(review.endingDesk != null && review.endingChair != null
                ? "• If you accept his offer, the ending shows you working at Workstation_1 in the starting office, forever."
                : "• COULDN'T FIND Workstation_1's desk and chair for the ending (it'll use wherever you are).");

            EditorSceneManager.MarkSceneDirty(scene);
            report.AppendLine("\nThe scene has been saved. Find The Exit > Build Performance Review + Ending rebuilds this.");
            return report.ToString();
        }
    }
}
