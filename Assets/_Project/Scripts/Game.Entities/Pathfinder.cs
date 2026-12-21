using System;
using Game.Contracts;

namespace Game.Entities
{
    /// <summary>
    /// Поиск маршрута по 4-связной сетке (BFS). Используется юнитами и ИИ,
    /// чтобы юнит не упирался в стену и не «залипал» в воде.
    /// Буферы переиспользуются: на кадр не создаётся мусора для GC.
    /// </summary>
    public static class Pathfinder
    {
        private static int[] _prev;
        private static int[] _dist;
        private static int[] _queue;
        private static int _w;
        private static int _h;

        private static void EnsureBuffers(int w, int h)
        {
            if (_w == w && _h == h && _prev != null && _prev.Length == w * h) return;

            _w = w;
            _h = h;
            int n = w * h;
            _prev = new int[n];
            _dist = new int[n];
            _queue = new int[n];
        }

        /// <summary>
        /// Рабочая клетка юнита: здание, на котором он числится (homeBuildingId), либо здание,
        /// которое назначило его работником (workerId). Такая клетка проходима для него даже
        /// на «непроходимом» биоме — лесопилка в лесу, каменоломня в горах. Без этого рабочий
        /// не может ни войти в здание, ни вернуться в него с добычей, и добыча не идёт вовсе.
        /// </summary>
        private static bool IsOwnWorkplace(RuntimeBuilding b, RuntimeUnit unit)
        {
            if (b == null || unit == null || unit.IsEnemy) return false;
            if (unit.homeBuildingId == b.id) return true;
            return b.workerId >= 0 && b.workerId == unit.id;
        }

        /// <summary>Проходима ли клетка по правилам передвижения (без учёта занятости юнитами).</summary>
        public static bool IsWalkable(EntityRegistry reg, int x, int y, bool forEnemy)
            => IsWalkable(reg, x, y, forEnemy, null);

        /// <summary>
        /// То же, но с учётом юнита: своя рабочая клетка проходима всегда, кроме периметра.
        /// </summary>
        public static bool IsWalkable(EntityRegistry reg, int x, int y, bool forEnemy, RuntimeUnit unit)
        {
            var map = reg.map;
            if (map == null || !map.InBounds(x, y)) return false;
            if (Grid.IsPerimeter(x, y, map.sizeX, map.sizeY)) return false;

            var tile = map.Get(x, y);

            RuntimeBuilding b = null;
            if (tile.buildingId >= 0) reg.buildings.TryGetValue(tile.buildingId, out b);
            if (b != null && !b.IsAlive) b = null;

            bool ownWorkplace = IsOwnWorkplace(b, unit);

            var biome = map.biomeDefs != null && tile.biome >= 0 && tile.biome < map.biomeDefs.Length
                ? map.biomeDefs[tile.biome] : null;

            // Горы не проходимы совсем: ни жители, ни враги, ни рабочие. Исключение — своя
            // рабочая клетка: каменоломня стоит в горах, и её рабочий входит внутрь здания.
            if (!ownWorkplace && MapRules.IsMountain(biome)) return false;

            // Лес врагам не пройти, пока он не срублен: они его разрушают (AiSystem.ChopForest),
            // после чего клетка становится вырубкой и открывается. Жители сквозь лес ходят.
            if (forEnemy && MapRules.IsForest(biome)) return false;

            if (!ownWorkplace && MapRules.Passability(map.biomeMap, x, y) <= 1) return false;

            if (b != null)
            {
                if (b.IsWall) return false;
                // Враги не ходят сквозь здания — они их осаждают.
                if (forEnemy) return false;
            }

            return true;
        }

        /// <summary>Может ли конкретный юнит войти в клетку прямо сейчас (учёт занятости).</summary>
        public static bool CanEnter(EntityRegistry reg, int x, int y, RuntimeUnit unit)
        {
            if (unit == null) return false;
            if (!IsWalkable(reg, x, y, unit.IsEnemy, unit)) return false;

            var tile = reg.map.Get(x, y);
            if (tile.unitId >= 0 && tile.unitId != unit.id
                && reg.units.TryGetValue(tile.unitId, out var other) && !other.IsDead)
            {
                // На клетке здания рабочие могут стоять вместе (бригада у лесопилки).
                if (tile.buildingId < 0) return false;
            }

            return true;
        }

