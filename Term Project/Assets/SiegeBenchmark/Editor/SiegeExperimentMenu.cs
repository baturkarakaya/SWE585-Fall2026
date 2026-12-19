using UnityEditor;
using UnityEngine;

namespace Swe585.Siege
{
    internal static class SiegeExperimentMenu
    {
        [MenuItem("SWE 585/Add Experiment Runner To Scene")]
        private static void AddRunner()
        {
            var existing = Object.FindFirstObjectByType<SiegeExperimentRunner>();
            if (existing != null)
            {
                Selection.activeGameObject = existing.gameObject;
                Debug.Log("SiegeExperimentRunner already exists in the active scene.", existing);
                return;
            }

            var benchmark = Object.FindFirstObjectByType<SiegeBenchmark>();
            if (benchmark == null)
            {
                Debug.LogError("No SiegeBenchmark found in the active scene.");
                return;
            }

            var runnerObj = new GameObject("Siege Experiment Runner");
            var runner = runnerObj.AddComponent<SiegeExperimentRunner>();
            var so = new SerializedObject(runner);
            so.FindProperty("benchmark").objectReferenceValue = benchmark;
            so.ApplyModifiedPropertiesWithoutUndo();
            Undo.RegisterCreatedObjectUndo(runnerObj, "Add Siege Experiment Runner");
            Selection.activeGameObject = runnerObj;
            Debug.Log("Added Siege Experiment Runner to scene. Press Play to run the automated suite.", runnerObj);
        }
    }
}
