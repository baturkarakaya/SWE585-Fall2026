using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Swe585.Siege
{
    public static class SiegeBenchmarkScene
    {
        private const string ScenePath = "Assets/Scenes/SiegeBenchmark.unity";
        private const string MaterialFolder = "Assets/SiegeBenchmark/Materials";

        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SetUpCamera();
            SetUpGroundAndLight();

            var benchmark = new GameObject("Siege Benchmark").AddComponent<SiegeBenchmark>();
            var serialized = new SerializedObject(benchmark);
            serialized.FindProperty("wallMaterial").objectReferenceValue =
                GetMaterial("Wall", new Color(0.57f, 0.45f, 0.32f));
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            Selection.activeGameObject = benchmark.gameObject;
        }


        private static void SetUpCamera()
        {
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.gameObject.AddComponent<AudioListener>();
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(11f, 7f, -15f);
            camera.transform.LookAt(new Vector3(0f, 2.5f, -2f));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.28f, 0.36f, 0.45f);
        }

        private static void SetUpGroundAndLight()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, -0.5f, -2f);
            ground.transform.localScale = new Vector3(32f, 1f, 32f);
            ground.GetComponent<Renderer>().sharedMaterial =
                GetMaterial("Ground", new Color(0.25f, 0.32f, 0.21f));

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
            light.intensity = 1.25f;
        }

        private static Material GetMaterial(string name, Color color)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
            {
                AssetDatabase.CreateFolder("Assets/SiegeBenchmark", "Materials");
            }

            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
                AssetDatabase.CreateAsset(material, path);
            }

            return material;
        }
    }
}
