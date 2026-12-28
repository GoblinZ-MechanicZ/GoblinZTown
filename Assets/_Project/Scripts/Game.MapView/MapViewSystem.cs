using System;
using System.Collections;
using System.Collections.Generic;
using Game.Config;
using Game.Contracts;
using Game.Entities;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>Связка «профессия → спрайт» для инспектора.</summary>
    [Serializable]
    public sealed class UnitSpriteBinding
    {
        public ProfessionId profession = ProfessionId.Resident;
        public Sprite sprite;
    }

    /// <summary>Связка «id здания → четыре спрайта состояний» для инспектора.</summary>
    [Serializable]
    public sealed class BuildingSpriteBinding
    {
        [Tooltip("id здания = порядок в BuildingCatalog")]
        public int buildingId;
        public Sprite idle;
        public Sprite work;
        public Sprite damaged;
        public Sprite destroyed;

        public Sprite For(BuildingState state)
        {
            switch (state)
            {
                case BuildingState.InProgress: return work;
                case BuildingState.Damaged: return damaged;
                case BuildingState.Destroyed: return destroyed;
                default: return idle;
            }
        }
    }

    /// <summary>Ред. 48: набор спрайтов-вариантов тайла одного биома для инспектора.</summary>
    [Serializable]
    public sealed class BiomeTileVariants
    {
        [Tooltip("Подпись биома для инспектора: Вода, Песок, Трава, Лес, Горы, Руины. Номер биома задаёт позиция набора в массиве.")]
        public string label;

        [Tooltip("Спрайты-варианты тайла этого биома (например, у леса — 4 разных тайла леса). " +
                 "Генератор берёт один случайный. Пусто — общий спрайт biomeColors[номер биома].")]
        public Sprite[] sprites;
    }

    /// <summary>
    /// Отрисовка карты, зданий, юнитов и лута. Только читает MapState (P3), на события подписывается сам.
    /// </summary>
    public sealed class MapViewSystem : MonoBehaviour, IMapReady, ITileChanged, IBuildingPlaced,
        IBuildingStatusChanged, IBuildingDestroyed, IUnitSpawned, IUnitStateChanged, IUnitDied,
        ITowerShot
    {
        private const int LayerTile = 0;
        private const int LayerRoad = 1;
        private const int LayerGate = 2;
        private const int LayerLoot = 3;
        private const int LayerBuilding = 4;
        private const int LayerFlag = 5;
        private const int LayerUnit = 6;
        private const int DepthStride = 8;

        public ViewConfig viewConfig;

        [Header("Тайлы и дороги (если пусто — заглушки)")]
        public Sprite[] biomeColors;
        public Sprite[] biomeColorsDepleted;

        [Header("Тайлы: варианты по биомам (позиция = номер биома: 0 Вода, 1 Песок, 2 Трава, 3 Лес, 4 Горы, 5 Руины)")]
        [Tooltip("Ред. 48: для каждого биома — свой список спрайтов-вариантов (например, «Лес» — 4 разных тайла леса). " +
                 "Генератор берёт вариант случайно по координатам клетки; правило выбора — ViewConfig.tileVariantRule " +
                 "(Hash — постоянный для клетки, Random — новый на каждое обновление, AllFirst — всегда первый). " +
                 "Пусто или список пуст — один спрайт из biomeColors.")]
        public BiomeTileVariants[] biomeTileVariants;

        [Tooltip("Ред. 48: то же для выработанных клеток (лес → вырубка, горы → поляна). Пусто — biomeColorsDepleted.")]
        public BiomeTileVariants[] biomeTileVariantsDepleted;

        public Sprite[] roadSprites;

        [Header("Здания: общий набор (запасной)")]
        public Sprite buildingIdle;
        public Sprite buildingWork;
        public Sprite buildingDamaged;
        public Sprite buildingDestroyed;

        [Header("Здания по id (приоритетнее общего набора)")]
        public BuildingSpriteBinding[] buildingSpriteBindings;

        [Header("Юниты: запасной массив по профессии")]
        public Sprite[] unitSprites;

        [Header("Юниты по профессиям (приоритетнее unitSprites)")]
        public UnitSpriteBinding[] unitSpriteBindings;

        [Header("Костюмы жителей: 0 свободный, 1 фермер, 2 лесоруб, 3 шахтёр")]
        public Sprite[] costumeSprites;

        [Header("Враг (ProfessionId.Warrior + IsEnemy в симуляции)")]
        public Sprite enemySprite;

        [Tooltip("Если листов unit_enemy_* ещё нет, враг берёт мирный сет той же профессии")]
        public bool enemyFallsBackToPeacefulSets = true;

        [Header("Анимации: профессия + костюм + направление × 6 действий")]
        public UnitAnimationLibrary unitAnimations;

        [Header("Анимации зданий по id (приоритетнее статичных спрайтов)")]
        public BuildingAnimationLibrary buildingAnimations;

        [Header("Надписи голода над юнитом: чёрный текст на красном фоне")]
        [Tooltip("Цвет фона плашки голода")]
        public Color hungerLabelBackColor = new Color(0.80f, 0.12f, 0.12f, 0.92f);

        [Tooltip("Цвет текста плашки голода")]
        public Color hungerLabelTextColor = Color.black;

        [Tooltip("Шрифт плашки голода. Пусто — берётся шрифт HUD из HudConfig, затем шрифт GUI. " +
                 "Нужен для WebGL: динамический шрифт по умолчанию там не рисует кириллицу.")]
        public Font hungerLabelFont;

        [Header("Анимации врат по стороне периметра (приоритетнее статичных спрайтов)")]
        public GateAnimationLibrary gateAnimations;

        [Header("Врата на входах в долину: 0 лево, 1 низ, 2 право, 3 верх")]
        public Sprite[] gateSprites;
        public bool showGates = true;

        [Header("Лут: 0 камень, 1 дерево, 2 пища, 3 золото")]
        public Sprite[] lootSprites;

        [Tooltip("Размер иконки лута долей ширины тайла: 0.4 — чуть меньше половины клетки")]
        public float lootIconScale = 0.4f;

        [Header("Стрела башни (если пусто — заглушка FallbackSprites.CreateArrow)")]
        public Sprite arrowSprite;

        [Tooltip("Спрайт стрелы лучника (ред. 29). Пусто — используется arrowSprite.")]
        public Sprite archerArrowSprite;

        [Tooltip("Высота подъёма стрелы над прямой, долей длины полёта: 0.35 — заметная дуга.")]
        public float arrowArcFraction = 0.35f;

        [Tooltip("Скорость полёта стрелы, клеток в секунду. Рекомендовано: 7.")]
        public float arrowSpeed = 7f;

        [Header("Кольцо вокруг карты: только оформление границы, в MapState его нет")]
        public Sprite borderSprite;
        public bool showBorder = true;

        private MapState _map;
        private TileView[,] _tileViews;
        private readonly Dictionary<int, BuildingView> _buildingViews = new Dictionary<int, BuildingView>();
        private readonly Dictionary<int, UnitView> _unitViews = new Dictionary<int, UnitView>();
        private readonly Dictionary<ProfessionId, Sprite> _unitByProfession = new Dictionary<ProfessionId, Sprite>();
        private readonly Dictionary<int, BuildingSpriteBinding> _buildingById = new Dictionary<int, BuildingSpriteBinding>();
        private readonly List<int> _removeUnits = new List<int>();
        private readonly HashSet<int> _warnedCostumes = new HashSet<int>();
        private readonly List<GridPos> _gateCells = new List<GridPos>();

        private EntityRegistry _reg;
        private IEventBus _bus;
        private Transform _tileRoot, _buildingRoot, _unitRoot, _lootRoot, _arrowRoot, _flagRoot;
        private bool _warnedNoRoadSprite;

        private float _gateTimer;
        private int _gateFrame;

        private sealed class LootView
        {
            public GameObject go;
            public SpriteRenderer renderer;
            public bool shown;
            public ResourceId resource;
            public GridPos cell;
        }

        private readonly Dictionary<int, LootView> _lootViews = new Dictionary<int, LootView>();
        private readonly List<int> _removeLoot = new List<int>();

        // Коровы (ред. 45): объект карты, не юнит — свой вид и свой список.
        private sealed class CowView
        {
            public GameObject go;
            public SpriteRenderer renderer;
            public GridPos cell;
            public bool hasVisualCell;
            public Vector3 moveFrom, moveTo;
            public float moveElapsed, moveDuration;
            public float animTime;
        }

        private Transform _cowRoot;
        private readonly Dictionary<int, CowView> _cowViews = new Dictionary<int, CowView>();
        private readonly List<int> _removeCows = new List<int>();
        private Sprite _cowFallback;

        private sealed class FlagView
        {
            public GameObject go;
            public SpriteRenderer renderer;
            public Sprite sprite;
            public GridPos cell;
            public bool seen;
        }

        private readonly Dictionary<int, FlagView> _attentionFlagViews = new Dictionary<int, FlagView>();
        private readonly Dictionary<int, FlagView> _patrolFlagViews = new Dictionary<int, FlagView>();
        private Sprite _attentionFallback;
        private Sprite _patrolFallback;

        private static int SortingOrder(int x, int y, int layer) => (x + y) * DepthStride + layer;

        /// <summary>
        /// Порядок отрисовки по мировой позиции, а не по клетке. Во время плавного шага
        /// (ред. 30) юнит стоит между клетками, и его глубина (x + y) промежуточная.
        /// Ред. 32: порядок брался по клетке назначения, поэтому шаг «в глубину» (x + y
        /// уменьшается) мгновенно уводил юнита под тайлы, через которые он идёт.
        /// </summary>
        private static int SortingOrderAt(Vector3 position, int layer)
        {
            float h = Mathf.Max(0.0001f, Isometry.TileH * Isometry.VerticalScale);
            float depth = -position.y / h;   // x + y из Isometry.ToWorld
            return Mathf.RoundToInt(depth * DepthStride) + layer;
        }

        public void Initialize(EntityRegistry reg, MapState map, IEventBus bus)
        {
            _reg = reg;
            _map = map;
            _bus = bus;

            BuildSpriteMaps();

            if (viewConfig != null)
            {
                Isometry.TileW = Mathf.Max(0.1f, viewConfig.tileWidth);
                Isometry.TileH = Mathf.Max(0.05f, viewConfig.tileHeight);
            }

            _tileRoot = new GameObject("Tiles").transform;
            _buildingRoot = new GameObject("Buildings").transform;
            _unitRoot = new GameObject("Units").transform;
            _lootRoot = new GameObject("Loot").transform;
            _arrowRoot = new GameObject("Arrows").transform;
            _flagRoot = new GameObject("Flags").transform;
            _cowRoot = new GameObject("Cows").transform;

            BuildTiles();
            CollectGateCells();
            EnsureLootSprites();

            bus?.Subscribe(this);
        }

        /// <summary>Собирает словари «профессия → спрайт» и «id здания → набор».</summary>
        private void BuildSpriteMaps()
        {
            _unitByProfession.Clear();
            if (unitSpriteBindings != null)
            {
                for (int i = 0; i < unitSpriteBindings.Length; i++)
                {
                    var b = unitSpriteBindings[i];
                    if (b != null && b.sprite != null) _unitByProfession[b.profession] = b.sprite;
                }
            }

            // Совместимость со старым массивом: индекс = (int)ProfessionId.
            if (unitSprites != null)
            {
                for (int i = 0; i < unitSprites.Length; i++)
                {
                    var key = (ProfessionId)i;
                    if (unitSprites[i] != null && !_unitByProfession.ContainsKey(key))
                        _unitByProfession[key] = unitSprites[i];
                }
            }

            _buildingById.Clear();
            if (buildingSpriteBindings != null)
            {
                for (int i = 0; i < buildingSpriteBindings.Length; i++)
                {
                    var b = buildingSpriteBindings[i];
                    if (b != null) _buildingById[b.buildingId] = b;
                }
            }
        }

        /// <summary>
        /// Статичный спрайт юнита: враг → костюм жителя → профессия → старый массив.
        /// Это запасной путь: при наличии сета анимация важнее (см. PlayUnitAnimation).
        /// </summary>
        private Sprite UnitSpriteFor(ProfessionId profession, UnitCostume costume, bool isEnemy = false)
        {
            if (isEnemy && enemySprite != null) return enemySprite;

            if (profession == ProfessionId.Resident && costumeSprites != null
                && (int)costume >= 0 && (int)costume < costumeSprites.Length)
            {
                var byCostume = costumeSprites[(int)costume];
                if (byCostume != null) return byCostume;
            }

            if (_unitByProfession.TryGetValue(profession, out var sprite) && sprite != null) return sprite;

            int i = (int)profession;
            if (unitSprites != null && i >= 0 && i < unitSprites.Length) sprite = unitSprites[i];

            // Ред. 31: юнит не должен остаться без спрайта (невидимым). Если ни привязки,
            // ни массива не дали картинку — рисуем круг-заглушку цвета профессии один раз.
            if (sprite == null) sprite = EnsureFallbackUnitSprite(profession, isEnemy);
            return sprite;
        }

        private readonly Dictionary<ProfessionId, Sprite> _fallbackUnitSprites =
            new Dictionary<ProfessionId, Sprite>();

        private Sprite EnsureFallbackUnitSprite(ProfessionId profession, bool isEnemy)
        {
            if (isEnemy && enemySprite != null) return enemySprite;

            if (_fallbackUnitSprites.TryGetValue(profession, out var cached) && cached != null) return cached;

            Color c;
            if (isEnemy) c = new Color(0.42f, 0.08f, 0.10f);
            else
            {
                switch (profession)
                {
                    case ProfessionId.Resident: c = new Color(0.9f, 0.9f, 0.75f); break;
                    case ProfessionId.Warrior:  c = new Color(0.85f, 0.3f, 0.3f); break;
                    case ProfessionId.Watchman: c = new Color(0.35f, 0.6f, 0.9f); break;
                    case ProfessionId.Archer:   c = new Color(0.75f, 0.55f, 0.25f); break;
                    default:                    c = new Color(0.7f, 0.7f, 0.7f); break;
                }
            }

            var sprite = FallbackSprites.CreateCircle(20, c);
            _fallbackUnitSprites[profession] = sprite;
            return sprite;
        }

        private Sprite BuildingSpriteFor(int buildingId, BuildingState state)
        {
            if (_buildingById.TryGetValue(buildingId, out var set) && set != null)
            {
                var sprite = set.For(state);
                if (sprite != null) return sprite;
            }

            switch (state)
            {
                case BuildingState.InProgress: return buildingWork;
                case BuildingState.Damaged: return buildingDamaged;
                case BuildingState.Destroyed: return buildingDestroyed;
                default: return buildingIdle;
            }
        }

        private void BuildTiles()
        {
            int sx = _map.sizeX, sy = _map.sizeY;
            _tileViews = new TileView[sx, sy];

            for (int x = 0; x < sx; x++)
            {
                for (int y = 0; y < sy; y++)
                {
                    var go = new GameObject($"Tile_{x}_{y}", typeof(SpriteRenderer));
                    go.transform.SetParent(_tileRoot, false);

                    var view = go.AddComponent<TileView>();
                    view.x = x;
                    view.y = y;
                    view.tileRenderer = go.GetComponent<SpriteRenderer>();

                    go.transform.position = Isometry.ToWorld(x, y, 0f);

                    var startTile = _map.Get(x, y);
                    view.tileRenderer.sprite = TileSpriteFor(x, y, startTile.biome, startTile.depleted);
                    view.tileRenderer.sortingOrder = SortingOrder(x, y, LayerTile);

                    var roadGo = new GameObject("Road", typeof(SpriteRenderer));
                    roadGo.transform.SetParent(_tileRoot, false);
                    roadGo.transform.position = Isometry.ToWorld(x, y, 0.005f);

                    var roadSr = roadGo.GetComponent<SpriteRenderer>();
                    roadSr.sortingOrder = SortingOrder(x, y, LayerRoad);
                    roadSr.enabled = false;
                    view.roadRenderer = roadSr;

                    var gateGo = new GameObject("Gate", typeof(SpriteRenderer));
                    gateGo.transform.SetParent(_tileRoot, false);
                    gateGo.transform.position = Isometry.ToWorld(x, y, 0.008f);

                    var gateSr = gateGo.GetComponent<SpriteRenderer>();
                    gateSr.sortingOrder = SortingOrder(x, y, LayerGate);
                    gateSr.enabled = false;
                    view.gateRenderer = gateSr;

                    _tileViews[x, y] = view;
                }
            }

            for (int x = 0; x < sx; x++)
                for (int y = 0; y < sy; y++)
                    RefreshTile(x, y);

            BuildBorderRing(sx, sy);
        }

        /// <summary>Список клеток входов: врата анимируются только на них.</summary>
        private void CollectGateCells()
        {
            _gateCells.Clear();
            if (_map == null) return;

            for (int x = 0; x < _map.sizeX; x++)
            {
                for (int y = 0; y < _map.sizeY; y++)
                {
                    if (_map.IsEntrance(x, y)) _gateCells.Add(new GridPos(x, y));
                }
            }
        }

        /// <summary>
        /// Кольцо непроходимых тайлов вокруг карты (GDD §5.6). Это не игровые клетки:
        /// в MapState их нет, клики по ним невозможны, разрушить их нельзя.
        /// </summary>
        private void BuildBorderRing(int sx, int sy)
        {
            if (!showBorder || borderSprite == null) return;

            for (int x = -1; x <= sx; x++)
            {
                for (int y = -1; y <= sy; y++)
                {
                    bool edge = x == -1 || y == -1 || x == sx || y == sy;
                    if (!edge) continue;

                    var go = new GameObject($"Border_{x}_{y}", typeof(SpriteRenderer));
                    go.transform.SetParent(_tileRoot, false);
                    go.transform.position = Isometry.ToWorld(x, y, 0f);
                    go.transform.localScale = Isometry.ScaleToTile(borderSprite);

                    var sr = go.GetComponent<SpriteRenderer>();
                    sr.sprite = borderSprite;
                    sr.sortingOrder = SortingOrder(x, y, LayerTile);
                }
            }
        }

        private static Sprite SpriteFor(Sprite[] set, int index)
        {
            if (set == null || set.Length == 0) return null;
            if (index < 0 || index >= set.Length) return set[0];
            return set[index];
        }

        /// <summary>
        /// Ред. 48: спрайт тайла для клетки (x, y). Сначала — вариант из набора биома
        /// (biomeTileVariants, для выработанных клеток — biomeTileVariantsDepleted);
        /// набора нет или он пуст — общий спрайт biomeColors[биом], как раньше.
        /// </summary>
        private Sprite TileSpriteFor(int x, int y, int biome, bool depleted)
        {
            var sets = depleted ? biomeTileVariantsDepleted : biomeTileVariants;
            if (sets != null && biome >= 0 && biome < sets.Length && sets[biome] != null)
            {
                var sprites = sets[biome].sprites;
                if (sprites != null && sprites.Length > 0)
                {
                    var variant = sprites[PickTileVariant(x, y, sprites.Length)];
                    if (variant != null) return variant;
                }
            }

            return SpriteFor(depleted ? biomeColorsDepleted : biomeColors, biome);
        }

        /// <summary>
        /// Ред. 48: номер варианта тайла для клетки. Правило — ViewConfig.tileVariantRule:
        /// Hash — один и тот же вариант у клетки (не мигает при обновлении тайла),
        /// Random — случайный на каждое обновление, AllFirst — всегда первый вариант.
        /// </summary>
        private int PickTileVariant(int x, int y, int count)
        {
            if (count <= 1) return 0;

            var rule = viewConfig != null ? viewConfig.tileVariantRule : TileVariantRule.Hash;

            switch (rule)
            {
                case TileVariantRule.AllFirst:
                    return 0;
                case TileVariantRule.Random:
                    return UnityEngine.Random.Range(0, count);
                default:
                    unchecked
                    {
                        uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663);
                        h ^= h >> 13;
                        h *= 0x5bd1e995u;
                        h ^= h >> 15;
                        return (int)(h % (uint)count);
                    }
            }
        }

        private void RefreshTile(int x, int y)
        {
            if (_tileViews == null || _map == null || !_map.InBounds(x, y)) return;

            var view = _tileViews[x, y];
            var tile = _map.Get(x, y);

            var tileSprite = TileSpriteFor(x, y, tile.biome, tile.depleted);

            view.tileRenderer.sprite = tileSprite;
            view.transform.localScale = Isometry.ScaleToTile(tileSprite);

            RefreshGate(x, y, view);

            bool hasRoad = tile.hasRoad
                           || (_map.roadMap != null && _map.roadMap.InBounds(x, y) && _map.roadMap.isRoad[x, y]);

            if (!hasRoad)
            {
                view.roadRenderer.enabled = false;
                return;
            }

            var roadSprite = SpriteFor(roadSprites, (int)_map.roadMap.segment[x, y]);
            if (roadSprite == null)
            {
                view.roadRenderer.enabled = false;
                if (!_warnedNoRoadSprite)
                {
                    _warnedNoRoadSprite = true;
                    Debug.LogWarning("[View] Дорога есть в данных, но спрайты дорог не назначены " +
                                     "(MapViewSystem.roadSprites пуст).");
                }
                return;
            }

            view.roadRenderer.enabled = true;
            view.roadRenderer.sprite = roadSprite;
            view.roadRenderer.transform.localScale = Isometry.ScaleToTile(roadSprite);
        }

        /// <summary>Врата рисуются только на клетках входов; ориентация — по стороне периметра.</summary>
        private void RefreshGate(int x, int y, TileView view)
        {
            if (view.gateRenderer == null) return;

            if (!showGates || !_map.IsEntrance(x, y))
            {
                view.gateRenderer.enabled = false;
                return;
            }

            ApplyGateSprite(x, y, view);
        }

        /// <summary>
        /// Кадр врат: сначала анимированный набор стороны, иначе статичный спрайт.
        /// Масштаб пересчитывается под каждый кадр — листы могут быть крупнее тайла.
        /// </summary>
        private void ApplyGateSprite(int x, int y, TileView view)
        {
            if (view == null || view.gateRenderer == null) return;

            int side = SideOf(x, y);
            Sprite sprite = null;

            var set = gateAnimations != null ? gateAnimations.Find(side) : null;

            if (set != null)
            {
                int n = set.frames.Length;
                sprite = set.frames[((_gateFrame % n) + n) % n];
            }

            if (sprite == null) sprite = SpriteFor(gateSprites, side);

            view.gateRenderer.enabled = sprite != null;
            if (sprite == null) return;

            view.gateRenderer.sprite = sprite;
            view.gateRenderer.transform.localScale = Isometry.ScaleToTile(sprite);
        }

        /// <summary>0 — левая сторона, 1 — нижняя, 2 — правая, 3 — верхняя.</summary>
        private int SideOf(int x, int y)
        {
            if (x <= 0) return 0;
            if (y >= _map.sizeY - 1) return 1;
            if (x >= _map.sizeX - 1) return 2;
            return 3;
        }

        /// <summary>Единый таймер кадров врат: все входы мигают в одной фазе.</summary>
        private void TickGates(float dt)
        {
            if (!showGates || gateAnimations == null || _gateCells.Count == 0) return;

            float frameTime = 1f / Mathf.Max(1f, gateAnimations.fps);

            _gateTimer += dt;
            if (_gateTimer < frameTime) return;

            while (_gateTimer >= frameTime) _gateTimer -= frameTime;

            _gateFrame++;

            for (int i = 0; i < _gateCells.Count; i++)
            {
                var c = _gateCells[i];
                if (!_map.InBounds(c.x, c.y)) continue;

                ApplyGateSprite(c.x, c.y, _tileViews[c.x, c.y]);
            }
        }

        /// <summary>Цветные ромбы вместо спрайтов, чтобы лут был виден до рисования графики.</summary>
        private void EnsureLootSprites()
        {
            if (lootSprites != null && lootSprites.Length >= 4) return;

            var old = lootSprites;
            lootSprites = new Sprite[4];

            for (int i = 0; i < 4; i++)
            {
                if (old != null && i < old.Length && old[i] != null)
                {
                    lootSprites[i] = old[i];
                    continue;
                }

                Color c;
                switch ((ResourceId)i)
                {
                    case ResourceId.Stone: c = new Color(0.62f, 0.62f, 0.66f); break;
                    case ResourceId.Wood: c = new Color(0.55f, 0.36f, 0.18f); break;
                    case ResourceId.Food: c = new Color(0.45f, 0.75f, 0.35f); break;
                    default: c = new Color(0.95f, 0.80f, 0.25f); break;
                }

                lootSprites[i] = FallbackSprites.CreateDiamond(64, c);
            }
        }

        private Sprite LootSpriteFor(ResourceId r)
        {
            if (lootSprites == null) return null;

            int i = (int)r;
            if (i < 0 || i >= lootSprites.Length) return null;
            return lootSprites[i];
        }

        /// <summary>
        /// Лут на карте. Вид не считает время сам: он смотрит на lifetime из данных —
        /// пока он отрицательный, предмет не проявился и подобрать его нельзя (AiSystem).
        /// </summary>
        private void TickLoot(float dt)
        {
            if (_reg == null || _reg.loots == null) return;

            var loots = _reg.loots;
            _removeLoot.Clear();

            for (int i = 0; i < loots.Count; i++)
            {
                var loot = loots[i];
                if (loot == null) continue;

                if (loot.picked)
                {
                    _removeLoot.Add(loot.id);
                    continue;
                }

                LootView view;
                if (!_lootViews.TryGetValue(loot.id, out view))
                {
                    var go = new GameObject($"Loot_{loot.id}", typeof(SpriteRenderer));
                    go.transform.SetParent(_lootRoot, false);

                    view = new LootView
                    {
                        go = go,
                        renderer = go.GetComponent<SpriteRenderer>(),
                        resource = loot.resource,
                        cell = loot.cell
                    };

                    view.renderer.sprite = LootSpriteFor(loot.resource);
                    view.renderer.sortingOrder = SortingOrder(loot.cell.x, loot.cell.y, LayerLoot);
                    view.renderer.enabled = false;

                    _lootViews[loot.id] = view;
                }

                // Пока идёт отсчёт, предмет невидим и не подбирается.
                if (loot.lifetime < 0f)
                {
                    view.renderer.enabled = false;
                    view.shown = false;
                    continue;
                }

                if (!view.shown)
                {
                    view.renderer.enabled = true;
                    view.shown = true;
                }

                if (!view.cell.Equals(loot.cell))
                {
                    view.cell = loot.cell;
                    view.renderer.sortingOrder = SortingOrder(loot.cell.x, loot.cell.y, LayerLoot);
                }

                view.go.transform.position = Isometry.ToWorld(loot.cell.x, loot.cell.y, 0.015f);

                var sprite = view.renderer.sprite;
                if (sprite == null) continue;

                view.go.transform.localScale = Isometry.ScaleByWidth(sprite, Isometry.TileW * lootIconScale);
            }

            if (_removeLoot.Count == 0) return;

            for (int i = 0; i < _removeLoot.Count; i++)
            {
                LootView v;
                if (!_lootViews.TryGetValue(_removeLoot[i], out v)) continue;
                if (v.go != null) Destroy(v.go);
                _lootViews.Remove(_removeLoot[i]);
            }

            _removeLoot.Clear();
        }

        /// <summary>
        /// Коровы (ред. 45): объект карты, не юнит. Кадры — из CowConfig, два состояния:
        /// «гуляет» (walkFrames) и «ждёт» (waitFrames); кадров нет — круг-заглушка.
        /// Шаг плавный, как у юнитов; порядок отрисовки — по мировой позиции.
        /// </summary>
        private void TickCows(float dt)
        {
            if (_reg == null || _reg.cows == null || _cowRoot == null) return;

            var cfg = _reg.cowConfig;
            float stepSeconds = cfg != null ? Mathf.Max(0.05f, cfg.stepSeconds) : 0.35f;
            float scale = cfg != null ? Mathf.Clamp(cfg.scale, 0.1f, 2f) : 0.6f;

            var cows = _reg.cows;

            for (int i = 0; i < cows.Count; i++)
            {
                var cow = cows[i];
                if (cow == null) continue;

                CowView view;
                if (!_cowViews.TryGetValue(cow.id, out view))
                {
                    var go = new GameObject($"Cow_{cow.id}", typeof(SpriteRenderer));
                    go.transform.SetParent(_cowRoot, false);

                    view = new CowView
                    {
                        go = go,
                        renderer = go.GetComponent<SpriteRenderer>()
                    };

                    _cowViews[cow.id] = view;
                }

                var target = Isometry.ToWorld(cow.cell.x, cow.cell.y, 0.02f);

                if (!view.hasVisualCell)
                {
                    view.go.transform.position = target;
                    view.moveFrom = target;
                    view.moveTo = target;
                    view.moveElapsed = 1f;
                    view.moveDuration = 0f;
                    view.cell = cow.cell;
                    view.hasVisualCell = true;
                }
                else if (view.cell.x != cow.cell.x || view.cell.y != cow.cell.y)
                {
                    view.moveFrom = view.go.transform.position;
                    view.moveTo = target;
                    view.moveElapsed = 0f;
                    view.moveDuration = stepSeconds;
                    view.cell = cow.cell;
                }

                bool moving = false;

                if (view.moveDuration > 0f && view.moveElapsed < view.moveDuration)
                {
                    view.moveElapsed += dt;
                    float k = Mathf.Clamp01(view.moveElapsed / view.moveDuration);
                    view.go.transform.position = Vector3.Lerp(view.moveFrom, view.moveTo, k);
                    moving = k < 1f;
                    if (k >= 1f) view.go.transform.position = view.moveTo;
                }
                else
                {
                    view.go.transform.position = target;
                }

                view.animTime += dt;
                view.renderer.sprite = CowSprite(cfg, moving || cow.state == CowState.Walking, cow.facing, view.animTime);

                if (view.renderer.sprite != null)
                    view.go.transform.localScale = Isometry.ScaleByWidth(view.renderer.sprite, Isometry.TileW * scale);

                view.renderer.sortingOrder = SortingOrderAt(view.go.transform.position, LayerLoot);
            }

            // Ушли с карты (украли, лишняя исчезла) — убираем вид.
            _removeCows.Clear();

            foreach (var pair in _cowViews)
            {
                bool alive = false;

                for (int i = 0; i < cows.Count; i++)
                {
                    if (cows[i] != null && cows[i].id == pair.Key) { alive = true; break; }
                }

                if (!alive) _removeCows.Add(pair.Key);
            }

            for (int i = 0; i < _removeCows.Count; i++)
            {
                CowView v;
                if (!_cowViews.TryGetValue(_removeCows[i], out v)) continue;
                if (v.go != null) Destroy(v.go);
                _cowViews.Remove(_removeCows[i]);
            }

            _removeCows.Clear();
        }

        /// <summary>
        /// Кадр коровы (ред. 46): состояние «гуляет» / «ждёт» и направление — вправо
        /// (право-верх и право-низ) или влево. Кадры направления из CowConfig, иначе
        /// общие, для «ждёт» иначе кадры «гуляет», совсем без кадров — круг-заглушка.
        /// </summary>
        private Sprite CowSprite(CowConfig cfg, bool walking, CowFacing facing, float time)
        {
            Sprite[] frames = null;
            float fps = 4f;

            if (cfg != null)
            {
                bool right = facing == CowFacing.Right;

                if (walking)
                {
                    frames = FirstFrames(right ? cfg.walkFramesRight : cfg.walkFramesLeft, cfg.walkFrames);
                    fps = cfg.walkFps;
                }
                else
                {
                    frames = FirstFrames(right ? cfg.waitFramesRight : cfg.waitFramesLeft, cfg.waitFrames);
                    fps = cfg.waitFps;

                    if (frames == null)
                    {
                        frames = FirstFrames(right ? cfg.walkFramesRight : cfg.walkFramesLeft, cfg.walkFrames);
                        fps = cfg.walkFps;
                    }
                }
            }

            if (frames != null && frames.Length > 0)
            {
                int idx = fps > 0.01f ? Mathf.FloorToInt(time * fps) % frames.Length : 0;
                return frames[idx];
            }

            if (_cowFallback == null)
                _cowFallback = FallbackSprites.CreateCircle(24, new Color(0.78f, 0.68f, 0.50f, 1f));

            return _cowFallback;
        }

        private static Sprite[] FirstFrames(Sprite[] a, Sprite[] b)
        {
            if (a != null && a.Length > 0) return a;
            if (b != null && b.Length > 0) return b;
            return null;
        }

        /// <summary>
        /// Флаги ред. 28: «Внимание» на клетке и флаг патруля в центре патруля.
        /// Спрайты берутся из ViewConfig, без них рисуются цветные ромбы-заглушки.
        /// </summary>
        private void TickFlags()
        {
            if (_reg == null) return;

            Sprite attentionSprite = viewConfig != null ? viewConfig.attentionFlagSprite : null;
            if (attentionSprite == null)
            {
                if (_attentionFallback == null)
                    _attentionFallback = FallbackSprites.CreateDiamond(64, new Color(1f, 0.82f, 0.2f, 0.95f));
                attentionSprite = _attentionFallback;
            }

            Sprite patrolSprite = viewConfig != null ? viewConfig.patrolFlagSprite : null;
            if (patrolSprite == null)
            {
                if (_patrolFallback == null)
                    _patrolFallback = FallbackSprites.CreateDiamond(64, new Color(0.25f, 0.6f, 1f, 0.95f));
                patrolSprite = _patrolFallback;
            }

            float scale = viewConfig != null ? Mathf.Clamp(viewConfig.flagScale, 0.1f, 1f) : 0.45f;

            foreach (var pair in _attentionFlagViews) pair.Value.seen = false;
            foreach (var pair in _patrolFlagViews) pair.Value.seen = false;

            var flags = _reg.attentionFlags;
            for (int i = 0; i < flags.Count; i++)
            {
                var f = flags[i];
                if (f == null) continue;
                UpdateFlagView(_attentionFlagViews, f.id, "AttentionFlag_" + f.id, f.cell,
                    attentionSprite, scale);
            }

            foreach (var u in _reg.AliveUnits())
            {
                if (u == null || u.IsEnemy || u.IsDead || !u.hasPatrol) continue;
                UpdateFlagView(_patrolFlagViews, u.id, "PatrolFlag_" + u.id, u.patrolCenter,
                    patrolSprite, scale);
            }

            CleanFlagViews(_attentionFlagViews);
            CleanFlagViews(_patrolFlagViews);
        }

        private void UpdateFlagView(Dictionary<int, FlagView> views, int id, string name, GridPos cell,
            Sprite sprite, float scale)
        {
            if (_flagRoot == null) _flagRoot = new GameObject("Flags").transform;

            FlagView view;
            if (!views.TryGetValue(id, out view) || view.go == null)
            {
                var go = new GameObject(name, typeof(SpriteRenderer));
                go.transform.SetParent(_flagRoot, false);

                view = new FlagView
                {
                    go = go,
                    renderer = go.GetComponent<SpriteRenderer>(),
                    cell = cell
                };

                view.renderer.sprite = sprite;
                view.renderer.sortingOrder = SortingOrder(cell.x, cell.y, LayerFlag);
                views[id] = view;
            }

            view.seen = true;

            if (view.sprite != sprite)
            {
                view.sprite = sprite;
                view.renderer.sprite = sprite;
            }

            if (!view.cell.Equals(cell))
            {
                view.cell = cell;
                view.renderer.sortingOrder = SortingOrder(cell.x, cell.y, LayerFlag);
            }

            view.go.transform.position = Isometry.ToWorld(cell.x, cell.y, 0.025f);
            if (sprite != null)
                view.go.transform.localScale = Isometry.ScaleByWidth(sprite, Isometry.TileW * scale);
        }

        private void CleanFlagViews(Dictionary<int, FlagView> views)
        {
            List<int> remove = null;

            foreach (var pair in views)
            {
                if (pair.Value != null && pair.Value.seen) continue;
                if (remove == null) remove = new List<int>();
                remove.Add(pair.Key);
            }

            if (remove == null) return;

            for (int i = 0; i < remove.Count; i++)
            {
                FlagView v;
                if (!views.TryGetValue(remove[i], out v)) continue;
                if (v != null && v.go != null) Destroy(v.go);
                views.Remove(remove[i]);
            }
        }

        public void OnMapReady(MapState map) { }

        /// <summary>
        /// Выстрел башни: стрела летит навесом от клетки башни к клетке цели.
        /// Сюда приходит и выстрел здания-башни, и выстрел дозорного с поста.
        /// </summary>
        public void OnTowerShot(GridPos from, GridPos to)
        {
            if (_map == null) return;
            if (!_map.InBounds(from.x, from.y) || !_map.InBounds(to.x, to.y)) return;

            if (_arrowRoot == null) _arrowRoot = new GameObject("Arrows").transform;

            // Лучник стреляет своим спрайтом стрелы, если он назначен (ред. 29).
            var shooter = _reg != null ? _reg.UnitAt(from) : null;
            bool archShot = shooter != null && shooter.profession == ProfessionId.Archer;

            Sprite sprite = archShot && archerArrowSprite != null ? archerArrowSprite : arrowSprite;
            if (sprite == null)
            {
                sprite = FallbackSprites.CreateArrow(48, new Color(0.93f, 0.83f, 0.52f, 1f));
                arrowSprite = sprite;
            }

            // Старт — с крыши башни (над тайлом), финиш — над клеткой цели.
            Vector3 a = Isometry.ToWorld(from.x, from.y, 0f) + new Vector3(0f, Isometry.TileH * 1.1f, 0f);
            Vector3 b = Isometry.ToWorld(to.x, to.y, 0f) + new Vector3(0f, Isometry.TileH * 0.25f, 0f);

            var go = new GameObject($"Arrow_{from.x}_{from.y}_{to.x}_{to.y}", typeof(SpriteRenderer));
            go.transform.SetParent(_arrowRoot, false);
            go.transform.position = a;

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = Color.white;
            // Стрела летит над картой: выше любого здания и юнита (их порядок — (x+y)*8+слой).
            sr.sortingOrder = 32000;
            go.transform.localScale = Isometry.ScaleByWidth(sprite, Isometry.TileW * 0.45f);

            var fx = go.AddComponent<ArrowEffect>();
            fx.speed = Mathf.Max(0.5f, arrowSpeed);
            fx.arcHeightFraction = Mathf.Clamp(arrowArcFraction, 0.05f, 1.5f);
            fx.Init(a, b);
        }

        public void OnTileChanged(int x, int y) => RefreshTile(x, y);

        public void OnBuildingPlaced(int id, GridPos cell)
        {
            if (_reg == null || !_reg.buildings.TryGetValue(id, out var b)) return;
            if (_buildingViews.ContainsKey(id)) return;

            var go = new GameObject($"Building_{id}", typeof(SpriteRenderer));
            go.transform.SetParent(_buildingRoot, false);

            var view = go.AddComponent<BuildingView>();
            view.renderer = go.GetComponent<SpriteRenderer>();
            view.buildingId = id;
            view.configId = b.cfg.id;
            // Тонировка цветом категории — только по флагу ViewConfig.tintBuildingsByCategory.
            // По умолчанию выключена: спрайт рисуется в исходных цветах.
            view.renderer.color = viewConfig != null && viewConfig.tintBuildingsByCategory
                ? TintFor(b.cfg)
                : Color.white;

            view.basePosition = Isometry.ToWorld(cell.x, cell.y, 0.01f);
            view.renderer.sortingOrder = SortingOrder(cell.x, cell.y, LayerBuilding);

            ApplyBuildingSprite(view, BuildingSpriteFor(b.cfg.id, BuildingState.Idle));

            _buildingViews[id] = view;
        }

        /// <summary>
        /// Здание масштабируется равномерно по ширине тайла (пропорции спрайта сохраняются),
        /// а его низ ставится на нижнюю вершину ромба: спрайт «стоит» на клетке, а не утопает в ней.
        /// </summary>
        private void ApplyBuildingSprite(BuildingView v, Sprite sprite)
        {
            var scale = Isometry.ScaleByWidth(sprite, Isometry.TileW);
            v.renderer.sprite = sprite;
            v.transform.localScale = scale;

            float h = Isometry.ScaledHeight(sprite, scale);
            v.transform.position = v.basePosition + new Vector3(0f, h * 0.5f - Isometry.TileH * 0.5f, 0f);
        }

        /// <summary>Цвет категории здания. Применяется только при ViewConfig.tintBuildingsByCategory.</summary>
        private static Color TintFor(BuildingConfig cfg)
        {
            if (cfg == null) return Color.white;
            if (cfg.isTownHall) return new Color(1f, 0.85f, 0.4f);

            switch (cfg.category)
            {
                case BuildingCategory.Production: return new Color(0.75f, 0.95f, 0.7f);
                case BuildingCategory.Housing: return new Color(0.95f, 0.9f, 0.75f);
                case BuildingCategory.Military: return new Color(0.95f, 0.65f, 0.6f);
                case BuildingCategory.Defense: return new Color(0.7f, 0.8f, 0.95f);
                case BuildingCategory.Storage: return new Color(0.9f, 0.8f, 0.6f);
                default: return new Color(0.85f, 0.85f, 0.9f);
            }
        }

        public void OnBuildingStatusChanged(int id, BuildingState from, BuildingState to)
        {
            if (!_buildingViews.TryGetValue(id, out var v)) return;
            if (_reg == null || !_reg.buildings.TryGetValue(id, out var b)) return;

            ApplyBuildingSprite(v, BuildingSpriteFor(b.cfg.id, to));
        }

        public void OnBuildingDestroyed(int id, GridPos cell)
        {
            if (_buildingViews.TryGetValue(id, out var v))
            {
                _buildingViews.Remove(id);

                // Ред. 44: кадры разрушения из BuildingAnimationLibrary (BuildingAnimationSet.destroyed)
                // проигрываются один раз, после последнего кадра объект исчезает.
                var set = buildingAnimations != null ? buildingAnimations.Find(v.configId) : null;
                var destroyedFrames = set != null && set.HasDestroyedFrames
                    ? set.RawFrames(BuildingState.Destroyed)
                    : null;

                if (destroyedFrames != null && destroyedFrames.Length > 0)
                {
                    v.Stop();   // статичный спрайт больше не нужен — кадрами ведём сами
                    StartCoroutine(PlayDestroyedThenRemove(v, destroyedFrames, set.fps, cell));
                }
                else
                {
                    // §8.5: состояние «разрушено» показывается 0.5 с, затем объект исчезает.
                    var destroyedSprite = BuildingSpriteFor(v.configId, BuildingState.Destroyed);
                    if (destroyedSprite != null)
                    {
                        ApplyBuildingSprite(v, destroyedSprite);
                        StartCoroutine(RemoveAfter(v, 0.5f));
                    }
                    else
                    {
                        Destroy(v.gameObject);
                    }
                }
            }

            RefreshTile(cell.x, cell.y);
        }

        /// <summary>
        /// Ред. 44: анимация разрушения здания. Кадры показываются по одному в темпе set.fps;
        /// на начало каждого кадра — событие звука (как в TickBuildingAnimation, состояние
        /// Destroyed). После последнего кадра объект удаляется.
        /// </summary>
        private IEnumerator PlayDestroyedThenRemove(BuildingView view, Sprite[] frames, float fps, GridPos cell)
        {
            if (view == null || frames == null || frames.Length == 0) yield break;

            int configId = view.configId;
            float frameTime = 1f / Mathf.Max(0.01f, fps);

            for (int i = 0; i < frames.Length; i++)
            {
                if (view == null) yield break;

                if (frames[i] != null) ApplyBuildingSprite(view, frames[i]);

                _bus?.PublishBuildingAnimationFrame(configId, BuildingState.Destroyed, i, cell);

                yield return new WaitForSeconds(frameTime);
            }

            if (view != null) Destroy(view.gameObject);
        }

        private IEnumerator RemoveAfter(BuildingView view, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (view != null) Destroy(view.gameObject);
        }

        public void OnUnitSpawned(int id, GridPos cell, ProfessionId profession)
        {
            if (_unitViews.ContainsKey(id)) return;

            var go = new GameObject($"Unit_{id}", typeof(SpriteRenderer));
            go.transform.SetParent(_unitRoot, false);

            var v = go.AddComponent<UnitView>();
            v.renderer = go.GetComponent<SpriteRenderer>();
            v.unitId = id;

            // Событие несёт только профессию: врага определяем по флагу в реестре.
            bool isEnemy = _reg != null && _reg.units.TryGetValue(id, out var spawned) && spawned.IsEnemy;
            v.renderer.sprite = UnitSpriteFor(profession, UnitCostume.Free, isEnemy);
            v.basePosition = Isometry.ToWorld(cell.x, cell.y, 0.02f);

            go.transform.position = v.basePosition;
            go.transform.localScale = Isometry.ScaleByWidth(v.renderer.sprite, Isometry.TileW * 0.5f);
            v.renderer.sortingOrder = SortingOrder(cell.x, cell.y, LayerUnit);

            _unitViews[id] = v;
        }

        public void OnUnitStateChanged(int id, UnitState from, UnitState to) { }

        public void OnUnitDied(int id, GridPos cell)
        {
            if (!_unitViews.TryGetValue(id, out var v)) return;

            // Если у сета есть кадры смерти — проигрываем их и удаляем объект после анимации.
            if (v.set != null)
            {
                var frames = v.set.FramesFor(UnitAction.Death);
                if (frames != null && frames.Length > 0)
                {
                    v.PlayDeath(frames, v.set.fps);
                    return;
                }
            }

            Destroy(v.gameObject);
            _unitViews.Remove(id);
        }

        private void LateUpdate()
        {
            if (_reg == null || _reg.map == null) return;

            float dt = Time.deltaTime;

            TickGates(dt);
            TickLoot(dt);
            TickCows(dt);
            TickFlags();

            foreach (var pair in _unitViews)
            {
                var v = pair.Value;

                if (v.dying)
                {
                    v.Tick(dt);
                    v.renderer.enabled = true;   // ред. 40: скрытого работника его смерть снова показывает
                    if (v.deathDone) _removeUnits.Add(pair.Key);
                    continue;
                }

                if (!_reg.units.TryGetValue(pair.Key, out var u) || u.IsDead) continue;

                var target = Isometry.ToWorld(u.cell.x, u.cell.y, 0.02f);
                bool moving = false;

                if (!v.hasVisualCell)
                {
                    // Первое появление: юнит сразу в своей клетке, без ложного шага.
                    v.transform.position = target;
                    v.moveFrom = target;
                    v.moveTo = target;
                    v.moveElapsed = 1f;
                    v.moveDuration = 0f;
                    v.visualCell = u.cell;
                    v.hasVisualCell = true;
                }
                else if (v.visualCell.x != u.cell.x || v.visualCell.y != u.cell.y)
                {
                    int step = Mathf.Abs(u.cell.x - v.visualCell.x) + Mathf.Abs(u.cell.y - v.visualCell.y);

                    if (step > 1)
                    {
                        // Телепорт (появление/смена клетки): ставим сразу, без скольжения через карту.
                        v.transform.position = target;
                        v.moveFrom = target;
                        v.moveTo = target;
                        v.moveElapsed = 1f;
                        v.moveDuration = 0f;
                    }
                    else
                    {
                        float speed = Mathf.Max(0.1f,
                            (u.cfg != null ? u.cfg.moveSpeed : 1f) * Mathf.Max(0.1f, u.efficiency));
                        v.moveFrom = v.transform.position;
                        v.moveTo = target;
                        v.moveElapsed = 0f;
                        v.moveDuration = 1f / Mathf.Max(0.05f, speed);
                    }

                    v.visualCell = u.cell;
                }

                if (v.moveDuration > 0f && v.moveElapsed < v.moveDuration)
                {
                    v.moveElapsed += dt;
                    float k = Mathf.Clamp01(v.moveElapsed / v.moveDuration);
                    v.transform.position = Vector3.Lerp(v.moveFrom, v.moveTo, k);

                    var delta = v.moveTo - v.moveFrom;
                    if (delta.sqrMagnitude > 0.000001f) v.facing = FacingFromDelta(delta);

                    moving = k < 1f;
                    if (k >= 1f) v.transform.position = v.moveTo;
                }
                else
                {
                    v.transform.position = target;
                }

                v.renderer.sortingOrder = SortingOrderAt(v.transform.position, LayerUnit);

                PlayUnitAnimation(v, u, moving, dt);

                // Ред. 40: BuildingConfig.hideWorkerInside — работника внутри здания не рисуем.
                v.renderer.enabled = !IsWorkerHiddenInside(u);
            }

            if (_removeUnits.Count > 0)
            {
                for (int i = 0; i < _removeUnits.Count; i++)
                {
                    if (!_unitViews.TryGetValue(_removeUnits[i], out var v)) continue;
                    if (v != null) Destroy(v.gameObject);
                    _unitViews.Remove(_removeUnits[i]);
                }

                _removeUnits.Clear();
            }

            foreach (var pair in _buildingViews)
            {
                if (!_reg.buildings.TryGetValue(pair.Key, out var b) || !b.IsAlive) continue;
                var bv = pair.Value;
                bv.renderer.sortingOrder = SortingOrder(b.cell.x, b.cell.y, LayerBuilding);
                TickBuildingAnimation(bv, b, dt);
            }
        }

        /// <summary>
        /// Кадры здания (ред. 26): библиотека по id здания, состояние — BuildingState.
        /// Нет библиотеки, сета или кадров — здание рисуется статичным спрайтом, как раньше.
        /// </summary>
        private void TickBuildingAnimation(BuildingView v, RuntimeBuilding b, float dt)
        {
            if (v == null || b == null || b.cfg == null) return;

            var set = buildingAnimations != null ? buildingAnimations.Find(b.cfg.id) : null;
            var frames = set != null ? set.FramesFor(b.state) : null;

            bool animate = frames != null && frames.Length > 0
                           && (viewConfig == null || viewConfig.animateBuildings);

            if (!animate)
            {
                // Кадров нет — обычный статичный спрайт состояния (как до ред. 26).
                if (v.frames != null)
                {
                    v.Stop();
                    ApplyBuildingSprite(v, BuildingSpriteFor(b.cfg.id, b.state));
                }
                return;
            }

            bool restarted = v.Play(frames, set.fps);
            v.Tick(dt);

            // Ред. 36: звук на начало кадра анимации здания.
            if (v.frame != v.soundFrame)
            {
                v.soundFrame = v.frame;
                _bus?.PublishBuildingAnimationFrame(b.cfg.id, b.state, v.frame, b.cell);
            }

            var frame = v.Current;
            if (restarted || frame != v.renderer.sprite) ApplyBuildingSprite(v, frame);
        }

        /// <summary>Костюм определяется работой: что добывает здание, то и надето на жителе.</summary>
        private UnitCostume CostumeOf(RuntimeUnit u)
        {
            if (u.profession != ProfessionId.Resident) return UnitCostume.Free;
            if (u.homeBuildingId < 0 || _reg.buildings == null) return UnitCostume.Free;
            if (!_reg.buildings.TryGetValue(u.homeBuildingId, out var b) || b.cfg == null) return UnitCostume.Free;

            var cfg = b.cfg;
            if (!cfg.hasGatherResource && !cfg.hasProducedResource) return UnitCostume.Free;

            var resource = cfg.hasGatherResource ? cfg.gatherResource : cfg.producedResource;

            switch (resource)
            {
                case ResourceId.Food: return UnitCostume.Farmer;
                case ResourceId.Wood: return UnitCostume.Forester;
                case ResourceId.Stone: return UnitCostume.Miner;
                default: return UnitCostume.Free;
            }
        }

        private static UnitAction ActionOf(RuntimeUnit u, bool moving)
        {
            if (u.state == UnitState.Dead) return UnitAction.Death;

            if (moving || u.state == UnitState.Assigned || u.state == UnitState.Patrolling) return UnitAction.Walk;

            switch (u.state)
            {
                case UnitState.Working:
                case UnitState.Repairing: return UnitAction.Work;
                case UnitState.Hauling: return UnitAction.Carry;
                case UnitState.Fighting: return UnitAction.Fight;
                default: return UnitAction.Idle;
            }
        }

        private static UnitFacing FacingFromDelta(Vector3 delta)
        {
            if (delta.x >= 0f && delta.y >= 0f) return UnitFacing.RightUp;
            if (delta.x >= 0f && delta.y < 0f) return UnitFacing.RightDown;
            if (delta.x < 0f && delta.y < 0f) return UnitFacing.LeftDown;
            return UnitFacing.LeftUp;
        }

        /// <summary>
        /// Ред. 40: работника не видно, пока он работает в здании — правило в
        /// RuntimeBuilding.HidesWorker (то же условие использует CombatSystem).
        /// </summary>
        private bool IsWorkerHiddenInside(RuntimeUnit u)
        {
            if (u == null || u.IsDead || u.homeBuildingId < 0) return false;
            if (_reg == null || !_reg.buildings.TryGetValue(u.homeBuildingId, out var b)) return false;
            return b != null && b.HidesWorker(u);
        }

        private void PlayUnitAnimation(UnitView v, RuntimeUnit u, bool moving, float dt)
        {
            var costume = CostumeOf(u);
            var action = ActionOf(u, moving);

            // Врагу разрешён запасной вариант: пока листы unit_enemy_* не нарисованы,
            // он берёт мирный сет той же профессии, а не превращается в статичную заглушку.
            var set = unitAnimations != null
                ? unitAnimations.Find(u.profession, costume, v.facing, u.IsEnemy, enemyFallsBackToPeacefulSets)
                : null;

            // Find умеет подменять сет: если кадров надетого костюма нет, он вернёт сет другого
            // костюма (обычно Free) — и житель в фартуке ходит в одежде свободного. Костюм важнее
            // анимации: показываем статичный спрайт костюма, а сет оставляем ради кадров смерти.
            bool ownSet = set != null && set.costume == costume;

            if (set != null && !ownSet && HasCostumeSprite(u.profession, costume, u.IsEnemy))
            {
                v.set = set;
                v.PlayStatic(UnitSpriteFor(u.profession, costume, u.IsEnemy));
            }
            else if (set != null)
            {
                v.set = set;
                v.Play(set.FramesFor(action), set.fps);
            }
            else
            {
                v.set = null;
                v.PlayStatic(UnitSpriteFor(u.profession, costume, u.IsEnemy));
            }

            if (costume != UnitCostume.Free && !HasCostumeAsset(u.profession, costume, u.IsEnemy))
                WarnMissingCostume(costume);

            v.Tick(dt);

            // Ред. 36: звук на начало кадра анимации (действие и номер кадра, направление не важно).
            if (v.HasFrames)
            {
                int frameIndex = v.FrameIndex;
                if (frameIndex != v.soundFrame)
                {
                    v.soundFrame = frameIndex;
                    _bus?.PublishUnitAnimationFrame(u.profession, action, frameIndex, u.cell);
                }
            }
            else
            {
                v.soundFrame = -1;
            }

            var frame = v.renderer.sprite;
            if (frame != null) v.transform.localScale = Isometry.ScaleByWidth(frame, Isometry.TileW * 0.5f);
        }

        /// <summary>Есть ли отдельный статичный спрайт костюма (Sprites/Units/Costumes/costume_N_*.png).</summary>
        private bool HasCostumeSprite(ProfessionId profession, UnitCostume costume, bool isEnemy)
        {
            if (isEnemy || profession != ProfessionId.Resident) return false;
            if (costumeSprites == null) return false;

            int i = (int)costume;
            return i > 0 && i < costumeSprites.Length && costumeSprites[i] != null;
        }

        /// <summary>Костюм чем-то наряжен: своим сетом анимации или статичным спрайтом.</summary>
        private bool HasCostumeAsset(ProfessionId profession, UnitCostume costume, bool isEnemy)
        {
            if (HasCostumeSprite(profession, costume, isEnemy)) return true;
            if (unitAnimations == null) return false;

            var set = unitAnimations.Find(profession, costume, UnitFacing.RightDown, isEnemy);
            return set != null && set.costume == costume;
        }

                /// <summary>Один раз на костюм: чего не хватает, чтобы переодевание было видно.</summary>
        private void WarnMissingCostume(UnitCostume costume)
        {
            if (!_warnedCostumes.Add((int)costume)) return;

            Debug.LogWarning("[Виды] Костюм " + costume + " нечем показать: нет ни сета unit_resident_" +
                             costume.ToString().ToLowerInvariant() + "_*, ни спрайта costume_" + (int)costume +
                             "_*.png. Житель останется в общем спрайте.");
        }

        // ---- Надписи голода над юнитом (ред. 26): «голоден» / «истощен» / «каннибал» ----

        private const int HungerLabelDepth = 10;   // HUD рисуется с глубиной 0 — плашки ниже него

        private Camera _labelCam;
        private GUIStyle _hungerStyle;

        private void OnGUI()
        {
            if (_reg == null || _reg.units == null) return;

            var eco = _reg.config != null ? _reg.config.economyConfig : null;
            if (eco == null || !eco.showHungerLabels) return;

            var cam = _labelCam != null ? _labelCam : (_labelCam = Camera.main);
            if (cam == null) return;

            if (_hungerStyle == null) _hungerStyle = BuildHungerStyle();
            EnsureHungerStyle();

            int oldDepth = GUI.depth;
            GUI.depth = HungerLabelDepth;

            foreach (var pair in _reg.units)
            {
                var u = pair.Value;
                if (u == null || u.IsDead || u.IsEnemy) continue;
                if (u.hunger <= 0) continue;

                var text = HungerText(u.hunger, eco);
                if (string.IsNullOrEmpty(text)) continue;

                DrawHungerLabel(cam, u.cell, text);
            }

            GUI.depth = oldDepth;
        }

        /// <summary>Текст плашки по циклу голода: каннибал → истощен → голоден.</summary>
        private static string HungerText(int hunger, EconomyConfig eco)
        {
            if (hunger >= Math.Max(1, eco.hungerAttackAlliesFromLevel)) return eco.hungerCannibalText;
            if (hunger >= Math.Max(1, eco.hungerStarvedFromLevel)) return eco.hungerStarvedText;
            return eco.hungerHungryText;
        }

        private GUIStyle BuildHungerStyle()
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                clipping = TextClipping.Overflow,
                wordWrap = false,
                richText = false,
                fontStyle = FontStyle.Normal,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };
            style.normal.textColor = hungerLabelTextColor;
            return style;
        }

        /// <summary>
        /// Шрифт с кириллицей для плашки (ред. 27, п. 1). В WebGL GUI.skin.label не рисует
        /// русский текст: в сборке нет системных шрифтов. Берём тот же шрифт, что и HUD.
        /// </summary>
        private void EnsureHungerStyle()
        {
            if (_hungerStyle == null) return;

            Font font = hungerLabelFont;

            if (font == null && _reg != null && _reg.config != null && _reg.config.hudConfig != null)
                font = _reg.config.hudConfig.font;

            if (font == null && GUI.skin != null) font = GUI.skin.font;
            if (font != null) _hungerStyle.font = font;

            _hungerStyle.normal.textColor = hungerLabelTextColor;
            _hungerStyle.clipping = TextClipping.Overflow;
        }

        /// <summary>Плашка над юнитом: ширина — половина тайла на экране, чёрный текст на красном фоне.</summary>
        private void DrawHungerLabel(Camera cam, GridPos cell, string text)
        {
            var center = Isometry.ToWorld(cell.x, cell.y, 0.02f);
            var head = center + new Vector3(0f, Isometry.TileH * 0.75f, 0f);

            var sp = cam.WorldToScreenPoint(head);
            if (sp.z <= 0f) return;

            // Ширина тайла в пикселях: расстояние между центром клетки и точкой на ширину тайла правее.
            float tilePx = (cam.WorldToScreenPoint(center + new Vector3(Isometry.TileW, 0f, 0f)) - sp).magnitude;
            float w = tilePx * 0.5f;
            if (w < 6f) return;

            float h = w * 0.42f;
            var r = new Rect(sp.x - w * 0.5f, Screen.height - sp.y - h, w, h);

            var oldColor = GUI.color;
            var oldContent = GUI.contentColor;

            GUI.color = hungerLabelBackColor;
            GUI.DrawTexture(r, Texture2D.whiteTexture);

            // Текст — чистым белым множителем: иначе на WebGL унаследованный GUI.color
            // может сделать надпись прозрачной (фон при этом остаётся).
            GUI.color = Color.white;
            GUI.contentColor = Color.white;
            _hungerStyle.fontSize = FitHungerFont(text, w, h);
            _hungerStyle.normal.textColor = hungerLabelTextColor;
            GUI.Label(r, text, _hungerStyle);

            GUI.color = oldColor;
            GUI.contentColor = oldContent;
        }

        /// <summary>Кегль по высоте плашки; длинное слово («каннибал») ужимается по ширине.</summary>
        private int FitHungerFont(string text, float w, float h)
        {
            int fs = Mathf.Clamp(Mathf.RoundToInt(h * 0.72f), 6, 32);
            _hungerStyle.fontSize = fs;

            float need = _hungerStyle.CalcSize(new GUIContent(text)).x;
            if (need > w && need > 0.01f) fs = Mathf.Max(6, Mathf.FloorToInt(fs * w / need));
            return fs;
        }

    }
}
