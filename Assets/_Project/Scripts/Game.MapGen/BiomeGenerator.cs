using System;
using Game.Contracts;

namespace Game.MapGen
{
    /// <summary>
    /// Генератор биомов: шум → квантование по step → пороги → биом.
    /// Периметр всегда без ресурсов: там ходят только дороги и враги.
    /// </summary>
    public sealed class BiomeGenerator
    {
        public bool TryBuild(MapGenerationParams p, BiomeDef[] defs, out BiomeMap map, out string error)
        {
            map = null;

            if (p == null) { error = "Параметры генерации не переданы"; return false; }
            if (!p.IsValid(out error)) return false;

            if (defs == null || defs.Length < p.biomeCount)
            {
                error = $"Биомов в конфиге ({defs?.Length ?? 0}) меньше, чем biomeCount ({p.biomeCount})";
                return false;
            }

            map = new BiomeMap
            {
                sizeX = p.sizeX,
                sizeY = p.sizeY,
                biome = new int[p.sizeX, p.sizeY],
                stock = new int[p.sizeX, p.sizeY],
                parameters = p,
                biomeDefs = defs,
                noiseRaw = new float[p.sizeX, p.sizeY],
                noiseQuantized = new float[p.sizeX, p.sizeY]
            };

            var rng = new Random(p.seed);
            int ox = p.seedOffsetX + rng.Next(0, 4096);
            int oy = p.seedOffsetY + rng.Next(0, 4096);

            // Не мутируем входные параметры: копия порогов.
            float[] th = p.thresholds != null && p.thresholds.Length > 0
                ? (float[])p.thresholds.Clone()
                : BuildUniformThresholds(p.biomeCount);

            for (int x = 0; x < p.sizeX; x++)
            {
                for (int y = 0; y < p.sizeY; y++)
                {
                    float n = Perlin2D.Octaves(x * p.noiseScale + ox, y * p.noiseScale + oy);
                    map.noiseRaw[x, y] = n;

                    // Шум приходит в [-1, 1], пороги заданы в [0, 1]:
                    // сначала нормализуем, потом квантуем — иначе отрицательный шум
                    // прижимался к нулю и карта почти целиком становилась водой.
                    float value = (n + 1f) * 0.5f;

                    float nq = value;
                    if (p.step > 0f)
                    {
                        const float eps = 1e-6f;
                        nq = (float)Math.Floor(value / p.step) * p.step / (1f - eps);
                    }

                    nq = Clamp01(nq);

                    map.noiseQuantized[x, y] = nq;

                    int biome = p.biomeCount - 1;
                    for (int i = 0; i < th.Length; i++)
                    {
                        if (nq < th[i]) { biome = i; break; }
                    }

                    biome = biome < 0 ? 0 : (biome > defs.Length - 1 ? defs.Length - 1 : biome);
                    map.biome[x, y] = biome;
                    map.stock[x, y] = RollStock(defs, biome, rng);
                }
            }

            for (int x = 0; x < p.sizeX; x++)
            {
                map.stock[x, 0] = -1;
                map.stock[x, p.sizeY - 1] = -1;
            }

            for (int y = 0; y < p.sizeY; y++)
            {
                map.stock[0, y] = -1;
                map.stock[p.sizeX - 1, y] = -1;
            }

            error = null;
            return true;
        }

        public static float[] BuildUniformThresholds(int z)
        {
            if (z <= 1) return new float[0];

            var t = new float[z - 1];
            for (int i = 0; i < t.Length; i++) t[i] = (i + 1f) / z;
            return t;
        }

        private static int RollStock(BiomeDef[] defs, int biomeIdx, Random rng)
        {
            if (biomeIdx < 0 || biomeIdx >= defs.Length) return -1;

            var d = defs[biomeIdx];
            if (!d.resource.HasValue || d.durability == -1) return -1;

            return Math.Max(1, d.durability + rng.Next(-2, 3));
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}
