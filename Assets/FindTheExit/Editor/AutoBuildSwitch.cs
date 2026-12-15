using UnityEditor;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// One switch for every builder that used to run by itself (after compiling, on opening the project, or when
    /// leaving Play mode). Off by default: opening or loading a scene leaves it exactly as it is. The builders
    /// still work from the Find The Exit menu whenever you choose to run them.
    /// </summary>
    public static class AutoBuildSwitch
    {
        const string Key = "FindTheExit.AutoBuild.Enabled";
        const string MenuPath = "Find The Exit/Auto-Run Builders On Load";

        public static bool Enabled => EditorPrefs.GetBool(Key, false);

        [MenuItem(MenuPath, false, 0)]
        static void Toggle() => EditorPrefs.SetBool(Key, !Enabled);

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }
    }
}
