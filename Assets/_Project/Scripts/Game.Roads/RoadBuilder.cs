using System;
using System.Collections.Generic;
using Game.Contracts;

namespace Game.Roads
{
    /// <summary>
    /// Строитель дорог: A* от каждого входа к точке схождения.
    /// Стоимость шага зависит от биома и проходимости, периметр закрыт кроме входов.
    /// </summary>
    public sealed class RoadBuilder
    {
        private static float StepWeight(BiomeMap map, int x, int y, RoadConfigData cfg, HashSet<int> entrances)
        {
            int index = Grid.Index(x, y, map.sizeX);

            if (Grid.IsPerimeter(x, y, map.sizeX, map.sizeY) && !entrances.Contains(index))
                return float.PositiveInfinity;

            if (entrances.Contains(index))
                return Math.Max(0.0001f, cfg.roadCostOverrideAtEntrance);

            int b = map.biome[x, y];
            if (cfg.roadCostByBiome == null || b < 0 || b >= cfg.roadCostByBiome.Length)
                return float.PositiveInfinity;

            float baseCost = cfg.roadCostByBiome[b];
            if (baseCost <= 0f) return float.PositiveInfinity;

            int pass = 10;
            if (map.biomeDefs != null && b < map.biomeDefs.Length && map.biomeDefs[b] != null)
                pass = map.biomeDefs[b].passability;

            return Math.Max(0.0001f, baseCost / Math.Max(1f, pass));
        }

        public bool Build(BiomeMap map, RoadConfigData cfg, List<GridPos> entrances,
            out RoadMap roads, out string error)
        {
            roads = null;
            error = null;

            if (map == null) { error = "Карта не передана"; return false; }
            if (cfg == null) { error = "Конфиг дорог не передан"; return false; }
            if (entrances == null || entrances.Count == 0) { error = "Нет входов"; return false; }

            int sx = map.sizeX, sy = map.sizeY;
            var entranceSet = new HashSet<int>();
            foreach (var e in entrances) entranceSet.Add(Grid.Index(e.x, e.y, sx));

            GridPos conv;
            if (cfg.convergencePoint.HasValue)
            {
                conv = cfg.convergencePoint.Value;
            }
            else if (!TryFindConvergence(map, cfg, entrances, out conv, out error))
            {
                return false;
            }

            if (!Grid.InBounds(conv.x, conv.y, sx, sy))
            {
                error = "Точка схождения вне карты";
                return false;
            }

            // Записываем обратно: Bootstrap берёт её для ратуши.
            cfg.convergencePoint = conv;

            var rm = new RoadMap
            {
                sizeX = sx,
                sizeY = sy,
                isRoad = new bool[sx, sy],
                segment = new SegmentType[sx, sy],
                mask = new int[sx, sy],
                config = cfg
            };

            foreach (var entrance in entrances)
            {
                if (!TryAStar(map, cfg, entranceSet, entrance, conv, out var path))
                {
                    error = $"Вход {entrance} не достигает точки схождения";
                    return false;
                }

                foreach (var p in path) rm.isRoad[p.x, p.y] = true;
            }

            rm.isRoad[conv.x, conv.y] = true;
            AssignSegments(rm);

            roads = rm;
            return true;
        }

        /// <summary>Центроид входов, сдвинутый на ближайшую проходимую клетку (иначе ратуша в воде).</summary>
        private static bool TryFindConvergence(BiomeMap map, RoadConfigData cfg, List<GridPos> entrances,
            out GridPos conv, out string error)
        {
            error = null;

            int bx = 0, by = 0;
            foreach (var e in entrances) { bx += e.x; by += e.y; }

            var center = new GridPos(bx / entrances.Count, by / entrances.Count);

            if (TryNearestPassable(map, cfg, center, out conv)) return true;

            error = "Не найдена проходимая точка схождения";
            return false;
        }

