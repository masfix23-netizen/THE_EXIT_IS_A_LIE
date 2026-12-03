using UnityEngine;

namespace FindTheExit
{
    /// <summary>
    /// Marks the automatic "next loop" copy of the level. It's rebuilt from your level every time you
    /// press Play or save the scene, so don't edit it: edit the real level instead.
    /// </summary>
    [DisallowMultipleComponent]
    public class LevelLoopCopy : MonoBehaviour
    {
        [HideInInspector] public string sourceSignature;
    }
}
