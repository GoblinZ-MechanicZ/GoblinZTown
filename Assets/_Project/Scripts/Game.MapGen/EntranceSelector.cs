using System;
using System.Collections.Generic;
using System.Linq;
using Game.Contracts;

namespace Game.MapGen
{
    /// <summary>
    /// Выбор входов на периметре.
    /// Точки разводятся «максимально далеко друг от друга» (max-min), а при равных вариантах
    /// предпочитается другая сторона карты — иначе два входа оказываются рядом на смежных сторонах.
    /// </summary>
    public sealed class EntranceSelector
    {
        public bool Select(BiomeMap map, int count, float[] roadCosts, out List<GridPos> entrances, out string error)
        {
            entrances = new List<GridPos>();
            error = null;

            if (count < 1 || count > 4) { error = "entranceCount вне диапазона 1..4"; return false; }
            if (roadCosts == null || roadCosts.Length < map.biomeDefs.Length)
            {
                error = "roadCostByBiome короче списка биомов";
                return false;
            }

            var ring = BuildRing(map);
            var allowed = ring.Where(p => IsUsable(map, p, roadCosts)).ToList();

            if (allowed.Count < count)
            {
                error = $"На периметре только {allowed.Count} пригодных клеток, нужно {count}";
                return false;
            }

            // 1. Первая точка — самая удалённая от центра карты.
            float cx = (map.sizeX - 1) * 0.5f;
            float cy = (map.sizeY - 1) * 0.5f;

            int first = 0;
            float bestFromCentre = -1f;
            for (int i = 0; i < allowed.Count; i++)
            {
                float d = Math.Abs(allowed[i].x - cx) + Math.Abs(allowed[i].y - cy);
                if (d <= bestFromCentre) continue;

                bestFromCentre = d;
                first = i;
            }

            entrances.Add(allowed[first]);

            // 2. Каждая следующая — та, у которой расстояние до ближайшего уже выбранного максимально.
            int sideBonus = Math.Max(2, Math.Min(map.sizeX, map.sizeY) / 3);

            while (entrances.Count < count)
            {
                int pick = -1;
                float pickScore = -1f;

                for (int i = 0; i < allowed.Count; i++)
                {
                    var p = allowed[i];
                    if (Contains(entrances, p)) continue;

                    int nearest = int.MaxValue;
                    bool sameSide = false;

                    for (int k = 0; k < entrances.Count; k++)
                    {
                        var c = entrances[k];
                        int d = Math.Abs(c.x - p.x) + Math.Abs(c.y - p.y);
                        if (d < nearest) nearest = d;
                        if (SideOf(c, map.sizeX, map.sizeY) == SideOf(p, map.sizeX, map.sizeY)) sameSide = true;
                    }

                    float score = nearest + (sameSide ? 0f : sideBonus);
                    if (score <= pickScore) continue;

                    pickScore = score;
                    pick = i;
                }

                if (pick < 0) break;
                entrances.Add(allowed[pick]);
            }

            if (entrances.Count < count)
            {
                error = $"Удалось развести только {entrances.Count} входов из {count}";
                return false;
            }

            return true;
        }

        /// <summary>Кольцо периметра без углов: из угловой клетки дорога не может выйти.</summary>
        private static List<GridPos> BuildRing(BiomeMap map)
        {
            var ring = new List<GridPos>();
            for (int y = 1; y < map.sizeY - 1; y++) ring.Add(new GridPos(0, y));
            for (int x = map.sizeX - 2; x >= 1; x--) ring.Add(new GridPos(x, map.sizeY - 1));
            for (int y = map.sizeY - 2; y >= 1; y--) ring.Add(new GridPos(map.sizeX - 1, y));
            for (int x = 1; x <= map.sizeX - 2; x++) ring.Add(new GridPos(x, 0));
            return ring;
        }

        private static bool Contains(List<GridPos> list, GridPos p)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].x == p.x && list[i].y == p.y) return true;
            return false;
        }

        /// <summary>0 — левая сторона, 1 — нижняя, 2 — правая, 3 — верхняя.</summary>
        private static int SideOf(GridPos p, int sx, int sy)
        {
            if (p.x == 0) return 0;
            if (p.y == sy - 1) return 1;
            if (p.x == sx - 1) return 2;
            return 3;
        }

        public static bool IsUsable(BiomeMap map, GridPos p, float[] roadCosts)
        {
            int b = map.biome[p.x, p.y];
            if (b < 0 || b >= roadCosts.Length) return false;

            float cost = roadCosts[b];
            if (cost <= 0f || float.IsInfinity(cost)) return false;

            foreach (var n in Grid.Neighbours4)
            {
                int nx = p.x + n.x;
                int ny = p.y + n.y;
                if (!Grid.InBounds(nx, ny, map.sizeX, map.sizeY)) continue;

                // Дорога не ходит по периметру: сосед на периметре не поможет выйти в глубь карты.
                if (Grid.IsPerimeter(nx, ny, map.sizeX, map.sizeY)) continue;

                int nb = map.biome[nx, ny];
                if (nb < 0 || nb >= roadCosts.Length) continue;

                if (roadCosts[nb] > 0f && !float.IsInfinity(roadCosts[nb])) return true;
            }

            return false;
        }
    }
}
