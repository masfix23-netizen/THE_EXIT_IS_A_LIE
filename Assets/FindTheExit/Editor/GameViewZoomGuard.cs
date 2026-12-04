using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace FindTheExit.EditorTools
{
    /// <summary>
    /// The Game view has its own zoom (the "Scale" slider at the top, also changed by the mouse wheel over it).
    /// The game uses the mouse wheel to switch inventory slots, which can zoom the Game view in by accident and make
    /// the camera look zoomed in. While in Play mode this puts the Game view back to its normal size.
    /// It only touches the editor's Game window, never the game itself.
    /// </summary>
    [InitializeOnLoad]
    static class GameViewZoomGuard
    {
        static readonly System.Type GameViewType;
        static readonly FieldInfo ZoomAreaField, DefaultScaleField;
        static readonly MethodInfo SnapZoom;
        static PropertyInfo scaleProp;
        static bool broken;

        static GameViewZoomGuard()
        {
            const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            GameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (GameViewType == null) return;
            ZoomAreaField = GameViewType.GetField("m_ZoomArea", F);
            DefaultScaleField = GameViewType.GetField("m_defaultScale", F);
            SnapZoom = GameViewType.GetMethod("SnapZoom", F, null, new[] { typeof(float) }, null);
            if (ZoomAreaField == null || SnapZoom == null) return;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (broken || !EditorApplication.isPlaying) return;
            try
            {
                foreach (var w in Resources.FindObjectsOfTypeAll(GameViewType))
                {
                    var zoomArea = ZoomAreaField.GetValue(w);
                    if (zoomArea == null) continue;
                    if (scaleProp == null) scaleProp = zoomArea.GetType().GetProperty("scale", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (scaleProp == null) { broken = true; return; }
                    float scale = ((Vector2)scaleProp.GetValue(zoomArea)).y;
                    float normal = DefaultScaleField != null ? (float)DefaultScaleField.GetValue(w) : 1f;
                    if (normal <= 0f) normal = 1f;
                    if (scale > normal + 0.01f)
                    {
                        SnapZoom.Invoke(w, new object[] { normal });
                        ((EditorWindow)w).Repaint();
                    }
                }
            }
            catch (System.Exception e)
            {
                broken = true;   // Unity changed its internals: just stop, never get in the way.
                Debug.Log("[Find The Exit] Game view zoom guard switched off: " + e.Message);
            }
        }
    }
}
