using System.Collections.Generic;

namespace Game.Contracts
{
    /// <summary>Состояние одной клетки. Кэш биома/запаса дублируется для быстрых чтений View.</summary>
    public sealed class TileState
    {
        public int biome;
        public int stock;
        public int accumulatedDamage;
        public bool depleted;
        public bool hasRoad;
        public SegmentType roadSegment = SegmentType.None;
        public int roadMask;
        public int buildingId = -1;
        public int unitId = -1;

        // GDD §8.5, §22.20: руины отдают ресурс из стоимости разрушенного здания,
        // а не ресурс биома руин. Пока флаг не выставлен — берётся ресурс биома.
        public bool hasResource;
        public ResourceId resource;
    }

    /// <summary>P3: единственный источник истины о карте. View только читает.</summary>
    public sealed class MapState
    {
        public readonly int sizeX;
        public readonly int sizeY;
        public readonly TileState[,] tiles;
        public readonly BiomeMap biomeMap;
        public readonly RoadMap roadMap;
        public readonly BiomeDef[] biomeDefs;

        /// <summary>Прокси к сырым данным генератора: map.biome[x, y].</summary>
        public int[,] biome => biomeMap.biome;

        /// <summary>Прокси к сырым запасам генератора: map.stock[x, y].</summary>
        public int[,] stock => biomeMap.stock;

        public readonly HashSet<int> entranceIndices = new HashSet<int>();
        private readonly List<GridPos> _entrances = new List<GridPos>();
        private readonly Dictionary<int, int> _entranceByIndex = new Dictionary<int, int>();

        public IReadOnlyList<GridPos> Entrances => _entrances;

        public GridPos ConvergencePoint { get; set; }

        public MapState(BiomeMap bio, RoadMap roads, int seed)
        {
            biomeMap = bio;
            roadMap = roads;
            biomeDefs = bio.biomeDefs;
            sizeX = bio.sizeX;
            sizeY = bio.sizeY;
            tiles = new TileState[sizeX, sizeY];

            for (int x = 0; x < sizeX; x++)
            {
                for (int y = 0; y < sizeY; y++)
                {
                    tiles[x, y] = new TileState
                    {
                        biome = bio.biome[x, y],
                        stock = bio.stock[x, y]
                    };
                }
            }
        }

        public bool InBounds(int x, int y) => Grid.InBounds(x, y, sizeX, sizeY);

        public TileState Get(int x, int y) => tiles[x, y];

        public TileState Get(GridPos p) => tiles[p.x, p.y];

        /// <summary>Меняет биом и в сырой карте, и в кэше клетки — данные не расходятся.</summary>
        public void SetBiome(int x, int y, int biome)
        {
            if (!InBounds(x, y)) return;
            biomeMap.biome[x, y] = biome;
            tiles[x, y].biome = biome;
        }

        public void SetStock(int x, int y, int stock)
        {
            if (!InBounds(x, y)) return;
            biomeMap.stock[x, y] = stock;
            tiles[x, y].stock = stock;
        }

        public void SetEntrances(IEnumerable<GridPos> list)
        {
            _entrances.Clear();
            _entranceByIndex.Clear();
            entranceIndices.Clear();

            foreach (var e in list)
            {
                int index = Grid.Index(e.x, e.y, sizeX);
                _entranceByIndex[index] = _entrances.Count;
                _entrances.Add(e);
                entranceIndices.Add(index);
            }
        }

        public bool IsEntrance(int x, int y) => entranceIndices.Contains(Grid.Index(x, y, sizeX));
    }
}
