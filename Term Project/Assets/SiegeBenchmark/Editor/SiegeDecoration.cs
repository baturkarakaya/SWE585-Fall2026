using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Swe585.Siege
{
    internal static class SiegeDecoration
    {
        private const string Castle = "Assets/Advance Studios/Medieval Castle/Prefabs/";
        private const string City = "Assets/Polylised - Medieval Desert City/Prefabs/prefab_unique_buildings/";
        private const string Armory = "Assets/Daniel Mistage/Stylized Fantasy Armory/Prefabs/";
        private const string Materials = "Assets/SiegeBenchmark/Materials";
        private const string RootName = "Siege Scenery";

        private static void Place()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Castle scenery", "Exit Play Mode first.", "OK");
                return;
            }

            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.path != "Assets/Scenes/SiegeBenchmark.unity")
            {
                EditorUtility.DisplayDialog("Castle scenery", "Open the SiegeBenchmark scene first.", "OK");
                return;
            }

            var existing = GameObject.Find(RootName);
            if (existing != null)
            {
                Selection.activeGameObject = existing;
                return;
            }

            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Place castle scenery");
            Add(root.transform, Castle + "Tower A.prefab", "West Tower", -7.4f, 0.6f, 9f);
            Add(root.transform, Castle + "Tower A.prefab", "East Tower", 7.4f, 0.6f, 9f);
            Add(root.transform, Castle + "Wall.prefab", "West Curtain Wall", -12f, 0.6f, 6f, 8f);
            Add(root.transform, Castle + "Wall.prefab", "East Curtain Wall", 12f, 0.6f, 6f, 8f);
            Add(root.transform, Castle + "House A.prefab", "West House", -6f, 7f, 8f);
            Add(root.transform, Castle + "House B.prefab", "East House", 5f, 9f, 9f);
            Add(root.transform, City + "church_a.prefab", "City Church", -0.5f, 13f, 12f);
            Add(root.transform, Armory + "Decorative Props/Barrel/Barrel.001.prefab",
                "Supply Barrel", -2.5f, -8.5f, 1.1f);

            var camera = Camera.main;
            if (camera != null && camera.gameObject.scene == scene)
            {
                Undo.RecordObjects(new Object[] { camera, camera.transform }, "Frame castle scenery");
                camera.transform.position = new Vector3(8f, 7f, -21f);
                camera.transform.LookAt(new Vector3(0f, 3.5f, 1.5f));
                camera.backgroundColor = new Color(0.49f, 0.62f, 0.73f);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = root;
        }

        private static void Add(Transform parent, string path, string label,
            float x, float z, float height, float width = 0)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning($"Castle scenery could not find {path}");
                return;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = label;
            // These props supply visuals only. The benchmark keeps its own collision geometry.
            foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
            foreach (var body in instance.GetComponentsInChildren<Rigidbody>(true))
                Object.DestroyImmediate(body);
            foreach (var behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null)
                    Object.DestroyImmediate(behaviour);

            var renderers = instance.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0)
            {
                Debug.LogWarning($"Castle scenery found no mesh renderer on {path}");
                Object.DestroyImmediate(instance);
                return;
            }

            var bounds = GetBounds(renderers);
            var scale = instance.transform.localScale * (height / Mathf.Max(0.01f, bounds.size.y));
            if (width > 0)
                scale.x = instance.transform.localScale.x * width / Mathf.Max(0.01f, bounds.size.x);
            instance.transform.localScale = scale;
            bounds = GetBounds(renderers);
            instance.transform.position += new Vector3(x - bounds.center.x, -bounds.min.y, z - bounds.center.z);

            foreach (var renderer in renderers)
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = GetUrpMaterial(materials[i]);
                renderer.sharedMaterials = materials;
            }
        }

        private static Bounds GetBounds(MeshRenderer[] renderers)
        {
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        internal static Material GetUrpMaterial(Material source)
        {
            if (source == null || (source.shader != null &&
                source.shader.name.StartsWith("Universal Render Pipeline/")))
                return source;
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long localId))
                return source;

            if (!AssetDatabase.IsValidFolder(Materials))
                AssetDatabase.CreateFolder("Assets/SiegeBenchmark", "Materials");
            string path = $"{Materials}/Scenery-{guid}-{localId}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;

            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor")
                : source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
            string textureProperty = source.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
            if (source.HasProperty(textureProperty))
            {
                material.SetTexture("_BaseMap", source.GetTexture(textureProperty));
                material.SetTextureScale("_BaseMap", source.GetTextureScale(textureProperty));
                material.SetTextureOffset("_BaseMap", source.GetTextureOffset(textureProperty));
            }
            material.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
