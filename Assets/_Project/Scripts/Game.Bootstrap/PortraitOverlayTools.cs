#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using Game.Config;

namespace GorodTD.EditorTools
{
    /// <summary>
    /// Меню GorodTD → Ориентация. Создаёт ассет PortraitOverlayConfig в
    /// Assets/_Project/Resources — оттуда его читает плашка «поверните телефон»
    /// и в APK, и в WebGL (Resources.Load).
    /// </summary>
    public static class PortraitOverlayTools
    {
        private const string ResourcesFolder = "Assets/_Project/Resources";
        private const string ConfigPath = ResourcesFolder + "/PortraitOverlayConfig.asset";

        [MenuItem("GorodTD/Ориентация/Создать конфиг портретной плашки")]
        public static void CreateConfig()
        {
            EnsureFolder(ResourcesFolder);

            var asset = AssetDatabase.LoadAssetAtPath<PortraitOverlayConfig>(ConfigPath);

            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<PortraitOverlayConfig>();
                AssetDatabase.CreateAsset(asset, ConfigPath);
                AssetDatabase.SaveAssets();
                Debug.Log("[PortraitOverlayTools] Конфиг плашки создан: " + ConfigPath);
            }
            else
            {
                Debug.Log("[PortraitOverlayTools] Конфиг плашки уже есть: " + ConfigPath);
            }

            Selection.activeObject = asset;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string[] parts = path.Split('/');
            string current = parts[0];

            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
#endif
