#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace GorodTD.EditorTools
{
    /// <summary>
    /// Проверяет настройки добычи: BuildingConfig добывающих зданий и флаг canWork у профессии
    /// жителя. Частые причины «лесоруб/шахтёр не добывают»:
    ///   • у жителя canWork = false — юнит доходит до ресурса и молча ничего не делает;
    ///   • у здания не выставлен hasGatherResource или радиус добычи;
    ///   • в allowedBiomes нет биома своего ресурса — здание не поставить в лес/горы.
    /// Меню: GorodTD → Аудит добычи и GorodTD → Починить добычу.
    /// Работает через SerializedObject, типы проекта не нужны. Класть в Assets/Editor/.
    /// </summary>
    public static class BuildingConfigDoctor
    {
        private const string ReportFile = "diag_buildings.txt";

        // ResourceId: Stone = 0, Wood = 1, Food = 2, Gold = 3
        private const int ResourceStone = 0;
        private const int ResourceWood = 1;

        // ProductionMode: Timer = 0, Gather = 1, None = 2
        private const int ModeGather = 1;

        private static readonly StringBuilder Log = new StringBuilder();
        private static int _problems;

        [MenuItem("GorodTD/Аудит добычи")]
        public static void RunAudit()
        {
            Log.Length = 0;
            _problems = 0;

            Line("=== Аудит добычи GorodTD ===");
            Line("Время: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            AuditProfessions();

            var biomeByResource = BuildBiomeMap();
            string[] guids = AssetDatabase.FindAssets("t:BuildingConfig");

            Line("");
            Line("--- BuildingConfig: " + guids.Length + " ассетов ---");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);

                if (asset == null)
                {
                    Warn("не загрузился: " + path);
                    continue;
                }

                var so = new SerializedObject(asset);

                int id = Int(so, "id");
                string name = Str(so, "displayName");
                int mode = Int(so, "productionMode");
                bool hasGather = Bool(so, "hasGatherResource");
                int gatherResource = Int(so, "gatherResource");
                bool hasRange = Bool(so, "hasMaxResourceRange");
                int range = Int(so, "maxResourceRange");
                int produced = Int(so, "producedResource");
                bool hasWorker = Bool(so, "hasWorkerProfession");

                Line("");
                Line("[" + id + "] " + name);
                Line("    режим " + ModeName(mode) + ", добыча " + (hasGather ? "вкл" : "выкл") +
                     " (" + ResourceName(gatherResource) + "), ресурс производства " + ResourceName(produced));
                Line("    радиус " + (hasRange ? range.ToString() : "не задан") +
                     ", работник " + (hasWorker ? "нужен" : "не нужен") +
                     ", allowedBiomes " + ReadIntList(so, "allowedBiomes"));

                if (mode == ModeGather)
                {
                    if (!hasGather)
                        Fail("[" + id + "] " + name + ": Gather без hasGatherResource — ресурс не задан");

                    if (!hasWorker)
                        Fail("[" + id + "] " + name + ": не выставлен hasWorkerProfession — " +
                             "работника не назначить, добычи не будет");

                    int wanted = hasGather ? gatherResource : produced;
                    int needBiome;

                    if (biomeByResource.TryGetValue(wanted, out needBiome) &&
                        !HasInt(so, "allowedBiomes", needBiome))
                    {
                        Fail("[" + id + "] " + name + ": в allowedBiomes нет биома " + needBiome +
                             " (" + ResourceName(wanted) + ") — не поставить на свой ресурс");
                    }
                }
                else if (hasGather)
                {
                    Warn("[" + id + "] " + name + ": hasGatherResource включён при режиме " + ModeName(mode));
                }
            }

            Line("");
            Line("Проблем: " + _problems);

            string report = Log.ToString();
            Debug.Log(report);

            try
            {
                string root = Directory.GetParent(Application.dataPath).FullName;
                File.WriteAllText(Path.Combine(root, ReportFile), report, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Doctor] Не удалось записать " + ReportFile + ": " + e.Message);
            }
        }

        [MenuItem("GorodTD/Починить добычу")]
        public static void FixGather()
        {
            var biomeByResource = BuildBiomeMap();
            int changed = 0;

            changed += FixResidentProfession();

            string[] guids = AssetDatabase.FindAssets("t:BuildingConfig");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);

                if (asset == null) continue;

                var so = new SerializedObject(asset);

                int id = Int(so, "id");
                string name = Str(so, "displayName");

                if (id != 3 && id != 4) continue; // лесопилка и каменоломня

                bool gather = Bool(so, "hasGatherResource");
                int wanted = gather ? Int(so, "gatherResource") : (id == 3 ? ResourceWood : ResourceStone);
                bool dirty = false;

                if (Int(so, "productionMode") != ModeGather)
                {
                    SetInt(so, "productionMode", ModeGather);
                    dirty = true;
                    Note(name, "productionMode → Gather");
                }

                if (!gather)
                {
                    SetBool(so, "hasGatherResource", true);
                    SetInt(so, "gatherResource", wanted);
                    dirty = true;
                    Note(name, "hasGatherResource → да, ресурс " + ResourceName(wanted));
                }

                if (!Bool(so, "hasMaxResourceRange"))
                {
                    SetBool(so, "hasMaxResourceRange", true);
                    SetInt(so, "maxResourceRange", 4);
                    dirty = true;
                    Note(name, "радиус добычи → 4");
                }

                if (!Bool(so, "harvestOnBuild"))
                {
                    SetBool(so, "harvestOnBuild", true);
                    dirty = true;
                    Note(name, "harvestOnBuild → да");
                }

                if (!Bool(so, "hasWorkerProfession"))
                {
                    SetBool(so, "hasWorkerProfession", true);
                    dirty = true;
                    Note(name, "hasWorkerProfession → да");
                }

                int needBiome;

                if (biomeByResource.TryGetValue(wanted, out needBiome) && !HasInt(so, "allowedBiomes", needBiome))
                {
                    AddInt(so, "allowedBiomes", needBiome);
                    dirty = true;
                    Note(name, "allowedBiomes += " + needBiome);
                }

                if (!dirty) continue;

                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(asset);
                changed++;
            }

            AssetDatabase.SaveAssets();

            Debug.Log("[Doctor] Исправлено ассетов: " + changed);
            EditorUtility.DisplayDialog("Починка добычи",
                changed == 0 ? "Менять нечего." : "Обновлено ассетов: " + changed, "OK");
        }

        private static void AuditProfessions()
        {
            Line("");
            Line("--- Профессии (ConfigRoot) ---");

            var root = LoadConfigRoot();

            if (root == null)
            {
                Warn("ConfigRoot не найден — проверка профессий пропущена");
                return;
            }

            var so = new SerializedObject(root);
            var professions = so.FindProperty("professions");

            if (professions == null || !professions.isArray || professions.arraySize == 0)
            {
                Warn("в ConfigRoot не заполнен массив professions");
                return;
            }

            for (int i = 0; i < professions.arraySize; i++)
            {
                var element = professions.GetArrayElementAtIndex(i).objectReferenceValue;

                if (element == null)
                {
                    Warn("professions[" + i + "] пуст");
                    continue;
                }

                var pso = new SerializedObject(element);
                bool canWork = Bool(pso, "canWork");

                Line("  [" + i + "] " + Str(pso, "name") + ": canWork " + (canWork ? "да" : "нет"));

                if (i == 0 && !canWork)
                {
                    Fail("профессия жителя (индекс 0) с canWork = false: " +
                         "юнит дойдёт до дерева и ничего не добудет. " +
                         "Лечение: GorodTD → Починить добычу");
                }
            }
        }

        private static int FixResidentProfession()
        {
            var root = LoadConfigRoot();

            if (root == null) return 0;

            var so = new SerializedObject(root);
            var professions = so.FindProperty("professions");

            if (professions == null || !professions.isArray || professions.arraySize == 0) return 0;

            var resident = professions.GetArrayElementAtIndex(0).objectReferenceValue;

            if (resident == null) return 0;

            var pso = new SerializedObject(resident);
            var canWork = pso.FindProperty("canWork");

            if (canWork == null || canWork.boolValue) return 0;

            canWork.boolValue = true;
            pso.ApplyModifiedProperties();
            EditorUtility.SetDirty(resident);

            Debug.Log("[Doctor] Житель: canWork → true");
            return 1;
        }

        private static ScriptableObject LoadConfigRoot()
        {
            string[] roots = AssetDatabase.FindAssets("t:ConfigRoot");

            if (roots.Length == 0) return null;

            return AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(roots[0]));
        }

        /// <summary>Карта «ресурс → индекс биома» по списку biomes в ConfigRoot.</summary>
        private static Dictionary<int, int> BuildBiomeMap()
        {
            var map = new Dictionary<int, int>();
            var root = LoadConfigRoot();

            if (root == null) return map;

            var so = new SerializedObject(root);
            var biomes = so.FindProperty("biomes");

            if (biomes == null || !biomes.isArray) return map;

            for (int i = 0; i < biomes.arraySize; i++)
            {
                var element = biomes.GetArrayElementAtIndex(i).objectReferenceValue;

                if (element == null) continue;

                var biomeSo = new SerializedObject(element);
                var hasResource = biomeSo.FindProperty("hasResource");
                var resource = biomeSo.FindProperty("resource");

                if (hasResource == null || resource == null) continue;
                if (!hasResource.boolValue) continue;

                int key = resource.intValue;

                if (!map.ContainsKey(key)) map[key] = i;
            }

            return map;
        }

        private static int Int(SerializedObject so, string field)
        {
            var p = so.FindProperty(field);
            return p != null ? p.intValue : 0;
        }

        private static void SetInt(SerializedObject so, string field, int value)
        {
            var p = so.FindProperty(field);
            if (p != null && p.intValue != value) p.intValue = value;
        }

        private static bool Bool(SerializedObject so, string field)
        {
            var p = so.FindProperty(field);
            return p != null && p.boolValue;
        }

        private static void SetBool(SerializedObject so, string field, bool value)
        {
            var p = so.FindProperty(field);
            if (p != null && p.boolValue != value) p.boolValue = value;
        }

        private static string Str(SerializedObject so, string field)
        {
            var p = so.FindProperty(field);
            return p != null ? p.stringValue : "?";
        }

        private static string ReadIntList(SerializedObject so, string field)
        {
            var p = so.FindProperty(field);

            if (p == null || !p.isArray) return "—";
            if (p.arraySize == 0) return "пусто";

            var sb = new StringBuilder();

            for (int i = 0; i < p.arraySize; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(p.GetArrayElementAtIndex(i).intValue);
            }

            return sb.ToString();
        }

        private static bool HasInt(SerializedObject so, string field, int value)
        {
            var p = so.FindProperty(field);

            if (p == null || !p.isArray) return false;

            for (int i = 0; i < p.arraySize; i++)
                if (p.GetArrayElementAtIndex(i).intValue == value) return true;

            return false;
        }

        private static void AddInt(SerializedObject so, string field, int value)
        {
            var p = so.FindProperty(field);

            if (p == null || !p.isArray) return;

            int index = p.arraySize;
            p.InsertArrayElementAtIndex(index);
            p.GetArrayElementAtIndex(index).intValue = value;
        }

        private static string ModeName(int mode)
        {
            if (mode == 0) return "Timer";
            if (mode == 1) return "Gather";
            if (mode == 2) return "None";
            return "mode " + mode;
        }

        private static string ResourceName(int resource)
        {
            if (resource == 0) return "Stone";
            if (resource == 1) return "Wood";
            if (resource == 2) return "Food";
            if (resource == 3) return "Gold";
            return "resource " + resource;
        }

        private static void Note(string building, string text)
        {
            Log.AppendLine("  " + building + ": " + text);
        }

        private static void Line(string text)
        {
            Log.AppendLine(text);
        }

        private static void Warn(string text)
        {
            Line("[!] " + text);
        }

        private static void Fail(string text)
        {
            _problems++;
            Line("[E] " + text);
        }
    }
}
#endif
