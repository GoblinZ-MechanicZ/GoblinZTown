#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using Game.Contracts;
using UnityEditor;
using UnityEngine;

namespace Game.Config
{
    /// <summary>
    /// Служебные операции с каталогом зданий (меню GorodTD → Здания).
    ///
    /// 1. «Добавить склад камней» — создаёт (или находит) BuildingConfig «Склад камней»,
    ///    заполняет поля под хранение камня и дописывает здание в конец BuildingCatalog.
    ///    id при этом не сдвигаются: новые здания всегда идут в конец списка.
    /// 2. «Показать порядок кнопок» — печатает в консоль фактический порядок кнопок
    ///    меню строительства с учётом HudConfig.buildMenuOrder.
    /// </summary>
    public static class BuildingSetupTools
    {
        private const string StoneStorageName = "Склад камней";
        private const string StoneStorageFile = "Building_StoneStorage.asset";

        [MenuItem("GorodTD/Здания/Добавить склад камней в каталог")]
        public static void AddStoneStorage()
        {
            var catalog = FindCatalog(out string catalogPath);
            if (catalog == null)
            {
                Debug.LogError("[Здания] В проекте не найден BuildingCatalog.");
                return;
            }

            var cfg = FindConfigByName(StoneStorageName);

            if (cfg == null)
            {
                string folder = string.IsNullOrEmpty(catalogPath)
                    ? "Assets"
                    : Path.GetDirectoryName(catalogPath);

                folder = string.IsNullOrEmpty(folder) ? "Assets" : folder.Replace('\\', '/');

                string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + StoneStorageFile);

                cfg = ScriptableObject.CreateInstance<BuildingConfig>();
                AssetDatabase.CreateAsset(cfg, path);
                Debug.Log("[Здания] Создан ассет склада камней: " + path);
            }
            else
            {
                Debug.Log("[Здания] Найден существующий конфиг «" + StoneStorageName + "», обновляю поля.");
            }

            ApplyStoneStorageDefaults(cfg);

            if (catalog.buildings == null) catalog.buildings = new List<BuildingConfig>();

            if (!catalog.buildings.Contains(cfg)) catalog.buildings.Add(cfg);

            catalog.AssignIds();

            EditorUtility.SetDirty(cfg);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[Здания] «{StoneStorageName}» в каталоге, id = {cfg.id}. " +
                      $"Дальше: иконка HudConfig.buildingIcons[{cfg.id}] " +
                      "и, если нужно, порядок кнопок в HudConfig.buildMenuOrder.");
        }

        [MenuItem("GorodTD/Здания/Показать порядок кнопок меню")]
        public static void LogBuildMenuOrder()
        {
            var catalog = FindCatalog(out _);
            if (catalog == null)
            {
                Debug.LogError("[Здания] В проекте не найден BuildingCatalog.");
                return;
            }

            var hud = FindHudConfig();
            int[] order = hud != null ? hud.buildMenuOrder : null;

            var used = new HashSet<int>();
            var sb = new StringBuilder();
            sb.AppendLine("[Здания] Порядок кнопок меню строительства:");

            if (order != null && order.Length > 0)
            {
                for (int i = 0; i < order.Length; i++)
                {
                    var c = catalog.Get(order[i]);
                    string name = c != null ? c.displayName : "НЕТ В КАТАЛОГЕ";

                    sb.AppendLine($"  {i + 1}. id {order[i]} — {name}");

                    if (c != null) used.Add(c.id);
                }

                sb.AppendLine("  Далее — остальные здания в порядке каталога:");
            }
            else
            {
                sb.AppendLine("  buildMenuOrder пуст, порядок каталога:");
            }

            int n = 0;
            for (int i = 0; i < catalog.buildings.Count; i++)
            {
                var c = catalog.buildings[i];
                if (c == null || c.isTownHall) continue;
                if (used.Contains(c.id)) continue;

                n++;
                sb.AppendLine($"  +{n}. id {c.id} — {c.displayName}");
            }

            Debug.Log(sb.ToString());
        }

        // ------------------------------------------------------------ служебное

        private static void ApplyStoneStorageDefaults(BuildingConfig c)
        {
            c.displayName = StoneStorageName;
            c.category = BuildingCategory.Storage;
            c.maxHp = 80;
            c.destructionTime = 0.5f;
            c.repairSpeed = 10;

            // productionMode None + hasProducedResource = «здание только хранит».
            c.productionMode = ProductionMode.None;
            c.hasProducedResource = true;
            c.producedResource = ResourceId.Stone;
            c.maxStock = 300;

            c.hasProducedUnit = false;
            c.consumesWorker = false;
            c.stopAfterProducedUnit = false;

            c.buildCost = new List<ResourceAmount>
            {
                new ResourceAmount(ResourceId.Wood, 15),
                new ResourceAmount(ResourceId.Stone, 5)
            };
            c.productionCost = new List<ResourceAmount>();

            c.hasWorkerProfession = false;
            c.hasGatherResource = false;
            c.harvestOnBuild = false;
            c.allowedBiomes = new List<int>();

            c.attackDamage = 0;
            c.attackRequiresWorker = false;
            c.isWall = false;

            c.hasUpgrade = false;
            c.upgradeTo = -1;
            c.upgradeCost = new List<ResourceAmount>();
        }

        private static BuildingCatalog FindCatalog(out string assetPath)
        {
            assetPath = null;

            string[] guids = AssetDatabase.FindAssets("t:BuildingCatalog");
            if (guids == null || guids.Length == 0) return null;

            assetPath = AssetDatabase.GUIDToAssetPath(guids[0]);
            return AssetDatabase.LoadAssetAtPath<BuildingCatalog>(assetPath);
        }

        private static BuildingConfig FindConfigByName(string displayName)
        {
            string[] guids = AssetDatabase.FindAssets("t:BuildingConfig");
            if (guids == null) return null;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var cfg = AssetDatabase.LoadAssetAtPath<BuildingConfig>(path);

                if (cfg != null && cfg.displayName == displayName) return cfg;
            }

            return null;
        }

        private static HudConfig FindHudConfig()
        {
            string[] guids = AssetDatabase.FindAssets("t:HudConfig");
            if (guids == null || guids.Length == 0) return null;

            return AssetDatabase.LoadAssetAtPath<HudConfig>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }
    }
}
#endif
