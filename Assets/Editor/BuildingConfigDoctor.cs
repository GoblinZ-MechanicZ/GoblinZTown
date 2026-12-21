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
    /// Проверяет BuildingConfig: настроено ли здание на добычу с карты.
    /// Частая причина «лесоруб не добывает» и «лесопилка не ставится в лес» —
    /// productionMode не Gather, не выставлен hasGatherResource или пуст allowedBiomes.
    /// Меню: GorodTD → Аудит зданий (добыча) и GorodTD → Починить добывающие здания.
    /// Работает через SerializedObject, типы проекта не нужны.
    /// Класть в Assets/Editor/.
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

        [MenuItem("GorodTD/Аудит зданий (добыча)")]
        public static void RunAudit()
        {
            Log.Length = 0;
            _problems = 0;

            Line("=== Аудит BuildingConfig (добыча с карты) ===");
            Line("Время: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            var biomeByResource = BuildBiomeMap();

            if (biomeByResource.Count == 0)
                Warn("Не удалось прочитать список биомов из ConfigRoot: проверка allowedBiomes пропущена");

            string[] guids = AssetDatabase.FindAssets("t:BuildingConfig");
            Line("ассетов BuildingConfig: " + guids.Length);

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
                bool harvest = Bool(so, "harvestOnBuild");
                int produced = Int(so, "producedResource");
                bool hasWorker = Bool(so, "hasWorkerProfession");

                Line("");
                Line("[" + id + "] " + name + "  (" + path + ")");
                Line("    режим: " + ModeName(mode) + ", добыча: " + (hasGather ? "вкл" : "выкл") +
                     " " + ResourceName(gatherResource) + ", радиус: " + (hasRange ? range.ToString() : "не задан") +
                     ", harvestOnBuild: " + (harvest ? "да" : "нет") + ", работник: " + (hasWorker ? "да" : "нет"));
                Line("    allowedBiomes: " + ReadIntList(so, "allowedBiomes"));

                if (mode == ModeGather)
                {
                    if (!hasGather)
                        Fail("[" + id + "] " + name + ": режим Gather, но hasGatherResource выключен — " +
                             "ресурс для добычи не задан, рабочие не пойдут");

                    if (!hasRange)
                        Warn("[" + id + "] " + name + ": не выставлен hasMaxResourceRange — берётся радиус 8");

                    if (!hasWorker)
                        Fail("[" + id + "] " + name + ": не выставлен hasWorkerProfession — " +
                             "зданию нельзя назначить работника, добычи не будет");

                    int wanted = hasGather ? gatherResource : produced;
                    int needBiome;

                    if (biomeByResource.TryGetValue(wanted, out needBiome))
                    {
                        if (!HasInt(so, "allowedBiomes", needBiome))
                            Fail("[" + id + "] " + name + ": в allowedBiomes нет биома " + needBiome +
                                 " (" + ResourceName(wanted) + ") — здание не поставить на свой ресурс. " +
                                 "Лечение: меню GorodTD → Починить добывающие здания");
                    }
                }
                else if (hasGather)
                {
                    Warn("[" + id + "] " + name + ": hasGatherResource включён, но режим " + ModeName(mode) +
                         " — добыча с карты не пойдёт, пока productionMode не Gather");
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

        [MenuItem("GorodTD/Починить добывающие здания")]
        public static void FixGatherBuildings()
        {
            var biomeByResource = BuildBiomeMap();

            if (biomeByResource.Count == 0)
            {
                EditorUtility.DisplayDialog("Починка зданий",
                    "Не удалось прочитать биомы из ConfigRoot — починка отменена.", "OK");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:BuildingConfig");
            int changed = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);

                if (asset == null) continue;

                var so = new SerializedObject(asset);

                int id = Int(so, "id");
                string name = Str(so, "displayName");
                int mode = Int(so, "productionMode");

                // Чиним только добывающие: лесопилка (3) и каменоломня (4) из каталога GorodTD.
                if (id != 3 && id != 4) continue;

                bool gather = Bool(so, "hasGatherResource");
                int wanted = gather ? Int(so, "gatherResource") : (id == 3 ? ResourceWood : ResourceStone);

                bool dirty = false;

                if (mode != ModeGather)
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
                    Note(name, "hasGatherResource → вкл, ресурс " + ResourceName(wanted));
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
                    Note(name, "harvestOnBuild → да (ресурс клетки не пропадает)");
                }

                int needBiome;

                if (biomeByResource.TryGetValue(wanted, out needBiome) && !HasInt(so, "allowedBiomes", needBiome))
                {
                    AddInt(so, "allowedBiomes", needBiome);
                    dirty = true;
                    Note(name, "allowedBiomes += " + needBiome);
                }

                if (!Bool(so, "hasWorkerProfession"))
                {
                    SetBool(so, "hasWorkerProfession", true);
                    dirty = true;
                    Note(name, "hasWorkerProfession → вкл (рабочий житель)");
                }

                if (!dirty) continue;

                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(asset);
                changed++;
            }

            AssetDatabase.SaveAssets();

            Debug.Log("[Doctor] Исправлено ассетов: " + changed);
            EditorUtility.DisplayDialog("Починка зданий",
                changed == 0 ? "Всё уже настроено, менять нечего." : "Обновлено ассетов: " + changed, "OK");
        }

        /// <summary>Карта «ресурс → индекс биома» по списку biomes в ConfigRoot.</summary>
        private static Dictionary<int, int> BuildBiomeMap()
        {
            var map = new Dictionary<int, int>();
            string[] roots = AssetDatabase.FindAssets("t:ConfigRoot");

            if (roots.Length == 0) return map;

            var root = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(roots[0]));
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
