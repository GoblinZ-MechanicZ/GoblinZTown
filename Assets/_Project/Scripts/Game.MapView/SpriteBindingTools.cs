#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Game.Config;
using Game.Contracts;
using UnityEditor;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Меню GorodTD → Спрайты. Заполняет таблицы распределения спрайтов по принятым именам файлов.
    /// Юниты:    Sprites/Units/unit_0_resident.png, unit_1_warrior.png, unit_2_watchman.png.
    /// Костюмы:  Sprites/Units/Costumes/costume_0_free.png … costume_3_miner.png, unit_enemy.png.
    /// Здания:   Sprites/Buildings/building_&lt;id&gt;_idle.png, _work, _damaged, _destroyed.
    /// Врата:    Sprites/Gates/gate_0_left.png, gate_1_bottom.png, gate_2_right.png, gate_3_top.png.
    /// Анимации: Sprites/Units/Animations/unit_resident_farmer_ne_walk_00.png и т. д.
    /// </summary>
    public static class SpriteBindingTools
    {
        private const string UnitsFolder = "Assets/_Project/Sprites/Units";
        private const string BuildingsFolder = "Assets/_Project/Sprites/Buildings";
        private const string CostumesFolder = "Assets/_Project/Sprites/Units/Costumes";
        private const string GatesFolder = "Assets/_Project/Sprites/Gates";
        private const string AnimationsFolder = "Assets/_Project/Sprites/Units/Animations";

        private static readonly string[] ActionNames = { "idle", "walk", "work", "carry", "fight", "death" };

        private const int CostumeCount = 4;
        private const int GateCount = 4;

        // ------------------------------------------------------------ базовые таблицы

        [MenuItem("GorodTD/Спрайты/Заполнить юнитов по папке")]
        public static void FillUnits()
        {
            var view = FindView();
            if (view == null)
            {
                Debug.LogError("[Спрайты] На сцене нет MapViewSystem — некуда записывать.");
                return;
            }

            var professions = new[] { ProfessionId.Resident, ProfessionId.Warrior, ProfessionId.Watchman, ProfessionId.Archer };
            var found = new Dictionary<ProfessionId, Sprite>();

            foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { UnitsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();

                for (int i = 0; i < professions.Length; i++)
                {
                    var p = professions[i];
                    string key = (int)p + "_" + p.ToString().ToLowerInvariant();
                    if (!file.Contains(key) || found.ContainsKey(p)) continue;

                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (sprite != null) found[p] = sprite;
                }
            }

            if (found.Count == 0)
            {
                Debug.LogWarning("[Спрайты] В " + UnitsFolder + " не найдено файлов вида unit_0_resident.png. " +
                                 "Таблица юнитов не изменена.");
                return;
            }

            var list = new List<UnitSpriteBinding>();
            for (int i = 0; i < professions.Length; i++)
            {
                found.TryGetValue(professions[i], out var sprite);
                list.Add(new UnitSpriteBinding { profession = professions[i], sprite = sprite });
            }

            Undo.RecordObject(view, "Заполнить спрайты юнитов");
            view.unitSpriteBindings = list.ToArray();
            EditorUtility.SetDirty(view);

            Debug.Log("[Спрайты] Юниты: заполнено " + found.Count + " из " + professions.Length + ".");
        }

        [MenuItem("GorodTD/Спрайты/Заполнить здания по каталогу")]
        public static void FillBuildings()
        {
            var view = FindView();
            if (view == null)
            {
                Debug.LogError("[Спрайты] На сцене нет MapViewSystem — некуда записывать.");
                return;
            }

            var catalog = FindCatalog();
            if (catalog == null || catalog.buildings == null || catalog.buildings.Count == 0)
            {
                Debug.LogError("[Спрайты] Не найден BuildingCatalog с заполненным списком зданий.");
                return;
            }

            var list = new List<BuildingSpriteBinding>();

            for (int id = 0; id < catalog.buildings.Count; id++)
            {
                var binding = new BuildingSpriteBinding
                {
                    buildingId = id,
                    idle = LoadStateSprite(id, "idle"),
                    work = LoadStateSprite(id, "work"),
                    damaged = LoadStateSprite(id, "damaged"),
                    destroyed = LoadStateSprite(id, "destroyed")
                };

                list.Add(binding);
            }

            Undo.RecordObject(view, "Заполнить спрайты зданий");
            view.buildingSpriteBindings = list.ToArray();
            EditorUtility.SetDirty(view);

            Debug.Log("[Спрайты] Здания: создано " + list.Count + " записей (id = порядок в каталоге).");
        }

        // ------------------------------------------------------------ костюмы и врата

        [MenuItem("GorodTD/Спрайты/Заполнить костюмы и врага по папке")]
        public static void FillCostumes()
        {
            var view = FindView();
            if (view == null)
            {
                Debug.LogError("[Спрайты] На сцене нет MapViewSystem — некуда записывать.");
                return;
            }

            var costumes = new Sprite[CostumeCount];
            int found = 0;
            Sprite enemy = null;

            foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { CostumesFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                var t = file.Split('_');

                if (t.Length >= 2 && t[0] == "costume")
                {
                    int index;
                    if (!int.TryParse(t[1], out index) || index < 0 || index >= CostumeCount) continue;
                    if (costumes[index] != null) continue;

                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (sprite != null)
                    {
                        costumes[index] = sprite;
                        found++;
                    }
                }
                else if (file == "unit_enemy" || file == "enemy")
                {
                    enemy = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                }
            }

            if (found == 0 && enemy == null)
            {
                Debug.LogWarning("[Спрайты] В " + CostumesFolder + " не найдено costume_&lt;n&gt;_&lt;имя&gt;.png " +
                                 "или unit_enemy.png. Таблица костюмов не изменена.");
                return;
            }

            Undo.RecordObject(view, "Заполнить костюмы жителей");
            if (found > 0) view.costumeSprites = costumes;
            if (enemy != null) view.enemySprite = enemy;
            EditorUtility.SetDirty(view);

            Debug.Log("[Спрайты] Костюмы: " + found + " из " + CostumeCount +
                      ", враг: " + (enemy != null ? "назначен" : "не найден") + ".");
        }

        [MenuItem("GorodTD/Спрайты/Заполнить врата по папке")]
        public static void FillGates()
        {
            var view = FindView();
            if (view == null)
            {
                Debug.LogError("[Спрайты] На сцене нет MapViewSystem — некуда записывать.");
                return;
            }

            var gates = new Sprite[GateCount];
            int found = 0;

            foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { GatesFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                var t = file.Split('_');

                if (t.Length < 2 || t[0] != "gate") continue;

                int index = SideIndex(t[t.Length - 1]);
                if (index < 0 && t.Length >= 2) int.TryParse(t[1], out index);
                if (index < 0 || index >= GateCount || gates[index] != null) continue;

                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite != null)
                {
                    gates[index] = sprite;
                    found++;
                }
            }

            if (found == 0)
            {
                Debug.LogWarning("[Спрайты] В " + GatesFolder + " не найдено gate_0_left.png … gate_3_top.png. " +
                                 "Таблица врат не изменена.");
                return;
            }

            Undo.RecordObject(view, "Заполнить спрайты врат");
            view.gateSprites = gates;
            EditorUtility.SetDirty(view);

            Debug.Log("[Спрайты] Врата: заполнено " + found + " из " + GateCount + ".");
        }

        // ------------------------------------------------------------ библиотека анимаций

        [MenuItem("GorodTD/Спрайты/Собрать библиотеку анимаций по папке")]
        public static void BuildAnimations()
        {
            var view = FindView();
            if (view == null)
            {
                Debug.LogError("[Спрайты] На сцене нет MapViewSystem — некуда записывать.");
                return;
            }

            if (!AssetDatabase.IsValidFolder(AnimationsFolder))
            {
                Debug.LogError("[Спрайты] Нет папки " + AnimationsFolder + ". Ожидаются имена вида " +
                               "unit_resident_farmer_ne_walk_00.png.");
                return;
            }

            var builders = new Dictionary<string, SetBuilder>();
            int files = 0;

            foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { AnimationsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                var t = file.Split('_');

                if (t.Length < 5 || t[0] != "unit") continue;

                ProfessionId profession;
                bool enemy;
                if (!TryProfession(t[1], out profession, out enemy)) continue;

                UnitCostume costume;
                if (!TryCostume(t[2], out costume)) continue;

                UnitFacing facing;
                if (!TryFacing(t[3], out facing)) continue;

                int action = Array.IndexOf(ActionNames, t[4]);
                if (action < 0) continue;

                int frame = 0;
                if (t.Length > 5) int.TryParse(t[5], out frame);

                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null)
                {
                    Debug.LogWarning("[Спрайты] " + file + ": текстура не импортирована как Sprite.");
                    continue;
                }

                string key = t[1] + "|" + t[2] + "|" + t[3];
                SetBuilder builder;
                if (!builders.TryGetValue(key, out builder))
                {
                    builder = new SetBuilder
                    {
                        profession = profession,
                        costume = costume,
                        facing = facing,
                        enemy = enemy
                    };
                    builders[key] = builder;
                }

                builder.Add(action, frame, sprite);
                files++;
            }

            if (builders.Count == 0)
            {
                Debug.LogWarning("[Спрайты] В " + AnimationsFolder + " не найдено ни одного файла вида " +
                                 "unit_&lt;prof&gt;_&lt;costume&gt;_&lt;facing&gt;_&lt;action&gt;_&lt;NN&gt;.png. " +
                                 "Библиотека не изменена.");
                return;
            }

            string assetPath = AnimationsFolder + "/UnitAnimations.asset";
            var lib = AssetDatabase.LoadAssetAtPath<UnitAnimationLibrary>(assetPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<UnitAnimationLibrary>();
                AssetDatabase.CreateAsset(lib, assetPath);
            }

            lib.sets.Clear();
            int incomplete = 0;

            foreach (var pair in builders)
            {
                var set = pair.Value.Build();
                lib.sets.Add(set);
                if (set.FrameCount == 0 || HasEmptyAction(set)) incomplete++;
            }

            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Undo.RecordObject(view, "Собрать библиотеку анимаций");
            view.unitAnimations = lib;
            EditorUtility.SetDirty(view);

            Debug.Log("[Спрайты] Библиотека: " + lib.sets.Count + " сетов из " +
                      UnitAnimationLibrary.ExpectedSetCount + ", кадров " + files +
                      (incomplete > 0 ? ", неполных сетов " + incomplete : "") + ". Файл: " + assetPath);
        }

        // ------------------------------------------------------------ вспомогательное

        private sealed class SetBuilder
        {
            public ProfessionId profession;
            public UnitCostume costume;
            public UnitFacing facing;
            public bool enemy;

            private readonly SortedDictionary<int, Sprite>[] _frames =
            {
                new SortedDictionary<int, Sprite>(), new SortedDictionary<int, Sprite>(),
                new SortedDictionary<int, Sprite>(), new SortedDictionary<int, Sprite>(),
                new SortedDictionary<int, Sprite>(), new SortedDictionary<int, Sprite>()
            };

            public void Add(int action, int frame, Sprite sprite)
            {
                var map = _frames[action];
                if (map.ContainsKey(frame)) frame = map.Count;
                map[frame] = sprite;
            }

            public UnitAnimationSet Build()
            {
                return new UnitAnimationSet
                {
                    profession = profession,
                    costume = costume,
                    facing = facing,
                    enemy = enemy,
                    idle = ToArray(_frames[(int)UnitAction.Idle]),
                    walk = ToArray(_frames[(int)UnitAction.Walk]),
                    work = ToArray(_frames[(int)UnitAction.Work]),
                    carry = ToArray(_frames[(int)UnitAction.Carry]),
                    fight = ToArray(_frames[(int)UnitAction.Fight]),
                    death = ToArray(_frames[(int)UnitAction.Death])
                };
            }

            private static Sprite[] ToArray(SortedDictionary<int, Sprite> map)
            {
                if (map.Count == 0) return new Sprite[0];

                var result = new Sprite[map.Count];
                int i = 0;
                foreach (var pair in map) result[i++] = pair.Value;
                return result;
            }
        }

        private static bool HasEmptyAction(UnitAnimationSet set)
        {
            return set.idle.Length == 0 || set.walk.Length == 0 || set.work.Length == 0
                   || set.carry.Length == 0 || set.fight.Length == 0 || set.death.Length == 0;
        }

        private static bool TryProfession(string token, out ProfessionId profession, out bool enemy)
        {
            enemy = false;

            switch (token)
            {
                case "resident": profession = ProfessionId.Resident; return true;
                case "warrior": profession = ProfessionId.Warrior; return true;
                case "watchman": profession = ProfessionId.Watchman; return true;
                case "archer": profession = ProfessionId.Archer; return true;
                case "enemy": profession = ProfessionId.Warrior; enemy = true; return true;
                default: profession = ProfessionId.Resident; return false;
            }
        }

        private static bool TryCostume(string token, out UnitCostume costume)
        {
            switch (token)
            {
                case "free": costume = UnitCostume.Free; return true;
                case "farmer": costume = UnitCostume.Farmer; return true;
                case "forester": costume = UnitCostume.Forester; return true;
                case "miner": costume = UnitCostume.Miner; return true;
                default: costume = UnitCostume.Free; return false;
            }
        }

        private static bool TryFacing(string token, out UnitFacing facing)
        {
            switch (token)
            {
                // Имена файлов (unit_resident_farmer_ne_walk_00.png): старое ne/se/sw/nw
                // и новое rightup/leftup/leftdown/rightdown — значения направления одни и те же.
                case "ne":
                case "rightup":    facing = UnitFacing.RightUp; return true;
                case "se":
                case "rightdown":  facing = UnitFacing.RightDown; return true;
                case "sw":
                case "leftdown":   facing = UnitFacing.LeftDown; return true;
                case "nw":
                case "leftup":     facing = UnitFacing.LeftUp; return true;
                default: facing = UnitFacing.RightDown; return false;
            }
        }

        private static int SideIndex(string token)
        {
            switch (token)
            {
                case "left": return 0;
                case "bottom": return 1;
                case "right": return 2;
                case "top": return 3;
                default: return -1;
            }
        }

        private static Sprite LoadStateSprite(int id, string state)
        {
            string id2 = id.ToString("00");
            string[] candidates =
            {
                BuildingsFolder + "/building_" + id2 + "_" + state + ".png",
                BuildingsFolder + "/building_" + id + "_" + state + ".png"
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(candidates[i]);
                if (sprite != null) return sprite;
            }

            return null;
        }

        private static MapViewSystem FindView()
        {
#if UNITY_2022_2_OR_NEWER
            return UnityEngine.Object.FindFirstObjectByType<MapViewSystem>();
#else
            return UnityEngine.Object.FindObjectOfType<MapViewSystem>();
#endif
        }

        private static BuildingCatalog FindCatalog()
        {
            var guids = AssetDatabase.FindAssets("t:BuildingCatalog");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var catalog = AssetDatabase.LoadAssetAtPath<BuildingCatalog>(path);
                if (catalog != null) return catalog;
            }

            return null;
        }
    }
}
#endif