        /// <summary>Первый шаг кратчайшего маршрута from → to. Цель достижима, даже если занята зданием.</summary>
        public static bool TryNextStep(EntityRegistry reg, GridPos from, GridPos to, bool forEnemy, out GridPos step)
        {
            step = from;
            var map = reg.map;
            if (map == null) return false;

            int sx = map.sizeX, sy = map.sizeY;
            int start = Grid.Index(from.x, from.y, sx);
            int goal = Grid.Index(to.x, to.y, sx);

            if (start == goal) return false;

            EnsureBuffers(sx, sy);
            if (!Bfs(reg, start, goal, forEnemy, sx, sy)) return false;

            int walk = goal;
            int guard = 0;
            while (_prev[walk] != start)
            {
                walk = _prev[walk];
                if (walk < 0 || ++guard > _dist[goal]) return false;
            }

            step = new GridPos(Grid.ToX(walk, sx), Grid.ToY(walk, sx));
            return true;
        }

        /// <summary>Длина маршрута в шагах. -1 — недостижимо.</summary>
        public static int Distance(EntityRegistry reg, GridPos from, GridPos to, bool forEnemy)
        {
            var map = reg.map;
            if (map == null) return -1;

            int sx = map.sizeX, sy = map.sizeY;
            int start = Grid.Index(from.x, from.y, sx);
            int goal = Grid.Index(to.x, to.y, sx);
            if (start == goal) return 0;

            EnsureBuffers(sx, sy);
            return Bfs(reg, start, goal, forEnemy, sx, sy) ? _dist[goal] : -1;
        }

        /// <summary>
        /// Длина маршрута для конкретного юнита: обход по его правилам проходимости
        /// (своё рабочее место в горах, стены, лес для врагов). -1 — не дойдёт.
        /// В отличие от Distance цель тоже должна быть проходима для этого юнита:
        /// иначе он встанет рядом с чужим зданием и не сможет в него войти.
        /// </summary>
        public static int UnitDistance(EntityRegistry reg, RuntimeUnit unit, GridPos from, GridPos to)
        {
            var map = reg.map;
            if (map == null) return -1;
            if (unit == null) return Distance(reg, from, to, false);
            if (!map.InBounds(from.x, from.y) || !map.InBounds(to.x, to.y)) return -1;

            int sx = map.sizeX, sy = map.sizeY;
            int start = Grid.Index(from.x, from.y, sx);
            int goal = Grid.Index(to.x, to.y, sx);
            if (start == goal) return 0;

            EnsureBuffers(sx, sy);
            return BfsFor(reg, unit, start, goal, sx, sy) ? _dist[goal] : -1;
        }

        /// <summary>Дойдёт ли этот юнит до клетки (UnitDistance >= 0).</summary>
        public static bool CanReach(EntityRegistry reg, RuntimeUnit unit, GridPos from, GridPos to)
            => UnitDistance(reg, unit, from, to) >= 0;

        /// <summary>BFS, где проходимость считается для конкретного юнита (IsWalkable с unit).</summary>
        private static bool BfsFor(EntityRegistry reg, RuntimeUnit unit, int start, int goal, int sx, int sy)
        {
            int total = sx * sy;
            for (int i = 0; i < total; i++)
            {
                _prev[i] = -1;
                _dist[i] = -1;
            }

            int head = 0, tail = 0;
            _queue[tail++] = start;
            _dist[start] = 0;

            while (head < tail)
            {
                int cur = _queue[head++];
                if (cur == goal) return true;

                int cx = Grid.ToX(cur, sx);
                int cy = Grid.ToY(cur, sx);

                for (int i = 0; i < Grid.Neighbours4.Length; i++)
                {
                    int nx = cx + Grid.Neighbours4[i].x;
                    int ny = cy + Grid.Neighbours4[i].y;
                    if (!Grid.InBounds(nx, ny, sx, sy)) continue;
                    if (!IsWalkable(reg, nx, ny, unit.IsEnemy, unit)) continue;

                    int ni = Grid.Index(nx, ny, sx);
                    if (_dist[ni] >= 0) continue;

                    _dist[ni] = _dist[cur] + 1;
                    _prev[ni] = cur;
                    _queue[tail++] = ni;
                }
            }

            return false;
        }

