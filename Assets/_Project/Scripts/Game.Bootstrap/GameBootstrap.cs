using System.Collections.Generic;
using Game.AI;
using Game.Combat;
using Game.Config;
using Game.Contracts;
using Game.Economy;
using Game.Entities;
using Game.MapGen;
using Game.MapView;
using Game.Roads;
using Game.UI;
using UnityEngine;

namespace Game.Bootstrap
{
    /// <summary>
    /// Точка входа: единственный модуль, который видит все остальные.
    /// Собирает карту, реестр, системы и связывает их через шину событий.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [Header("Конфиги")]
        public ConfigRoot config;
        public BuildingCatalog catalog;
        public ProfessionConfig[] professions;

        [Header("Сцена")]
        public MapViewSystem mapView;
        public GameHud hud;
        public CameraController cameraController;
        public PlacementController placement;
        public WaveSpawner waveSpawner;

        [Header("Визуал-заглушки")]
        public bool generateFallbackSprites = true;
        [Tooltip("Собрать 28 сетов анимаций из кругов, если UnitAnimations не назначен")]
        public bool buildPlaceholderAnimations = true;

        private EntityRegistry _reg;
        private IEventBus _bus;
        private MapState _map;
        private BuildingSystem _buildings;
        private UnitSystem _units;
        private CombatSystem _combat;
        private EconomySystem _economy;
        private CowSystem _cows;
        private AiSystem _ai;
        private MobilizationSystem _mobilization;
        private ResourcePool _pool;
        private GameLoop _loop;
        private SoundRuntime _sound;

        private void Start()
        {
            if (!Validate(out string error))
            {
                Debug.LogError("[Bootstrap] " + error);
                enabled = false;
                return;
            }

            _bus = new EventBus();
            _reg = new EntityRegistry { config = config };

            // Конфиг не мутируем (P1): таблица профессий живёт в реестре.
            _reg.professions = config.BuildProfessionTable(professions);

            if (!BuildMap(out _map) && !BuildFallbackMap(out _map))
            {
                enabled = false;
                return;
            }

            _reg.map = _map;

            PrepareSprites();

            if (mapView != null) mapView.Initialize(_reg, _map, _bus);

            var cam = Camera.main;
            if (cam != null)
            {
                var c = Game.MapView.Isometry.ToWorld(_map.sizeX / 2, _map.sizeY / 2);
                cam.orthographic = true;
                cam.transform.position = new Vector3(c.x, c.y, -10f);
                cam.orthographicSize = 2; //Mathf.Max(_map.sizeX, _map.sizeY) * 0.55f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.10f, 0.11f, 0.12f);
            }

            PlaceTownHall();

            _pool = new ResourcePool(_reg, config != null ? config.resourceConfig : null)
            {
                PoolCapacity = config.economyConfig != null ? config.economyConfig.poolCapacity : 20
            };
            GiveStartingResources();

            _units = new UnitSystem(_reg, _bus);
            _units.LootAppearDelay = config.ruleConfig.lootAppearDelay;
            SpawnStartingUnits();

            _buildings = new BuildingSystem(_reg, _bus)
            {
                Available = _pool.Available,
                Spend = _pool.Spend,                 // без этого постройка всегда падала
                PatrolRuinYield = config.ruleConfig.ruinYieldMax,
                LootAppearDelay = config.ruleConfig.lootAppearDelay,
                Refund = (r, a) => _pool.AddToStorage(r, a)
            };

            _economy = new EconomySystem(_reg, _bus, _pool, config.economyConfig, config.ruleConfig);
            _combat = new CombatSystem(_reg, _bus, _buildings, config.ruleConfig);
            _ai = new AiSystem(_reg, _bus, config.ruleConfig, config.economyConfig, _buildings);
            _mobilization = new MobilizationSystem(_reg, _buildings, _units, config.ruleConfig);

            // Ред. 45: коровы. CowConfig в ConfigRoot не назначен — берём встроенные
            // значения по умолчанию (спрайтов нет, вид — круг-заглушка).
            var cowCfg = config.cowConfig != null
                ? config.cowConfig
                : ScriptableObject.CreateInstance<CowConfig>();

            if (config.cowConfig == null)
                Debug.Log("[Коровы] CowConfig не назначен в ConfigRoot — значения по умолчанию: 5 пищи на корову, без своих кадров.");

            _reg.cowConfig = cowCfg;
            _cows = new CowSystem(_reg, _pool, cowCfg);
            _ai.OnCowGrab = (u, cow) => _cows.GrabCow(u, cow);

            // Ред. 36: звук партии. Конфига звуков нет — звука нет, ошибок тоже.
            if (config.soundConfig != null)
            {
                _sound = gameObject.AddComponent<SoundRuntime>();
                _sound.Init(config.soundConfig, _reg, _bus, _mobilization, cam);
            }
            else
            {
                Debug.Log("[Звук] SoundConfig не назначен в ConfigRoot — партия идёт без звука.");
            }

            WireCallbacks();

            _bus.Subscribe(hud);

            _loop = gameObject.AddComponent<GameLoop>();
            _loop.Registry = _reg;
            _loop.Buildings = _buildings;
            _loop.Units = _units;
            _loop.Combat = _combat;
            _loop.Economy = _economy;
            _loop.Cows = _cows;
            _loop.Ai = _ai;
            _loop.Mobilization = _mobilization;
            _loop.Map = _map;
            _loop.Rules = config.ruleConfig;
            _loop.Bus = _bus;
            _loop.Initialize();
            _bus.Subscribe(_loop);

            StartWaves();

            if (hud != null)
            {
                hud.Initialize(_reg, _economy, config.economyConfig, config.ruleConfig, _buildings,
                    catalog.buildings, config.hudConfig, _mobilization);
                hud.Sound = _sound;
            }

            if (placement != null)
            {
                placement.Registry = _reg;
                placement.Buildings = _buildings;
                placement.Catalog = catalog;
                placement.Hud = hud;
                placement.cam = Camera.main;
                placement.Units = _units;
                placement.Sound = _sound;
            }

            Debug.Log($"[Bootstrap] Партия начата. Зерно: {_map.biomeMap.parameters.seed}, " +
                      $"карта {_map.sizeX}×{_map.sizeY}, входов: {_map.Entrances.Count}, " +
                      $"ратуша: {_map.ConvergencePoint}");
        }

