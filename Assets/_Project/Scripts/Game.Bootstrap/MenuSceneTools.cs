#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Game.Config;

namespace GorodTD.EditorTools
{
    /// <summary>
    /// Служебные операции со сценой главного меню (меню GorodTD → Сцены).
    /// Создаёт сцену MainMenu (камера с однотонным фоном + объект с MainMenuController)
    /// и ставит её первой в Build Settings, чтобы билд запускался с меню.
    /// </summary>
    public static class MenuSceneTools
    {
        private const string ScenesFolder = "Assets/_Project/Scenes";
        private const string MenuSceneName = "MainMenu";
        private const string MenuScenePath = ScenesFolder + "/" + MenuSceneName + ".unity";

        [MenuItem("GorodTD/Сцены/Создать сцену главного меню")]
        public static void CreateMenuScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EnsureFolder(ScenesFolder);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.09f, 0.11f);
            camGo.AddComponent<AudioListener>();

            var menuGo = new GameObject("MainMenu");
            var menu = menuGo.AddComponent<Game.UI.MainMenuController>();

            // Если конфиг меню уже лежит в проекте — подставляем его сразу.
            string configPath = FindMainMenuConfigPath();
            if (!string.IsNullOrEmpty(configPath))
                menu.config = AssetDatabase.LoadAssetAtPath<MainMenuConfig>(configPath);

            EditorSceneManager.SaveScene(scene, MenuScenePath);
            AssetDatabase.Refresh();

            EnsureMenuFirst();

            Selection.activeGameObject = menuGo;
            Debug.Log("[MenuSceneTools] Сцена меню создана: " + MenuScenePath);
        }

        [MenuItem("GorodTD/Сцены/Порядок сцен: меню первым")]
        public static void EnsureMenuFirst()
        {
            string menuPath = FindScenePath(MenuSceneName);

            if (string.IsNullOrEmpty(menuPath))
            {
                Debug.LogWarning("[MenuSceneTools] Сцена " + MenuSceneName +
                                 " не найдена. Сначала: GorodTD → Сцены → Создать сцену главного меню.");
                return;
            }

            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(menuPath, true)
            };

            var existing = EditorBuildSettings.scenes;

            for (int i = 0; i < existing.Length; i++)
            {
                if (string.IsNullOrEmpty(existing[i].path)) continue;
                if (string.Equals(existing[i].path, menuPath, System.StringComparison.OrdinalIgnoreCase)) continue;
                scenes.Add(existing[i]);
            }

            if (scenes.Count < 2)
            {
                Debug.LogWarning("[MenuSceneTools] В Build Settings только меню: добавьте сцену game, " +
                                 "иначе кнопка «Начать игру» не найдёт сцену.");
            }

            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log("[MenuSceneTools] Build Settings: меню на позиции 0, сцен всего " + scenes.Count);
        }

        [MenuItem("GorodTD/Меню/Создать конфиг главного меню")]
        public static void CreateMainMenuConfig()
        {
            string folder = "Assets/_Project/Configs";
            EnsureFolder(folder);

            string path = folder + "/MainMenuConfig.asset";
            var existing = AssetDatabase.LoadAssetAtPath<MainMenuConfig>(path);

            if (existing == null)
            {
                existing = ScriptableObject.CreateInstance<MainMenuConfig>();
                AssetDatabase.CreateAsset(existing, path);
                AssetDatabase.SaveAssets();
                Debug.Log("[MenuSceneTools] Конфиг меню создан: " + path);
            }
            else
            {
                Debug.Log("[MenuSceneTools] Конфиг меню уже есть: " + path);
            }

            Selection.activeObject = existing;
        }

        private static string FindMainMenuConfigPath()
        {
            string[] guids = AssetDatabase.FindAssets("t:MainMenuConfig");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!string.IsNullOrEmpty(path)) return path;
            }

            return null;
        }

        [MenuItem("GorodTD/Меню/Подставить конфиг в открытую сцену")]
        public static void AssignConfigInOpenScene()
        {
            string configPath = FindMainMenuConfigPath();

            if (string.IsNullOrEmpty(configPath))
            {
                Debug.LogWarning("[MenuSceneTools] MainMenuConfig не найден. " +
                                 "Сначала: GorodTD → Меню → Создать конфиг главного меню.");
                return;
            }

            var config = AssetDatabase.LoadAssetAtPath<MainMenuConfig>(configPath);
            if (config == null) return;

            var menus = Resources.FindObjectsOfTypeAll<Game.UI.MainMenuController>();
            int assigned = 0;

            for (int i = 0; i < menus.Length; i++)
            {
                var menu = menus[i];
                if (menu == null) continue;
                if (!menu.gameObject.scene.IsValid()) continue; // только объекты сцен, не префабы

                menu.config = config;
                EditorUtility.SetDirty(menu);
                EditorSceneManager.MarkSceneDirty(menu.gameObject.scene);
                assigned++;
            }

            if (assigned == 0)
                Debug.LogWarning("[MenuSceneTools] В открытой сцене нет объекта с MainMenuController.");
            else
                Debug.Log("[MenuSceneTools] Конфиг меню подставлен в MainMenuController: " + assigned);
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

        private static string FindScenePath(string sceneName)
        {
            string[] guids = AssetDatabase.FindAssets(sceneName + " t:Scene");
            string fallback = null;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;

                string name = Path.GetFileNameWithoutExtension(path);

                if (string.Equals(name, sceneName, System.StringComparison.Ordinal)) return path;

                if (fallback == null &&
                    string.Equals(name, sceneName, System.StringComparison.OrdinalIgnoreCase))
                    fallback = path;
            }

            return fallback;
        }
    }
}
#endif
