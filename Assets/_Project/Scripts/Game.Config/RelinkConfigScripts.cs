#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GorodTD.EditorTools
{
    /// <summary>
    /// Переподключает m_Script у .asset-файлов конфигов.
    /// Правило Unity: класс ScriptableObject должен лежать в файле с тем же именем —
    /// иначе ассет грузится как «Missing script», а поля-ссылки в билде становятся пустыми.
    /// Скрипт находит для каждого .asset одноимённый .cs и подменяет GUID прямо в YAML,
    /// поэтому значения полей сохраняются.
    /// Класть в Assets/Editor/. Меню: GorodTD → Переподключить скрипты конфигов.
    /// </summary>
    public static class RelinkConfigScripts
    {
        private const string Root = "Assets/_Project/Configs";

        [MenuItem("GorodTD/Переподключить скрипты конфигов")]
        public static void RunFromMenu()
        {
            bool go = EditorUtility.DisplayDialog(
                "Переподключение скриптов",
                "Пройти по всем .asset в " + Root + " и подставить скрипт по имени файла?\n" +
                "Значения полей сохраняются, меняется только ссылка m_Script.",
                "Да", "Отмена");

            if (!go) return;

            RelinkAll();
        }

        public static void RelinkAll()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string absRoot = Path.Combine(projectRoot, Root.Replace('/', Path.DirectorySeparatorChar));

            if (!Directory.Exists(absRoot))
            {
                Debug.LogError("[Relink] Нет папки " + Root + " (путь: " + absRoot + ")");
                return;
            }

            string[] files = Directory.GetFiles(absRoot, "*.asset", SearchOption.AllDirectories);

            int fixedCount = 0;
            int okCount = 0;
            int failed = 0;

            for (int i = 0; i < files.Length; i++)
            {
                string abs = files[i];
                string assetPath = ToProjectPath(projectRoot, abs);
                string className = Path.GetFileNameWithoutExtension(abs);

                string scriptPath = FindScript(className);

                if (scriptPath == null)
                {
                    Debug.LogWarning("[Relink] Нет скрипта «" + className + ".cs» для ассета " + assetPath);
                    failed++;
                    continue;
                }

                string targetGuid = AssetDatabase.AssetPathToGUID(scriptPath);
                string text = File.ReadAllText(abs, Encoding.UTF8);
                string currentGuid = ReadScriptGuid(text);

                if (currentGuid == targetGuid)
                {
                    okCount++;
                    continue;
                }

                string patched = ReplaceScriptGuid(text, targetGuid);

                if (patched == null)
                {
                    Debug.LogWarning("[Relink] В ассете нет строки m_Script с guid: " + assetPath);
                    failed++;
                    continue;
                }

                File.WriteAllText(abs, patched, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

                Debug.Log("[Relink] " + assetPath + " → " + scriptPath);
                fixedCount++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[Relink] Итог: исправлено " + fixedCount + ", уже верных " + okCount +
                      ", проблем " + failed + ".");

            if (failed > 0)
                EditorUtility.DisplayDialog("Переподключение скриптов",
                    "Часть ассетов не удалось переподключить: " + failed + ". Смотрите Console.", "OK");
        }

        private static string FindScript(string className)
        {
            string[] guids = AssetDatabase.FindAssets("t:MonoScript " + className);

            string fallback = null;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);

                if (!path.EndsWith("/" + className + ".cs", StringComparison.OrdinalIgnoreCase)) continue;

                // Проверяем, что скрипт действительно описывает класс с этим именем,
                // а не одноимённый файл из другого места.
                var mono = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                var type = mono != null ? mono.GetClass() : null;

                if (type != null && type.Name == className)
                    return path;

                if (fallback == null) fallback = path;
            }

            return fallback;
        }

        private static string ReadScriptGuid(string text)
        {
            int start, end;

            if (!LocateGuid(text, out start, out end)) return null;

            return text.Substring(start, end - start);
        }

        private static string ReplaceScriptGuid(string text, string newGuid)
        {
            int start, end;

            if (!LocateGuid(text, out start, out end)) return null;

            return text.Substring(0, start) + newGuid + text.Substring(end);
        }

        /// <summary>Находит границы 32-символьного guid в строке m_Script.</summary>
        private static bool LocateGuid(string text, out int start, out int end)
        {
            start = -1;
            end = -1;

            int scriptIndex = text.IndexOf("m_Script:", StringComparison.Ordinal);
            if (scriptIndex < 0) return false;

            int guidIndex = text.IndexOf("guid:", scriptIndex, StringComparison.Ordinal);
            if (guidIndex < 0) return false;

            int i = guidIndex + 5;

            while (i < text.Length && text[i] == ' ') i++;

            start = i;

            while (i < text.Length && IsHex(text[i])) i++;

            end = i;

            return end - start == 32;
        }

        private static bool IsHex(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        private static string ToProjectPath(string projectRoot, string absolute)
        {
            string rel = absolute.Substring(projectRoot.Length);
            return rel.TrimStart(Path.DirectorySeparatorChar, '/').Replace('\\', '/');
        }
    }
}
#endif