        private bool Validate(out string error)
        {
            error = null;

            if (config == null || catalog == null)
            {
                error = "Не назначены ConfigRoot или BuildingCatalog";
                return false;
            }

            if (config.ruleConfig == null || config.economyConfig == null ||
                config.mapGenConfig == null || config.roadConfig == null || config.viewConfig == null)
            {
                error = "В ConfigRoot не заполнены все пять конфигов";
                return false;
            }

            if (catalog.buildings == null || catalog.buildings.Count == 0)
            {
                error = "Каталог зданий пуст";
                return false;
            }

            int townHalls = 0, ruins = 0;

            foreach (var b in catalog.buildings) if (b != null && b.isTownHall) townHalls++;
            foreach (var b in config.biomes) if (b != null && b.isRuin) ruins++;

            if (townHalls != 1)
            {
                error = $"Ратуша должна быть ровно одна, найдено {townHalls}";
                return false;
            }

            if (ruins != 1)
            {
                error = $"Биом руин должен быть ровно один, найдено {ruins}";
                return false;
            }

            var p = new MapGenerationParams
            {
                sizeX = config.mapGenConfig.sizeX,
                sizeY = config.mapGenConfig.sizeY,
                biomeCount = config.biomes.Count,
                seed = config.mapGenConfig.seed,
                noiseScale = config.mapGenConfig.noiseScale,
                step = config.mapGenConfig.step,
                thresholds = config.mapGenConfig.thresholds,
                seedOffsetX = config.mapGenConfig.seedOffsetX,
                seedOffsetY = config.mapGenConfig.seedOffsetY
            };

            if (p.IsValid(out error)) return true;

            error = "Параметры генерации: " + error;
            return false;
        }

