#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GorodTD.EditorTools
{
    /// <summary>
    /// Ищет причину «в билде конфиги пустые, а в редакторе на месте».
    /// Проверяет: сцены в Build Settings, все ассеты ConfigRoot и BuildingCatalog,
    /// ссылки на пять конфигов, папки Editor / «~», Asset Bundle, несохранённые ассеты,
    /// а также свежесть файла сборки относительно правок ассетов.
    /// Отчёт пишется в diag_configs.txt рядом с папкой Assets.
    /// Класть в Assets/Editor/.
    /// </summary>
    public static class ConfigAudit
    {
        private static readonly string[] FiveFields =
        {
            "mapGenConfig", "roadConfig", "viewConfig", "ruleConfig", "economyConfig"
        };

        /// <summary>Ожидаемый тип для каждого поля: имя совпадает с именем файла скрипта.</summary>
        private static readonly string[] FiveTypes =
        {
            "MapGenConfig", "RoadConfig", "ViewConfig", "RuleConfig", "EconomyConfig"
        };

        private static readonly StringBuilder Log = new StringBuilder();
        private static int _errors;
        private static int _warnings;

        [MenuItem("GorodTD/Аудит конфигов")]
        public static void RunFromMenu()
        {
            bool ok = Run(false);

            EditorUtility.DisplayDialog(
                "Аудит конфигов",
                ok
                    ? "Ошибок нет. Отчёт: diag_configs.txt рядом с папкой Assets."
                    : "Найдено ошибок: " + _errors + ". Смотрите Console и diag_configs.txt.",
                "OK");
        }

        /// <summary>Возвращает true, если критических ошибок нет.</summary>
        public static bool Run(bool abortBuild)
        {
            Log.Length = 0;
            _errors = 0;
            _warnings = 0;

            Line("=== Аудит конфигов GorodTD ===");
            Line("Время: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Line("Платформа: " + EditorUserBuildSettings.activeBuildTarget);

            AuditScenes();
            AuditCatalogs();
            AuditAssetScripts();
            AuditBootstraps();
            AuditSceneDependencies();
            AuditProjectSettings();
            AuditBuildFreshness();

            Line("");
            Line("Итог: ошибок " + _errors + ", предупреждений " + _warnings);

            string report = Log.ToString();
            Debug.Log(report);

            try
            {
                string projectRoot = Directory.GetParent(Application.dataPath).FullName;
                File.WriteAllText(Path.Combine(projectRoot, "diag_configs.txt"), report, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ConfigAudit] Не удалось записать diag_configs.txt: " + e.Message);
            }

            if (abortBuild && _errors > 0)
                throw new BuildFailedException(
                    "[ConfigAudit] Аудит конфигов: ошибок " + _errors + ". Подробности в Console и diag_configs.txt.");

            return _errors == 0;
        }

        private static void AuditScenes()
        {
            Line("");
            Line("--- Сцены в Build Settings ---");

            var scenes = EditorBuildSettings.scenes;

            if (scenes == null || scenes.Length == 0)
            {
                Fail("Build Settings пуст: ни одной сцены, билд соберётся без игры");
                return;
            }

            for (int i = 0; i < scenes.Length; i++)
                Line((scenes[i].enabled ? "[x] " : "[ ] ") + i + ": " + scenes[i].path);
        }

        private static void AuditCatalogs()
        {
            Line("");
            Line("--- ConfigRoot ---");

            string[] roots = AssetDatabase.FindAssets("t:ConfigRoot");

            if (roots.Length == 0)
            {
                Fail("В проекте нет ни одного ассета ConfigRoot");
            }
            else
            {
                for (int i = 0; i < roots.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(roots[i]);
                    Line("(" + (i + 1) + ") " + path + "  guid=" + roots[i]);

                    var root = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);

                    if (root == null)
                    {
                        Fail("  ассет не загрузился: " + path);
                        continue;
                    }

                    AuditFiveFields(root, "  ");
                }

                if (roots.Length > 1)
                    Warn("Ассетов ConfigRoot больше одного: сцена может ссылаться на другой экземпляр — " +
                         "сверьте путь в блоке GameBootstrap ниже.");
            }

            Line("");
            Line("--- BuildingCatalog ---");

            string[] catalogs = AssetDatabase.FindAssets("t:BuildingCatalog");

            if (catalogs.Length == 0)
            {
                Fail("В проекте нет ни одного ассета BuildingCatalog");
                return;
            }

            for (int i = 0; i < catalogs.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(catalogs[i]);
                Line("(" + (i + 1) + ") " + path);

                var catalog = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);

                if (catalog == null)
                {
                    Fail("  ассет не загрузился: " + path);
                    continue;
                }

                var so = new SerializedObject(catalog);
                var buildings = so.FindProperty("buildings");

                if (buildings == null || !buildings.isArray)
                {
                    Fail("  в BuildingCatalog нет массива buildings");
                    continue;
                }

                Line("  зданий: " + buildings.arraySize);

                if (buildings.arraySize == 0)
                    Fail("  список buildings пуст");

                for (int b = 0; b < buildings.arraySize; b++)
                {
                    var element = buildings.GetArrayElementAtIndex(b);
                    var value = element.objectReferenceValue;

                    if (value == null)
                    {
                        Fail("  buildings[" + b + "]: ПУСТО");
                        continue;
                    }

                    string assetPath = AssetDatabase.GetAssetPath(value);
                    Line("  buildings[" + b + "] " + value.name + " → " + assetPath);
                    CheckAssetPath(assetPath, "  buildings[" + b + "]");
                }
            }
        }

        /// <summary>
        /// Ловит «Missing script»: у каждого .asset должен резолвиться конкретный тип.
        /// null или базовый ScriptableObject означают, что m_Script ассета не подключён.
        /// </summary>
        private static void AuditAssetScripts()
        {
            Line("");
            Line("--- Скрипты у .asset в Assets/_Project/Configs ---");

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string absRoot = Path.Combine(projectRoot, Path.Combine("Assets", Path.Combine("_Project", "Configs")));

            if (!Directory.Exists(absRoot))
            {
                Warn("Нет папки Assets/_Project/Configs");
                return;
            }

            string[] files = Directory.GetFiles(absRoot, "*.asset", SearchOption.AllDirectories);
            Line("ассетов найдено: " + files.Length);

            int broken = 0;

            for (int i = 0; i < files.Length; i++)
            {
                string rel = files[i].Substring(projectRoot.Length);
                string assetPath = rel.TrimStart(Path.DirectorySeparatorChar, '/').Replace('\\', '/');

                Type type = AssetDatabase.GetMainAssetTypeAtPath(assetPath);
                string fileName = Path.GetFileNameWithoutExtension(files[i]);

                if (type == null || type == typeof(ScriptableObject))
                {
                    broken++;
                    Fail(assetPath + ": скрипт не подключён (Missing script). " +
                         "Класс должен лежать в файле с именем " + fileName + ".cs, " +
                         "затем меню GorodTD → Переподключить скрипты конфигов.");
                    continue;
                }

                Line("  " + assetPath + " → " + type.Name);
            }

            if (broken == 0)
                Line("  все ассеты с рабочим скриптом");
        }

        private static void AuditBootstraps()
        {
            Line("");
            Line("--- GameBootstrap в загруженных сценах ---");

            var behaviours = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
            int found = 0;

            for (int i = 0; i < behaviours.Length; i++)
            {
                var mb = behaviours[i];

                if (mb == null) continue;
                if (mb.GetType().Name != "GameBootstrap") continue;
                if (!mb.gameObject.scene.IsValid()) continue;

                found++;
                Line("Объект: " + mb.gameObject.scene.name + " / " + mb.gameObject.name +
                     (mb.gameObject.activeInHierarchy ? "" : "  (выключен)"));

                var so = new SerializedObject(mb);

                var cfg = so.FindProperty("config");
                var cat = so.FindProperty("catalog");

                if (cfg == null) Fail("  в GameBootstrap нет поля config");
                else CheckReference(cfg, "  config");

                if (cat == null) Fail("  в GameBootstrap нет поля catalog");
                else CheckReference(cat, "  catalog");
            }

            if (found == 0)
                Fail("GameBootstrap не найден в загруженных сценах: откройте сцену, которая идёт в сборку");
        }

        private static void AuditFiveFields(ScriptableObject root, string indent)
        {
            var so = new SerializedObject(root);

            for (int i = 0; i < FiveFields.Length; i++)
            {
                string field = FiveFields[i];
                var prop = so.FindProperty(field);

                if (prop == null)
                {
                    Fail(indent + field + ": поля нет в классе ConfigRoot");
                    continue;
                }

                var value = prop.objectReferenceValue;

                if (value == null)
                {
                    Fail(indent + field + ": ПУСТО в ассете");
                    continue;
                }

                string path = AssetDatabase.GetAssetPath(value);
                Line(indent + field + " → " + path + " (" + value.name + ")");
                CheckAssetPath(path, indent + field);

                string typeName = value.GetType().Name;
                Line(indent + "    тип объекта: " + typeName);

                if (typeName != FiveTypes[i])
                {
                    Fail(indent + field + ": скрипт не подключён — объект имеет тип «" + typeName +
                         "» вместо «" + FiveTypes[i] + "». В редакторе ссылка видна, в игре будет null. " +
                         "Лечение: класс должен лежать в файле " + FiveTypes[i] + ".cs, затем " +
                         "меню GorodTD → Переподключить скрипты конфигов.");
                }

                if (EditorUtility.IsDirty(value))
                    Warn(indent + field + ": ассет не сохранён на диск (dirty) — нажмите Ctrl+S");
            }
        }

        /// <summary>
        /// Главная проверка включения в билд: входит ли ассет в граф зависимостей сцены,
        /// которая реально собирается. Если нет — в билде ссылка станет пустой.
        /// </summary>
        private static void AuditSceneDependencies()
        {
            var scenes = EditorBuildSettings.scenes;

            if (scenes == null || scenes.Length == 0) return;

            var important = new List<string>();
            CollectImportantAssets(important);

            if (important.Count == 0) return;

            string bootstrapScript = FindScriptPath("GameBootstrap");

            Line("");
            Line("--- Зависимости сцен сборки ---");

            for (int i = 0; i < scenes.Length; i++)
            {
                if (!scenes[i].enabled || string.IsNullOrEmpty(scenes[i].path)) continue;

                string[] deps = AssetDatabase.GetDependencies(scenes[i].path, true);
                var included = new HashSet<string>(deps);

                Line("Сцена " + scenes[i].path + ": зависимостей " + deps.Length);

                // Сцена без GameBootstrap (главное меню и т.п.) конфигов не требует:
                // проверяем только сцены, где игра действительно собирается.
                if (!string.IsNullOrEmpty(bootstrapScript) && !included.Contains(bootstrapScript))
                {
                    Line("  сцена без GameBootstrap — ассеты конфигов ей не нужны");
                    continue;
                }

                for (int k = 0; k < important.Count; k++)
                {
                    if (included.Contains(important[k]))
                    {
                        Line("  [ok] " + important[k]);
                    }
                    else
                    {
                        Fail("  [НЕТ В ЗАВИСИМОСТЯХ] " + important[k] +
                             " — при таком графе ссылок ассет в билд не попадёт");
                    }
                }
            }
        }

        private static void CheckReference(SerializedProperty prop, string indent)
        {
            var value = prop.objectReferenceValue;

            if (value == null)
            {
                Fail(indent + ": ссылка пуста");
                return;
            }

            string path = AssetDatabase.GetAssetPath(value);

            if (string.IsNullOrEmpty(path))
            {
                Fail(indent + ": объект создан в памяти, а не сохранён как ассет → в билде будет пусто");
                return;
            }

            Line(indent + " → " + path + " (" + value.name + ")");
            CheckAssetPath(path, indent);

            if (EditorUtility.IsDirty(value))
                Warn(indent + ": ассет не сохранён на диск (dirty) — нажмите Ctrl+S");
        }

        private static void CollectImportantAssets(List<string> into)
        {
            string[] roots = AssetDatabase.FindAssets("t:ConfigRoot");

            for (int i = 0; i < roots.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(roots[i]);
                if (string.IsNullOrEmpty(path)) continue;

                AddUnique(into, path);

                var root = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (root == null) continue;

                var so = new SerializedObject(root);

                for (int f = 0; f < FiveFields.Length; f++)
                {
                    var prop = so.FindProperty(FiveFields[f]);
                    if (prop == null) continue;

                    var value = prop.objectReferenceValue;
                    if (value == null) continue;

                    string assetPath = AssetDatabase.GetAssetPath(value);
                    if (!string.IsNullOrEmpty(assetPath)) AddUnique(into, assetPath);
                }
            }

            string[] catalogs = AssetDatabase.FindAssets("t:BuildingCatalog");

            for (int i = 0; i < catalogs.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(catalogs[i]);
                if (!string.IsNullOrEmpty(path)) AddUnique(into, path);
            }
        }

        private static void AddUnique(List<string> list, string value)
        {
            if (!list.Contains(value)) list.Add(value);
        }

        /// <summary>Путь к MonoScript по имени файла (GameBootstrap и т.п.).</summary>
        private static string FindScriptPath(string scriptName)
        {
            string[] guids = AssetDatabase.FindAssets(scriptName + " t:MonoScript");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;
                if (Path.GetFileNameWithoutExtension(path) == scriptName) return path;
            }

            return null;
        }

        private static void CheckAssetPath(string path, string label)
        {
            if (string.IsNullOrEmpty(path))
            {
                Fail(label + ": ассет не является файлом проекта");
                return;
            }

            string norm = path.Replace('\\', '/');

            if (norm.Contains("/Editor/"))
                Fail(label + ": ассет лежит в папке Editor — в билд он не попадает, ссылка в билде станет пустой. " +
                            "Перенесите ассет в обычную папку (например Assets/_Project/Configs/).");

            string[] parts = norm.Split('/');

            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].EndsWith("~", StringComparison.Ordinal))
                {
                    Warn(label + ": в пути папка с «~» («" + parts[i] + "») — Unity её игнорирует");
                    break;
                }
            }

            if (norm.Contains("/Resources/"))
                Line(label + ": в Resources — попадёт в билд принудительно");

            var importer = AssetImporter.GetAtPath(norm);

            if (importer != null && !string.IsNullOrEmpty(importer.assetBundleName))
                Fail(label + ": назначен в Asset Bundle «" + importer.assetBundleName +
                            "» — из Player он исключён, ссылка в билде станет пустой. " +
                            "Снимите Bundle Name в инспекторе ассета.");
        }

        /// <summary>Ключевые строки ProjectSettings, влияющие на попадание типов и ассетов в билд.</summary>
        private static void AuditProjectSettings()
        {
            Line("");
            Line("--- ProjectSettings (сборка) ---");

            string settingsPath = Path.Combine(
                Directory.GetParent(Application.dataPath).FullName,
                Path.Combine("ProjectSettings", "ProjectSettings.asset"));

            try
            {
                if (File.Exists(settingsPath))
                {
                    string[] lines = File.ReadAllLines(settingsPath);

                    for (int i = 0; i < lines.Length; i++)
                    {
                        string t = lines[i].Trim();

                        if (t.StartsWith("managedStrippingLevel:") ||
                            t.StartsWith("stripEngineCode:") ||
                            t.StartsWith("scriptingBackend:") ||
                            t.StartsWith("apiCompatibilityLevel:") ||
                            t.StartsWith("useIL2CPP:"))
                        {
                            Line("  " + t);
                            LineFollowingValues(lines, i);
                        }
                    }

                    if (File.ReadAllText(settingsPath).Contains("stripEngineCode: 1"))
                    {
                        Warn("stripEngineCode включён: часть кода может вырезаться. Если вырежутся типы конфигов, " +
                             "ссылки в билде станут пустыми — поставьте Managed Stripping Level = Low или добавьте link.xml.");
                    }
                }
                else
                {
                    Warn("ProjectSettings.asset не найден: " + settingsPath);
                }
            }
            catch (Exception e)
            {
                Warn("Не удалось прочитать ProjectSettings.asset: " + e.Message);
            }

            try
            {
                string[] links = Directory.GetFiles(Application.dataPath, "link.xml", SearchOption.AllDirectories);
                Line("  link.xml: " + (links.Length > 0 ? string.Join(", ", links) : "нет"));
            }
            catch (Exception e)
            {
                Warn("Поиск link.xml не удался: " + e.Message);
            }
        }

        /// <summary>Печатает вложенные значения ключа из YAML ProjectSettings (они бывают на следующих строках).</summary>
        private static void LineFollowingValues(string[] lines, int keyIndex)
        {
            if (!lines[keyIndex].Trim().EndsWith(":")) return;

            int keyIndent = Indent(lines[keyIndex]);

            for (int j = keyIndex + 1; j < lines.Length && j <= keyIndex + 8; j++)
            {
                if (lines[j].Trim().Length == 0) continue;
                if (Indent(lines[j]) <= keyIndent) return;

                Line("      " + lines[j].Trim());
            }
        }

        private static int Indent(string line)
        {
            int i = 0;
            while (i < line.Length && line[i] == ' ') i++;
            return i;
        }

        private static void AuditBuildFreshness()
        {
            Line("");
            Line("--- Свежесть файла сборки ---");

            string output = EditorUserBuildSettings.GetBuildLocation(EditorUserBuildSettings.activeBuildTarget);

            if (string.IsNullOrEmpty(output))
            {
                Warn("Путь сборки не задан: сравнить нечего");
                return;
            }

            DateTime built;

            if (File.Exists(output))
            {
                built = File.GetLastWriteTime(output);
                Line("Сборка: " + output + "  от " + built.ToString("yyyy-MM-dd HH:mm"));
            }
            else if (Directory.Exists(output))
            {
                built = NewestFileTime(output);

                if (built == DateTime.MinValue)
                {
                    Warn("В папке сборки нет файлов: " + output);
                    return;
                }

                Line("Сборка (папка): " + output + "  новейший файл от " + built.ToString("yyyy-MM-dd HH:mm"));
            }
            else
            {
                Warn("Файл сборки не найден: " + output);
                return;
            }

            string[] roots = AssetDatabase.FindAssets("t:ConfigRoot");

            for (int i = 0; i < roots.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(roots[i]);

                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;

                DateTime edited = File.GetLastWriteTime(path);

                if (edited > built)
                    Warn("Ассет новее сборки: " + path + " (" + edited.ToString("yyyy-MM-dd HH:mm") +
                         ") — возможно, вы запускаете старую сборку");
            }

            DateTime newestSource = NewestFileTime(Path.Combine(Application.dataPath, "_Project"));

            if (newestSource == DateTime.MinValue) return;

            Line("Новейший файл в Assets/_Project: " + newestSource.ToString("yyyy-MM-dd HH:mm"));

            if (newestSource > built)
                Warn("В Assets/_Project есть файлы новее сборки (" + newestSource.ToString("yyyy-MM-dd HH:mm") +
                     ") — сборка устарела, пересоберите, прежде чем судить о конфигах");
            else
                Line("Сборка новее исходников: артефакт актуален");
        }

        private static DateTime NewestFileTime(string folder)
        {
            DateTime newest = DateTime.MinValue;

            try
            {
                string[] files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);

                for (int i = 0; i < files.Length; i++)
                {
                    DateTime t = File.GetLastWriteTime(files[i]);
                    if (t > newest) newest = t;
                }
            }
            catch (Exception e)
            {
                Warn("Не удалось прочитать папку сборки: " + e.Message);
            }

            return newest;
        }

        private static void Line(string text)
        {
            Log.AppendLine(text);
        }

        private static void Warn(string text)
        {
            _warnings++;
            Line("[!] " + text);
        }

        private static void Fail(string text)
        {
            _errors++;
            Line("[E] " + text);
        }
    }

    /// <summary>Останавливает сборку, если аудит нашёл критическую ошибку.</summary>
    public sealed class ConfigAuditBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder
        {
            get { return -500; }
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            ConfigAudit.Run(true);
        }
    }
}
#endif
