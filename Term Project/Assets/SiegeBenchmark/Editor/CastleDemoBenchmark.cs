using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Swe585.Siege
{
    internal static class CastleDemoBenchmark
    {
        private const string Demo = "Assets/Advance Studios/Medieval Castle/Scenes/Demo.unity";
        private const string Output = "Assets/Scenes/CastleSiegeBenchmark.unity";
        private const string StonePath = "Assets/SiegeBenchmark/Materials/DemoWallStone.mat";
        private const string StoneTexture = "Assets/Advance Studios/Medieval Castle/Art/Textures/CastleWallTexture.png";

        private static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Output) != null)
            {
                EditorSceneManager.OpenScene(Output);
                return;
            }

            var scene = EditorSceneManager.OpenScene(Demo);
            var roots = scene.GetRootGameObjects();
            var castle = roots.Single(item => item.name == "Castle");
            var ground = roots.Single(item => item.name == "Plane");
            var camera = roots.Select(item => item.GetComponent<Camera>()).First(item => item != null);
            var segments = castle.GetComponentsInChildren<Transform>().Where(item =>
                item.name == "Wall (6)" || item.name == "Wall (7)" || item.name == "Wall (8)").ToArray();
            if (segments.Length != 3)
            {
                Debug.LogError("The castle demo layout has changed. Expected front wall segments 6, 7 and 8.");
                return;
            }

            // The three 2 m demo modules become the 12 m benchmark opening at this scale.
            castle.transform.localScale *= 2f;
            var target = segments.Aggregate(Vector3.zero, (sum, item) => sum + item.position) / segments.Length;
            target.y = ground.transform.position.y;
            foreach (var segment in segments)
                segment.gameObject.SetActive(false);
            foreach (var collider in castle.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;

            foreach (var root in roots)
            {
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
                {
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        materials[i] = SiegeDecoration.GetUrpMaterial(materials[i]);
                    renderer.sharedMaterials = materials;
                }
            }

            var stone = AssetDatabase.LoadAssetAtPath<Material>(StonePath);
            if (stone == null)
            {
                stone = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = Color.white };
                stone.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(StoneTexture));
                stone.SetTextureScale("_BaseMap", new Vector2(0.17f, 0.17f));
                stone.SetTextureOffset("_BaseMap", new Vector2(0.56f, 0.06f));
                stone.SetFloat("_Smoothness", 0.1f);
                AssetDatabase.CreateAsset(stone, StonePath);
            }

            var benchmark = new GameObject("Siege Benchmark").AddComponent<SiegeBenchmark>();
            benchmark.transform.position = target;
            var settings = new SerializedObject(benchmark);
            settings.FindProperty("wallMaterial").objectReferenceValue = stone;
            settings.ApplyModifiedPropertiesWithoutUndo();

            camera.transform.position = target + new Vector3(-9f, 12f, -25f);
            camera.transform.LookAt(target + new Vector3(0f, 4f, 5f));
            camera.fieldOfView = 57f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.57f, 0.67f, 0.76f);
            foreach (var root in roots)
            {
                var light = root.GetComponent<Light>();
                if (light != null && light.type == LightType.Directional)
                    light.transform.rotation = Quaternion.Euler(42f, 18f, 0f);
            }

            EditorSceneManager.SaveScene(scene, Output);
            Selection.activeGameObject = benchmark.gameObject;
        }

    }
}