        private bool BuildMap(out MapState map)
        {
            map = null;

            int baseSeed = RunContext.Seed != 0 ? RunContext.Seed : config.mapGenConfig.seed;
            if (baseSeed == 0) baseSeed = RunContext.RollNewSeed();

            var defs = config.ToBiomeDefs();
            int attempts = Mathf.Max(1, config.ruleConfig.maxGenerationAttempts);
            string lastError = null;

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                var p = new MapGenerationParams
                {
                    sizeX = config.mapGenConfig.sizeX,
                    sizeY = config.mapGenConfig.sizeY,
                    biomeCount = config.biomes.Count,
                    seed = baseSeed + attempt,
                    noiseScale = config.mapGenConfig.noiseScale,
                    step = config.mapGenConfig.step,
                    thresholds = config.mapGenConfig.thresholds,
                    seedOffsetX = config.mapGenConfig.seedOffsetX,
                    seedOffsetY = config.mapGenConfig.seedOffsetY
                };

                var gen = new BiomeGenerator();
                if (!gen.TryBuild(p, defs, out var bio, out string genError))
                {
                    Debug.LogError("[MapGen] " + genError);
                    return false;
                }

                var sel = new EntranceSelector();
                if (!sel.Select(bio, config.roadConfig.entranceCount, RoadCosts(), out var entrances, out string entError))
                {
                    Debug.LogWarning($"[MapGen] попытка {attempt + 1}: {entError}");
                    lastError = entError;
                    continue;
                }

                var cfg = new RoadConfigData
                {
                    entranceCount = config.roadConfig.entranceCount,
                    roadCostByBiome = RoadCosts(),
                    roadCostOverrideAtEntrance = config.roadConfig.roadCostOverrideAtEntrance,
                    convergencePoint = config.roadConfig.hasConvergencePoint
                        ? config.roadConfig.convergencePoint
                        : (System.Nullable<GridPos>)null
                };

                var roads = new RoadBuilder();
                if (!roads.Build(bio, cfg, entrances, out var roadMap, out string roadError))
                {
                    Debug.LogWarning($"[Roads] попытка {attempt + 1}: {roadError}");
                    lastError = roadError;
                    continue;
                }

                map = new MapState(bio, roadMap, baseSeed + attempt);
                map.SetEntrances(entrances);

                // RoadBuilder записывает посчитанную точку схождения обратно в cfg.
                map.ConvergencePoint = cfg.convergencePoint ?? entrances[0];

                for (int x = 0; x < map.sizeX; x++)
                {
                    for (int y = 0; y < map.sizeY; y++)
                    {
                        var tile = map.Get(x, y);
                        tile.hasRoad = roadMap.isRoad[x, y];
                        tile.roadSegment = roadMap.segment[x, y];
                        tile.roadMask = roadMap.mask[x, y];
                    }
                }

                // Дороги укладываются по траве (GDD §5.1): биом под каждым дорожным тайлом — нейтральный.
                MapRules.PaveRoads(map);

                _bus.PublishMapGenerated(bio);
                _bus.PublishRoadsBuilt(roadMap);
                _bus.PublishMapReady(map);
                return true;
            }