        private static bool TryNearestPassable(BiomeMap map, RoadConfigData cfg, GridPos center, out GridPos result)
        {
            result = center;
            int maxR = Math.Max(map.sizeX, map.sizeY);

            for (int r = 0; r < maxR; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;

                        int x = center.x + dx;
                        int y = center.y + dy;
                        if (!Grid.InBounds(x, y, map.sizeX, map.sizeY)) continue;
                        if (Grid.IsPerimeter(x, y, map.sizeX, map.sizeY)) continue;

                        int b = map.biome[x, y];
                        if (cfg.roadCostByBiome == null || b < 0 || b >= cfg.roadCostByBiome.Length) continue;
                        if (cfg.roadCostByBiome[b] <= 0f) continue;

                        result = new GridPos(x, y);
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryAStar(BiomeMap map, RoadConfigData cfg, HashSet<int> entrances,
            GridPos start, GridPos goal, out List<GridPos> path)
        {
            path = new List<GridPos>();

            int sx = map.sizeX, sy = map.sizeY;
            int total = sx * sy;

            var cost = new float[total];
            var prev = new int[total];
            var visited = new bool[total];

            for (int i = 0; i < total; i++) { cost[i] = float.PositiveInfinity; prev[i] = -1; }

            int si = Grid.Index(start.x, start.y, sx);
            int gi = Grid.Index(goal.x, goal.y, sx);

            cost[si] = 0f;
            var open = new SortedSet<(float f, int idx)> { (Heuristic(start, goal), si) };

            while (open.Count > 0)
            {
                var min = open.Min;
                open.Remove(min);

                int cur = min.idx;
                if (cur == gi) break;
                if (visited[cur]) continue;

                visited[cur] = true;

                int cx = Grid.ToX(cur, sx);
                int cy = Grid.ToY(cur, sx);

                for (int i = 0; i < Grid.Neighbours4.Length; i++)
                {
                    int nx = cx + Grid.Neighbours4[i].x;
                    int ny = cy + Grid.Neighbours4[i].y;
                    if (!Grid.InBounds(nx, ny, sx, sy)) continue;

                    float w = StepWeight(map, nx, ny, cfg, entrances);
                    if (float.IsInfinity(w)) continue;

                    int ni = Grid.Index(nx, ny, sx);
                    float nc = cost[cur] + w;
                    if (nc >= cost[ni]) continue;

                    cost[ni] = nc;
                    prev[ni] = cur;

                    open.RemoveWhere(t => t.idx == ni);
                    open.Add((nc + Heuristic(new GridPos(nx, ny), goal), ni));
                }
            }

            if (float.IsInfinity(cost[gi])) return false;

            var stack = new List<GridPos>();
            int walk = gi;
            int guard = 0;

            while (walk != -1 && guard++ < total)
            {
                stack.Add(new GridPos(Grid.ToX(walk, sx), Grid.ToY(walk, sx)));
                if (walk == si) break;
                walk = prev[walk];
            }

            if (walk != si) return false;

            stack.Reverse();
            path = stack;
            return true;
        }

        private static float Heuristic(GridPos a, GridPos b)
            => Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y);

        private static void AssignSegments(RoadMap rm)
        {
            int sx = rm.sizeX, sy = rm.sizeY;

            for (int x = 0; x < sx; x++)
            {
                for (int y = 0; y < sy; y++)
                {
                    if (!rm.isRoad[x, y]) { rm.segment[x, y] = SegmentType.None; continue; }

                    int mask = 0;
                    if (y + 1 < sy && rm.isRoad[x, y + 1]) mask |= 1;
                    if (x + 1 < sx && rm.isRoad[x + 1, y]) mask |= 2;
                    if (y - 1 >= 0 && rm.isRoad[x, y - 1]) mask |= 4;
                    if (x - 1 >= 0 && rm.isRoad[x - 1, y]) mask |= 8;

                    rm.mask[x, y] = mask;
                    rm.segment[x, y] = MaskToSegment(mask);
                }
            }
        }

        public static SegmentType MaskToSegment(int mask)
        {
            switch (mask)
            {
                case 1: return SegmentType.EndN;
                case 2: return SegmentType.EndE;
                case 4: return SegmentType.EndS;
                case 8: return SegmentType.EndW;
                case 3: return SegmentType.CornerNE;
                case 6: return SegmentType.CornerES;
                case 12: return SegmentType.CornerSW;
                case 9: return SegmentType.CornerWN;
                case 5: return SegmentType.StraightNS;
                case 10: return SegmentType.StraightEW;
                case 7: return SegmentType.TeeNE;
                case 14: return SegmentType.TeeES;
                case 13: return SegmentType.TeeSW;
                case 11: return SegmentType.TeeWN;
                case 15: return SegmentType.Cross;
                default: return SegmentType.None;
            }
        }
    }
}
