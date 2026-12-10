// One-shot helper: if Builds/run_make.txt exists when Unity reloads scripts, delete it and run
// Embr > Holiday > Make First Ave Christmas once. Does nothing otherwise. Lets Claude start a build
// from outside the editor; safe to delete.
#if UNITY_EDITOR
using System.IO;
using UnityEditor;

[InitializeOnLoad]
static class HolidayAutoRun
{
    const string Trigger = "Builds/run_make.txt";

    static HolidayAutoRun()
    {
        EditorApplication.delayCall += () =>
        {
            if (!File.Exists(Trigger)) return;
            File.Delete(Trigger);
            UnityEngine.Debug.Log("[Holiday] Trigger file found: running Make First Ave Christmas.");
            HolidayMapTools.MakeAndBuild();
        };
    }
}
#endif