            Debug.LogError("[MapGen] Не удалось построить достижимую карту за " + attempts +
                           " попыток. Последняя причина: " + (lastError ?? "карта пуста"));
            return false;
        }

        /// <summary>
        /// Резервный вариант: равномерные пороги и все биомы проходимы для дорог.
        /// Нужен, чтобы партия запускалась даже при неудачных порогах в конфиге —
        /// без него любая ошибка настройки превращается в чёрный экран.
        /// </summary>
        private bool BuildFallbackMap(out MapState map)
        {
            map = null;

            int baseSeed = RunContext.Seed != 0 ? RunContext.Seed : config.mapGenConfig.seed;
            if (baseSeed == 0) baseSeed = RunContext.RollNewSeed();

            var defs = config.ToBiomeDefs();

            var p = new MapGenerationParams
            {
                sizeX = config.mapGenConfig.sizeX,
                sizeY = config.mapGenConfig.sizeY,
                biomeCount = config.biomes.Count,
                seed = baseSeed,
                noiseScale = config.mapGenConfig.noiseScale,
                step = config.mapGenConfig.step,
                thresholds = null,                      // генератор построит равномерные
                seedOffsetX = config.mapGenConfig.seedOffsetX,
                seedOffsetY = config.mapGenConfig.seedOffsetY
            };

            var gen = new BiomeGenerator();
            if (!gen.TryBuild(p, defs, out var bio, out string genError))
            {
                Debug.LogError("[MapGen] Резервная карта не построена: " + genError);
                return false;
            }

            var costs = new float[defs.Length];
            for (int i = 0; i < costs.Length; i++) costs[i] = 1f;

            var sel = new EntranceSelector();
            if (!sel.Select(bio, config.roadConfig.entranceCount, costs, out var entrances, out string entError))
            {
                Debug.LogError("[MapGen] Резервная карта: " + entError);
                return false;
            }

            var cfg = new RoadConfigData
            {
                entranceCount = config.roadConfig.entranceCount,
                roadCostByBiome = costs,
                roadCostOverrideAtEntrance = 1f,
                convergencePoint = null
            };

            var roads = new RoadBuilder();
            if (!roads.Build(bio, cfg, entrances, out var roadMap, out string roadError))
            {
                Debug.LogError("[MapGen] Резервная карта: " + roadError);
                return false;
            }

            map = new MapState(bio, roadMap, baseSeed);
            map.SetEntrances(entrances);
            map.ConvergencePoint = cfg.convergencePoint ?? entrances[0];

            for (int x = 0; x < map.sizeX; x++)
            {
                for (int y = 0; y < map.sizeY; y++)
                {
                    var tile = map.Get(x, y);
                    tile.hasRoad = roadMap.isRoad[x, y];
                    tile.roadSegment = roadMap.segment[x, y];
                    tile.roadMask = roadMap.mask[x, y];
                }
            }

            // Дороги укладываются по траве (GDD §5.1): биом под каждым дорожным тайлом — нейтральный.
            MapRules.PaveRoads(map);

            Debug.LogWarning("[MapGen] Использована резервная карта: равномерные пороги, все биомы проходимы.");
            _bus.PublishMapGenerated(bio);
            _bus.PublishRoadsBuilt(roadMap);
            _bus.PublishMapReady(map);
            return true;
        }

        private float[] RoadCosts()
        {
            var costs = config.roadConfig.roadCostByBiome;
            if (costs != null && costs.Length == config.biomes.Count) return costs;

            costs = new float[config.biomes.Count];
            for (int i = 0; i < costs.Length; i++) costs[i] = 1f;
            return costs;
        }

        private void PlaceTownHall()
        {
            var th = catalog.TownHall();
            if (th == null) return;

            var cell = _map.ConvergencePoint;
            if (!_map.InBounds(cell.x, cell.y)) cell = new GridPos(_map.sizeX / 2, _map.sizeY / 2);

            // Первичная установка ратуши: биом под ней становится травой. Иначе под зданием
            // остаётся лес или гора, а на клетке висит ресурс, который никто не добывает.
            MapRules.ClearToGrass(_map, cell.x, cell.y);

            var b = BuildingPlacement.Instantiate(_reg, th, cell);
            _bus.PublishBuildingPlaced(b.id, cell);
            _bus.PublishTileChanged(cell.x, cell.y);
        }

        private void GiveStartingResources()
        {
            if (config.ruleConfig.startingResources == null) return;

            foreach (var r in config.ruleConfig.startingResources)
            {
                if (r.resource == ResourceId.Gold)
                {
                    var th = _reg.TownHall;
                    if (th != null) th.gatheredBuffer += r.amount;
                }
                else
                {
                    _pool.AddToStorage(r.resource, r.amount);
                }
            }
        }

        private void SpawnStartingUnits()
        {
            var start = _reg.TownHall != null ? _reg.TownHall.cell : _map.ConvergencePoint;
            int count = Mathf.Max(0, config.ruleConfig.startingUnitCount);

            for (int i = 0; i < count; i++)
            {
                var cell = FindFreeNear(start, i);
                _units.Spawn(ProfessionId.Resident, cell);
            }
        }

        private GridPos FindFreeNear(GridPos center, int offset)
        {
            for (int r = 1; r < 10; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;

                        int x = center.x + dx, y = center.y + dy;
                        if (!_map.InBounds(x, y)) continue;

                        var t = _map.Get(x, y);
                        if (t.unitId >= 0 || t.buildingId >= 0) continue;
                        if (_map.biomeDefs[t.biome].passability <= 1) continue;
                        if (MapRules.IsMountain(_map.biomeDefs[t.biome])) continue;

                        if (offset-- <= 0) return new GridPos(x, y);
                    }
                }
            }

            return center;
        }

        private void WireCallbacks()
        {
            _buildings.RequestWorker = (prof, cell) => FindFreeWorker(prof, cell);
            _buildings.OnCycleCompleted = OnBuildingCycle;
            _buildings.Available = _pool.Available;

            // Ресурс, снятый с клетки при постройке (BuildingConfig.harvestOnBuild), — в хранилище.
            _buildings.OnHarvestOnBuild = (resource, amount) => _pool.AddToStorage(resource, amount);

            _economy.OnStarved = u => _combat.DamageUnit(u, 9999);
            // Ред. 43: дозорный гибнет вместе с разрушенной башней (BuildingSystem.Destroy).
            _buildings.KillUnit = u => _combat.DamageUnit(u, 9999);
            _combat.OnUnitKilled = _ => { };
            _combat.MoveRequest = (u, cell) => _units.MoveTowards(u, cell);
            _units.OnDelivered = u => _economy.OnWorkerCycleCompleted(u);

            // Пул ратуши: сначала он, затем профильные склады (EconomyConfig.poolCapacity).
            _units.Store = (resource, amount) => _pool.AddToStorage(resource, amount);
            _ai.PoolHasRoom = _pool.PoolHasRoom;
            _ai.Available = _pool.Available;
            _combat.FindReceiver = _ai.FindReceiver;
            _units.FindReceiver = _ai.FindReceiver;
        }

        private int FindFreeWorker(ProfessionId prof, GridPos near)
        {
            RuntimeUnit best = null;
            int bestD = int.MaxValue;

            foreach (var u in _reg.AliveUnits())
            {
                if (u.IsEnemy || u.IsDead) continue;
                if (u.state != UnitState.Free && u.state != UnitState.Patrolling) continue;
                if (u.mobilized) continue;   // ополченец не отвлекается на работу
                // Ред. 40: назначение свободного работника в здание — наивысший приоритет.
                // Флаг «Внимание», поиск лута и патруль — свободные поручения: работник их
                // бросает, а флаг при назначении освобождается (см. BuildingSystem.AssignWorker).
                // Бегство от врага назначение не отменяет: как только враг уйдёт из виду,
                // работник пойдёт к зданию.
                // В башню берётся воин, на посту он становится дозорным (GDD §9.2).
                if (prof == ProfessionId.Watchman && u.profession != ProfessionId.Warrior) continue;
                if (prof == ProfessionId.Resident && u.profession != ProfessionId.Resident) continue;
                if (prof == ProfessionId.Warrior && u.profession != ProfessionId.Warrior) continue;
                if (prof == ProfessionId.Archer && u.profession != ProfessionId.Archer) continue;

                int d = MapRules.Distance(u.cell, near);
                if (d >= bestD) continue;

                bestD = d;
                best = u;
            }

            if (best == null) return -1;

            best.hasPatrol = false;
            return best.id;
        }

        private void OnBuildingCycle(RuntimeBuilding b)
        {
            if (b.cfg.hasProducedUnit)
            {
                SpawnProducedUnit(b);
                return;
            }

            if (b.workerId >= 0
                && _reg.units.TryGetValue(b.workerId, out var worker)
                && !worker.IsCombat)
            {
                _economy.OnWorkerCycleCompleted(worker);
            }
        }

        private void SpawnProducedUnit(RuntimeBuilding b)
        {
            GridPos cell = b.cell;
            int consumed = _buildings.ConsumedWorkerId;

            if (consumed >= 0 && _reg.units.TryGetValue(consumed, out var w))
            {
                cell = w.cell;
                _reg.RemoveUnit(w);
                _bus.PublishUnitDied(consumed, cell);   // убираем спрайт «призрака»
            }

            _buildings.ConsumedWorkerId = -1;

            var tile = _map.Get(cell);
            if (tile.unitId >= 0 || tile.buildingId >= 0) cell = FindFreeNear(b.cell, 0);

            ProfessionId produced = b.cfg.producedUnit;

            // Казарма (и любое здание с hasProducedUnit) выпускает строго ту профессию,
            // что задана в BuildingConfig.producedUnit. Лучник появляется только у здания,
            // у которого producedUnit = Archer (ред. 31: подмена каждого второго воина
            // на лучника убрана — из-за неё второй юнит терял спрайт).

            var spawned = _units.Spawn(produced, cell);
            spawned.homeBuildingId = -1;
        }

        private void StartWaves()
        {
            if (waveSpawner == null) return;

            waveSpawner.Bus = _bus;
            waveSpawner.Map = _map;
            waveSpawner.Begin(config.ruleConfig);
            waveSpawner.StartWaves();
        }

        private void PrepareSprites()
        {
            if (mapView == null) return;

            int n = Mathf.Max(1, config.biomes.Count);

            if (mapView.biomeColors == null || mapView.biomeColors.Length == 0)
            {
                if (generateFallbackSprites)
                {
                    mapView.biomeColors = new Sprite[n];
                    mapView.biomeColorsDepleted = new Sprite[n];

                    for (int i = 0; i < n; i++)
                    {
                        Color c = Color.HSVToRGB(i / (float)n, 0.55f, 0.75f);
                        mapView.biomeColors[i] = FallbackSprites.CreateDiamond(64, c);
                        mapView.biomeColorsDepleted[i] = FallbackSprites.CreateDiamond(64, new Color(0.35f, 0.33f, 0.3f));
                    }
                }
                else
                {
                    Debug.LogWarning("[View] Не назначены спрайты биомов (biomeColors): карта будет невидимой.");
                }
            }

            // Выработанные тайлы: если набор не задан, повторяем основной.
            // Иначе при выработке клетка остаётся без спрайта и просто исчезает.
            if ((mapView.biomeColorsDepleted == null || mapView.biomeColorsDepleted.Length == 0)
                && mapView.biomeColors != null && mapView.biomeColors.Length > 0)
            {
                mapView.biomeColorsDepleted = (Sprite[])mapView.biomeColors.Clone();
                Debug.Log("[View] biomeColorsDepleted не задан — используется основной набор тайлов.");
            }

            // Кольцо вокруг карты — оформление границы (GDD §5.6).
            if (mapView.borderSprite == null)
                mapView.borderSprite = FallbackSprites.CreateDiamond(600, new Color(0.16f, 0.16f, 0.19f));

            // 16 ячеек: индекс = значение SegmentType (0 = None, 1..15 = сегменты).
            if (mapView.roadSprites == null || mapView.roadSprites.Length < 16)
            {
                mapView.roadSprites = new Sprite[16];

                if (config.roadSpriteConfig != null)
                {
                    for (int i = 1; i < 16; i++)
                        mapView.roadSprites[i] = config.roadSpriteConfig.Get((SegmentType)i);
                }

                for (int i = 1; i < 16; i++)
                    if (mapView.roadSprites[i] == null)
                        mapView.roadSprites[i] = FallbackSprites.CreateDiamond(64, new Color(0.55f, 0.45f, 0.3f));

                if (config.roadSpriteConfig == null)
                    Debug.LogWarning("[View] Спрайты дорог не назначены: используются коричневые ромбы. " +
                                     "Заполните MapViewSystem.roadSprites (16 ячеек) или ConfigRoot.roadSpriteConfig.");
            }

            if (mapView.buildingIdle == null) mapView.buildingIdle = FallbackSprites.CreateSquare(24, new Color(0.6f, 0.6f, 0.65f));
            if (mapView.buildingWork == null) mapView.buildingWork = FallbackSprites.CreateSquare(24, new Color(0.85f, 0.75f, 0.3f));
            if (mapView.buildingDamaged == null) mapView.buildingDamaged = FallbackSprites.CreateSquare(24, new Color(0.75f, 0.3f, 0.25f));
            if (mapView.buildingDestroyed == null) mapView.buildingDestroyed = FallbackSprites.CreateSquare(24, new Color(0.25f, 0.2f, 0.2f));

            // Массив по профессиям: индекс = (int)ProfessionId, всего ConfigRoot.ProfessionCount = 4.
            // Ред. 31: длина доводится до 4, и КАЖДАЯ пустая ячейка получает круг-заглушку —
            // иначе юнит профессии без спрайта (лучник) рождался невидимым, «без спрайта».
            const int unitSlots = ConfigRoot.ProfessionCount;

            if (mapView.unitSprites == null || mapView.unitSprites.Length < unitSlots)
                System.Array.Resize(ref mapView.unitSprites, unitSlots);

            for (int i = 0; i < unitSlots; i++)
            {
                if (mapView.unitSprites[i] != null) continue;

                Color c;
                switch ((ProfessionId)i)
                {
                    case ProfessionId.Resident: c = new Color(0.9f, 0.9f, 0.75f); break;
                    case ProfessionId.Warrior:  c = new Color(0.85f, 0.3f, 0.3f); break;
                    case ProfessionId.Watchman: c = new Color(0.35f, 0.6f, 0.9f); break;
                    case ProfessionId.Archer:   c = new Color(0.75f, 0.55f, 0.25f); break;
                    default:                    c = new Color(0.7f, 0.7f, 0.7f); break;
                }
                mapView.unitSprites[i] = FallbackSprites.CreateCircle(20, c);
            }

            // Костюмы жителя: 0 свободный, 1 фермер, 2 лесоруб, 3 шахтёр.
            if (mapView.costumeSprites == null || mapView.costumeSprites.Length < 4)
            {
                mapView.costumeSprites = new Sprite[4];
                mapView.costumeSprites[(int)UnitCostume.Free] = FallbackSprites.CreateCircle(20, new Color(0.90f, 0.87f, 0.72f));
                mapView.costumeSprites[(int)UnitCostume.Farmer] = FallbackSprites.CreateCircle(20, new Color(0.55f, 0.78f, 0.32f));
                mapView.costumeSprites[(int)UnitCostume.Forester] = FallbackSprites.CreateCircle(20, new Color(0.62f, 0.42f, 0.22f));
                mapView.costumeSprites[(int)UnitCostume.Miner] = FallbackSprites.CreateCircle(20, new Color(0.58f, 0.60f, 0.66f));
            }

            // Анимации-заглушки: без них юниты остаются статичными кругами.
            if (mapView.unitAnimations == null && buildPlaceholderAnimations)
            {
                mapView.unitAnimations = PlaceholderAnimations.CreateLibrary();
                Debug.Log("[View] Анимации не назначены: собраны заглушки, " +
                          mapView.unitAnimations.CountFilled() + " сетов из " +
                          UnitAnimationLibrary.ExpectedSetCount + ".");
            }

            // Враг: заглушка ставится только тогда, когда анимации врага действительно нечем
            // показать. Иначе круг навсегда перекрывает нарисованные листы unit_enemy_*.
            bool hasEnemyGraphics = mapView.unitAnimations != null
                                    && (mapView.unitAnimations.HasEnemySets
                                        || (mapView.enemyFallsBackToPeacefulSets
                                            && mapView.unitAnimations.HasPeacefulSets));

            if (mapView.enemySprite == null && generateFallbackSprites && !hasEnemyGraphics)
                mapView.enemySprite = FallbackSprites.CreateCircle(20, new Color(0.42f, 0.08f, 0.10f));

            // Врата: статичный спрайт на все четыре стороны — резерв, если нет анимаций.
            if (mapView.gateAnimations == null
                && (mapView.gateSprites == null || mapView.gateSprites.Length < 4))
            {
                mapView.gateSprites = new Sprite[4];
                var gate = FallbackSprites.CreateGate(32, new Color(0.58f, 0.55f, 0.50f), new Color(0.12f, 0.10f, 0.09f));
                for (int i = 0; i < 4; i++) mapView.gateSprites[i] = gate;
            }
        }
    }
}