        /// <summary>
        /// Карта расстояний от точки до всех клеток (в шагах, -1 — недостижимо).
        /// ВНИМАНИЕ: это переиспользуемый буфер — используйте результат сразу.
        /// </summary>
        public static int[] DistanceMap(EntityRegistry reg, GridPos from, bool forEnemy)
        {
            var map = reg.map;
            if (map == null) return null;

            int sx = map.sizeX, sy = map.sizeY;
            EnsureBuffers(sx, sy);

            int total = sx * sy;
            for (int i = 0; i < total; i++) _dist[i] = -1;

            int start = Grid.Index(from.x, from.y, sx);
            int head = 0, tail = 0;
            _dist[start] = 0;
            _queue[tail++] = start;

            while (head < tail)
            {
                int cur = _queue[head++];
                int cx = Grid.ToX(cur, sx);
                int cy = Grid.ToY(cur, sx);

                for (int i = 0; i < Grid.Neighbours4.Length; i++)
                {
                    int nx = cx + Grid.Neighbours4[i].x;
                    int ny = cy + Grid.Neighbours4[i].y;
                    if (!Grid.InBounds(nx, ny, sx, sy)) continue;
                    if (!IsWalkable(reg, nx, ny, forEnemy)) continue;

                    int ni = Grid.Index(nx, ny, sx);
                    if (_dist[ni] >= 0) continue;

                    _dist[ni] = _dist[cur] + 1;
                    _queue[tail++] = ni;
                }
            }

            return _dist;
        }

        private static bool Bfs(EntityRegistry reg, int start, int goal, bool forEnemy, int sx, int sy)
        {
            int total = sx * sy;
            for (int i = 0; i < total; i++)
            {
                _prev[i] = -1;
                _dist[i] = -1;
            }

            int goalX = Grid.ToX(goal, sx);
            int goalY = Grid.ToY(goal, sx);

            int head = 0, tail = 0;
            _queue[tail++] = start;
            _dist[start] = 0;

            while (head < tail)
            {
                int cur = _queue[head++];
                if (cur == goal) return true;

                int cx = Grid.ToX(cur, sx);
                int cy = Grid.ToY(cur, sx);

                for (int i = 0; i < Grid.Neighbours4.Length; i++)
                {
                    int nx = cx + Grid.Neighbours4[i].x;
                    int ny = cy + Grid.Neighbours4[i].y;
                    if (!Grid.InBounds(nx, ny, sx, sy)) continue;

                    bool isGoal = nx == goalX && ny == goalY;
                    if (!isGoal && !IsWalkable(reg, nx, ny, forEnemy)) continue;

                    int ni = Grid.Index(nx, ny, sx);
                    if (_dist[ni] >= 0) continue;

                    _dist[ni] = _dist[cur] + 1;
                    _prev[ni] = cur;
                    _queue[tail++] = ni;
                }
            }

            return false;
        }

        /// <summary>Ближайшая свободная клетка вокруг центра (для спавна без наложений).</summary>
        public static bool TryFindFreeCell(EntityRegistry reg, GridPos center, int radius, out GridPos cell)
        {
            cell = center;
            if (reg.map == null) return false;
            if (IsSpawnFree(reg, center)) return true;

            for (int r = 1; r <= radius; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;

                        var p = new GridPos(center.x + dx, center.y + dy);
                        if (!reg.map.InBounds(p.x, p.y)) continue;
                        if (!IsSpawnFree(reg, p)) continue;

                        cell = p;
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsSpawnFree(EntityRegistry reg, GridPos p)
        {
            if (!reg.map.InBounds(p.x, p.y)) return false;

            var tile = reg.map.Get(p);
            if (tile.unitId >= 0 && reg.units.TryGetValue(tile.unitId, out var u) && !u.IsDead) return false;
            if (tile.buildingId >= 0) return false;

            int bi = tile.biome;
            var defs = reg.map.biomeDefs;
            var biome = defs != null && bi >= 0 && bi < defs.Length ? defs[bi] : null;

            // На горах не спавним: оттуда не выйти, горы непроходимы совсем.
            if (MapRules.IsMountain(biome)) return false;

            return MapRules.Passability(reg.map.biomeMap, p.x, p.y) > 1;
        }
    }
}
