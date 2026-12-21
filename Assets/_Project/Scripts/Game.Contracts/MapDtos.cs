using System;

namespace Game.Contracts
{
    /// <summary>Параметры генерации карты. Проверяются до запуска генератора.</summary>
    public sealed class MapGenerationParams
    {
        public int sizeX;
        public int sizeY;
        public int biomeCount;
        public int seed;
        public float noiseScale;
        public float step;
        public float[] thresholds;
        public int seedOffsetX;
        public int seedOffsetY;

        public bool IsValid(out string error)
        {
            error = null;

            if (sizeX <= 0 || sizeY <= 0 || sizeX * sizeY > 4096)
            {
                error = "Размер карты превышает 4096 тайлов.";
                return false;
            }

            if (biomeCount < 2)
            {
                error = "Биомов должно быть не меньше 2.";
                return false;
            }

            if (noiseScale <= 0f)
            {
                error = "noiseScale должен быть больше 0.";
                return false;
            }

            if (step < 0f)
            {
                error = "step не может быть отрицательным.";
                return false;
            }

            if (thresholds != null && thresholds.Length > 0)
            {
                if (thresholds.Length != biomeCount - 1)
                {
                    error = "Порогов должно быть biomeCount-1.";
                    return false;
                }

                for (int i = 0; i < thresholds.Length; i++)
                {
                    if (thresholds[i] <= 0f || thresholds[i] >= 1f)
                    {
                        error = $"Порог[{i}] должен быть между 0 и 1.";
                        return false;
                    }

                    if (i > 0 && thresholds[i] <= thresholds[i - 1])
                    {
                        error = $"Порог[{i}] должен быть больше предыдущего.";
                        return false;
                    }
                }
            }

            return true;
        }
    }

    public sealed class BiomeMap
    {
        public int sizeX;
        public int sizeY;
        public int[,] biome;
        public int[,] stock;
        public MapGenerationParams parameters;
        public BiomeDef[] biomeDefs;
        public float[,] noiseRaw;
        public float[,] noiseQuantized;

        public float Threshold(int i)
        {
            if (parameters == null || parameters.thresholds == null) return 1f;
            if (i < 0 || i >= parameters.thresholds.Length) return 1f;
            return parameters.thresholds[i];
        }
    }

    public sealed class RoadConfigData
    {
        public int entranceCount = 2;
        public float[] roadCostByBiome;
        public float roadCostOverrideAtEntrance = 1f;
        public GridPos? convergencePoint;
    }

    public sealed class RoadMap
    {
        public int sizeX;
        public int sizeY;
        public bool[,] isRoad;
        public SegmentType[,] segment;
        public int[,] mask;
        public RoadConfigData config;

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < sizeX && y < sizeY;
    }
}
