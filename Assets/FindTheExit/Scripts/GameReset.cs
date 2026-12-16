using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FindTheExit
{
    /// <summary>
    /// Back to the main menu from an ending: reloads the game scene with everything reset, as if the game had
    /// just started. Every static "ResetStatics" ([RuntimeInitializeOnLoadMethod(SubsystemRegistration)]) runs
    /// again, and the things made when the scene first loads (the main menu, the Master Key event...) are made again.
    /// </summary>
    public static class GameReset
    {
        public static void ToMainMenu()
        {
            Invoke(RuntimeInitializeLoadType.SubsystemRegistration);
            Inventory.ForgetAll();
            Dialogue.ResetAll();
            FirstPersonController.InputBlocked = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            SceneManager.sceneLoaded += Loaded;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex >= 0 ? SceneManager.GetActiveScene().buildIndex : 0);
        }

        static void Loaded(Scene s, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= Loaded;
            Invoke(RuntimeInitializeLoadType.AfterSceneLoad);
        }

        /// <summary>Runs this game's own startup methods of one kind again.</summary>
        static void Invoke(RuntimeInitializeLoadType kind)
        {
            foreach (var type in typeof(GameReset).Assembly.GetTypes())
            {
                if (type.Namespace != "FindTheExit") continue;
                foreach (var m in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    var a = m.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
                    if (a == null || a.loadType != kind || m.GetParameters().Length != 0) continue;
                    try { m.Invoke(null, null); }
                    catch (System.Exception e) { Debug.LogException(e); }
                }
            }
        }
    }
}
