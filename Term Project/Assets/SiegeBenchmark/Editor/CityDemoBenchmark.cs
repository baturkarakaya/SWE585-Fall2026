using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Swe585.Siege
{
    internal static class CityDemoBenchmark
    {
        private const string Demo = "Assets/Polylised - Medieval Desert City/Demo/Demo_01.unity";
        private const string Output = "Assets/Scenes/PolylisedSiegeBenchmark.unity";
        private const string SeaPath = "Assets/SiegeBenchmark/Materials/PolylisedSea.mat";

        [MenuItem("SWE 585/Open Polylised City Benchmark")]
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
            var wallGroup = GameObject.Find("walls_segment_14");
            var wall = wallGroup == null ? null : wallGroup.transform.Find("castle_wall_15m");
            var camera = Camera.main;
            if (wall == null || camera == null)
            {
                Debug.LogError("The Polylised demo is missing its north wall segment or main camera.");
                return;
            }

            var wallRenderers = wall.GetComponentsInChildren<MeshRenderer>();
            if (wallRenderers.Length == 0)
            {
                Debug.LogError("The Polylised demo wall has no renderers.");
                return;
            }

            var bounds = wallRenderers[0].bounds;
            foreach (var renderer in wallRenderers.Skip(1))
                bounds.Encapsulate(renderer.bounds);
            var wallMaterial = SiegeDecoration.GetUrpMaterial(wallRenderers[0].sharedMaterial);
            var segments = wallGroup.transform.Cast<Transform>()
                .Where(segment => segment.name.StartsWith("castle_wall_15m") ||
                    segment.name.StartsWith("castle_wall_2,5m")).ToArray();
            foreach (var segment in segments)
                segment.gameObject.SetActive(false);

            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var child in root.GetComponentsInChildren<Transform>())
                    if (child.name.Equals("sky", System.StringComparison.OrdinalIgnoreCase) ||
                        child.name.Equals("sea", System.StringComparison.OrdinalIgnoreCase))
                        child.gameObject.SetActive(false);
                foreach (var collider in root.GetComponentsInChildren<Collider>())
                    collider.enabled = false;
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
                {
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        materials[i] = SiegeDecoration.GetUrpMaterial(materials[i]);
                    renderer.sharedMaterials = materials;
                }
            }

            var target = new Vector3(bounds.min.x + 25f, bounds.min.y, bounds.max.z - 0.35f);
            var benchmark = new GameObject("Siege Benchmark").AddComponent<SiegeBenchmark>();
            benchmark.transform.SetPositionAndRotation(target, Quaternion.Euler(0f, 180f, 0f));
            var settings = new SerializedObject(benchmark);
            settings.FindProperty("columns").intValue = 80;
            settings.FindProperty("wallWidth").floatValue = 50f;
            settings.FindProperty("wallHeight").floatValue = bounds.size.y;
            settings.FindProperty("wallMaterial").objectReferenceValue = wallMaterial;
            settings.ApplyModifiedPropertiesWithoutUndo();

            // A flat collider gives the experiment a consistent landing surface.
            var floor = new GameObject("Benchmark Ground").AddComponent<BoxCollider>();
            floor.transform.position = target + Vector3.down * 0.5f;
            floor.size = new Vector3(90f, 1f, 70f);

            EditorSceneManager.SaveScene(scene, Output);
            FitWideWall();
            ApplyCoastalView();
            Selection.activeGameObject = benchmark.gameObject;
        }

        [MenuItem("SWE 585/Fit Polylised Wall To Demo")]
        private static void FitWideWall()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var benchmark = Object.FindFirstObjectByType<SiegeBenchmark>();
            var wallGroup = GameObject.Find("walls_segment_14");
            if (scene.path != Output || benchmark == null || wallGroup == null)
                return;

            var segments = wallGroup.transform.Cast<Transform>()
                .Where(segment => segment.name.StartsWith("castle_wall_15m") ||
                    segment.name.StartsWith("castle_wall_2,5m")).ToArray();
            var meshes = segments.SelectMany(segment => segment.GetComponentsInChildren<MeshFilter>(true))
                .Where(filter => filter.sharedMesh != null).ToArray();
            if (segments.Length != 5 || meshes.Length == 0)
            {
                Debug.LogError("The five original Polylised wall modules were not found.");
                return;
            }

            // Measure the inactive original meshes instead of inferring their position from prefab pivots.
            var bounds = new Bounds(meshes[0].transform.TransformPoint(meshes[0].sharedMesh.bounds.center),
                Vector3.zero);
            foreach (var mesh in meshes)
            {
                var local = mesh.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3((corner & 1) == 0 ? local.min.x : local.max.x,
                        (corner & 2) == 0 ? local.min.y : local.max.y,
                        (corner & 4) == 0 ? local.min.z : local.max.z);
                    bounds.Encapsulate(mesh.transform.TransformPoint(point));
                }
            }

            var target = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            Undo.RecordObject(benchmark.transform, "Fit wall to city");
            benchmark.transform.position = target;
            var settings = new SerializedObject(benchmark);
            settings.FindProperty("wallWidth").floatValue = bounds.size.x;
            settings.FindProperty("wallHeight").floatValue = bounds.size.y;
            settings.FindProperty("rows").intValue = 24;
            settings.FindProperty("wallDepth").floatValue = bounds.size.z;
            settings.FindProperty("depthLayers").intValue = 7;
            settings.FindProperty("staggerBrickRows").boolValue = true;
            settings.FindProperty("fragmentLaunchVelocity").vector3Value = new Vector3(0f, 1.2f, -5f);
            settings.ApplyModifiedProperties();

            var floor = GameObject.Find("Benchmark Ground");
            if (floor != null)
            {
                Undo.RecordObject(floor.transform, "Fit benchmark ground");
                floor.transform.position = target + Vector3.down * 0.5f;
            }

            var camera = Camera.main;
            if (camera != null)
            {
                Undo.RecordObject(camera.transform, "Frame fitted wall");
                camera.transform.position = target + new Vector3(-16f, 21f, 51f);
                camera.transform.LookAt(target + new Vector3(-4f, 9f, -1f));
                camera.fieldOfView = 54f;
            }

            EditorSceneManager.SaveScene(scene);
            Debug.Log($"Polylised wall fitted to {bounds.center}, size {bounds.size}.");
        }

        private static void ApplyCoastalView()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var camera = Camera.main;
            var benchmark = Object.FindFirstObjectByType<SiegeBenchmark>();
            if (scene.path != Output || camera == null || benchmark == null)
            {
                Debug.LogWarning("Open the Polylised City Benchmark first.");
                return;
            }

            var sea = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MeshRenderer>(true))
                .FirstOrDefault(renderer => renderer.name.Equals("sea", System.StringComparison.OrdinalIgnoreCase));
            if (sea != null)
            {
                var water = AssetDatabase.LoadAssetAtPath<Material>(SeaPath);
                if (water == null)
                {
                    water = new Material(Shader.Find("Universal Render Pipeline/Lit"))
                        { color = new Color(0.10f, 0.46f, 0.60f) };
                    water.SetFloat("_Smoothness", 0.75f);
                    AssetDatabase.CreateAsset(water, SeaPath);
                }
                sea.sharedMaterial = water;
                sea.shadowCastingMode = ShadowCastingMode.Off;
                sea.gameObject.SetActive(true);
            }

            var target = benchmark.transform.position;
            camera.transform.position = target + new Vector3(-16f, 21f, 51f);
            camera.transform.LookAt(target + new Vector3(-4f, 9f, -1f));
            camera.fieldOfView = 54f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.45f, 0.70f, 0.86f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.75f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.58f, 0.60f, 0.62f);
            RenderSettings.ambientGroundColor = new Color(0.42f, 0.34f, 0.26f);
            if (RenderSettings.sun != null)
            {
                RenderSettings.sun.transform.rotation = Quaternion.Euler(40f, 225f, 0f);
                RenderSettings.sun.color = new Color(1f, 0.94f, 0.83f);
                RenderSettings.sun.intensity = 1.45f;
                RenderSettings.sun.shadows = LightShadows.Soft;
                RenderSettings.sun.shadowStrength = 0.75f;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("SWE 585/Open Polylised City Benchmark", true)]
        [MenuItem("SWE 585/Fit Polylised Wall To Demo", true)]
        private static bool ValidateOpen()
        {
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }
    }
}
