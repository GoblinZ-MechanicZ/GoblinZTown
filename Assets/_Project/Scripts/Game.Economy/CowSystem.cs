using System.Collections.Generic;
using Game.Config;
using Game.Contracts;
using Game.Entities;
using UnityEngine;

namespace Game.Economy
{
    /// <summary>
    /// Коровы (ред. 45). Корова — объект карты, а не юнит и не лут: не входит в население,
    /// голод, тревогу и мобилизацию, не выбирается тапом, не имеет здоровья.
    ///
    /// Счёт: одна корова на каждые foodPerCow (5) единиц пищи в панели ресурсов —
    /// ResourcePool.Available(Food). Новая корова появляется в радиусе 0–3 клетки от
    /// случайной работающей фермы; работающих ферм нет — от любой фермы; ферм нет — от
    /// ратуши. Лишняя корова (пищи стало меньше) просто исчезает — случайная из стада.
    /// </summary>
    public sealed class CowSystem
    {
        private readonly EntityRegistry _reg;
        private readonly ResourcePool _pool;
        private readonly CowConfig _cfg;

        public CowSystem(EntityRegistry reg, ResourcePool pool, CowConfig cfg)
        {
            _reg = reg;
            _pool = pool;
            _cfg = cfg;
        }

        /// <summary>Пища на одну корову (из конфига, по умолчанию 5).</summary>
        public int FoodPerCow => _cfg != null ? Mathf.Max(1, _cfg.foodPerCow) : 5;

        public void Tick(float dt)
        {
            if (_reg == null) return;

            SyncCount();
            Wander(dt);
        }

        /// <summary>Сколько коров положено по пище в панели ресурсов.</summary>
        public int TargetCount()
        {
            if (_pool == null) return 0;
            return Mathf.Max(0, _pool.Available(ResourceId.Food)) / FoodPerCow;
        }

        // ------------------------------------------------------------ счёт и появление

        private void SyncCount()
        {
            var cows = _reg.cows;
            if (cows == null || _reg.map == null) return;

            int want = TargetCount();

            // Лишние коровы просто исчезают — случайные (ред. 45).
            while (cows.Count > want)
                cows.RemoveAt(Random.Range(0, cows.Count));

            // Недостающая появляется по одной за тик — так видно, как она возникает.
            if (cows.Count < want)
            {
                var anchor = PickAnchor();
                if (anchor != null) SpawnOne(anchor);
            }
        }

        /// <summary>
        /// Якорь появления: случайная работающая ферма, иначе любая ферма, иначе ратуша.
        /// null — нет ни ферм, ни ратуши (появляться негде).
        /// </summary>
        private RuntimeBuilding PickAnchor()
        {
            var any = new List<RuntimeBuilding>(4);
            var working = new List<RuntimeBuilding>(4);

            foreach (var b in _reg.AliveBuildings())
            {
                if (!IsFarm(b)) continue;

                any.Add(b);
                if (b.state == BuildingState.InProgress && b.workerId >= 0) working.Add(b);
            }

            if (working.Count > 0) return working[Random.Range(0, working.Count)];
            if (any.Count > 0) return any[Random.Range(0, any.Count)];

            var hall = _reg.TownHall;
            return hall != null && hall.IsAlive ? hall : null;
        }

        /// <summary>Ферма — производство пищи по таймеру (в каталоге такая одна).</summary>
        public static bool IsFarm(RuntimeBuilding b)
        {
            return b != null && b.IsAlive && b.cfg != null
                   && b.cfg.productionMode == ProductionMode.Timer
                   && b.cfg.hasProducedResource && b.cfg.producedResource == ResourceId.Food;
        }

        /// <summary>Случайная свободная клетка в радиусе spawnRadius от якоря.</summary>
        private void SpawnOne(RuntimeBuilding anchor)
        {
            int radius = _cfg != null ? Mathf.Max(0, _cfg.spawnRadius) : 3;
            var candidates = new List<GridPos>(32);

            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dy = -radius; dy <= radius; dy++)
                {
                    if (Mathf.Abs(dx) + Mathf.Abs(dy) > radius) continue;
                    if (dx == 0 && dy == 0) continue;

                    var p = new GridPos(anchor.cell.x + dx, anchor.cell.y + dy);
                    if (!CanStand(p)) continue;
                    if (CowAt(p) != null) continue;
                    if (LootAt(p)) continue;

                    candidates.Add(p);
                }
            }

            if (candidates.Count == 0) return;

            var cell = candidates[Random.Range(0, candidates.Count)];

            var cow = new CowEntity
            {
                id = _reg.NewCowId(),
                cell = cell,
                // Смотрит на ферму (ред. 46): направление считается по клеткам, как у шага.
                facing = FacingByDelta(anchor.cell.x - cell.x, anchor.cell.y - cell.y),
                farmId = anchor.id,
                homeCell = anchor.cell,
                state = CowState.Waiting,
                timer = WaitTime() * 0.5f
            };

            _reg.cows.Add(cow);
        }

        // ------------------------------------------------------------ прогулка

        private void Wander(float dt)
        {
            var cows = _reg.cows;
            if (cows == null || _reg.map == null) return;

            for (int i = 0; i < cows.Count; i++)
            {
                var cow = cows[i];
                if (cow == null) continue;

                // Ферму снесли — корова дальше гуляет вокруг того, что осталось.
                if (!AnchorAlive(cow)) Retarget(cow);

                // На клетке коровы появилось здание — уходим на свободную соседнюю,
                // не дожидаясь паузы (иначе корова осталась бы «внутри» постройки).
                if (_reg.map.Get(cow.cell).buildingId >= 0)
                {
                    GridPos escape;
                    if (TryPickStep(cow, out escape))
                    {
                        StepCow(cow, escape);
                        cow.timer = StepTime;
                        continue;
                    }
                }

                cow.timer -= dt;

                if (cow.state == CowState.Walking)
                {
                    if (cow.timer <= 0f)
                    {
                        cow.state = CowState.Waiting;
                        cow.timer = WaitTime();
                    }
                    continue;
                }

                if (cow.timer > 0f) continue;

                GridPos next;
                if (TryPickStep(cow, out next))
                {
                    StepCow(cow, next);
                    cow.timer = StepTime;
                }
                else
                {
                    cow.timer = WaitTime();
                }
            }
        }

        private bool AnchorAlive(CowEntity cow)
        {
            if (cow.farmId < 0) return false;
            if (!_reg.buildings.TryGetValue(cow.farmId, out var b) || b == null || !b.IsAlive) return false;
            return true;
        }

        /// <summary>Якорь пропал: ближайшая живая ферма или ратуша, иначе остаёмся на месте.</summary>
        private void Retarget(CowEntity cow)
        {
            RuntimeBuilding best = null;
            int bestD = int.MaxValue;

            foreach (var b in _reg.AliveBuildings())
            {
                if (!IsFarm(b)) continue;

                int d = MapRules.Distance(cow.homeCell, b.cell);
                if (d >= bestD) continue;
                bestD = d;
                best = b;
            }

            if (best == null)
            {
                var hall = _reg.TownHall;
                if (hall != null && hall.IsAlive) best = hall;
            }

            if (best == null)
            {
                cow.farmId = -1;
                return;
            }

            cow.farmId = best.id;
            cow.homeCell = best.cell;
        }

        /// <summary>Шаг на соседнюю клетку в радиусе прогулки; нет свободной — стоим.</summary>
        private bool TryPickStep(CowEntity cow, out GridPos next)
        {
            next = cow.cell;

            int radius = _cfg != null ? Mathf.Max(0, _cfg.wanderRadius) : 3;
            int start = Random.Range(0, 4);

            for (int k = 0; k < 4; k++)
            {
                int dir = (start + k) & 3;
                int dx = dir == 0 ? 1 : dir == 1 ? -1 : 0;
                int dy = dir == 2 ? 1 : dir == 3 ? -1 : 0;

                var p = new GridPos(cow.cell.x + dx, cow.cell.y + dy);

                if (Mathf.Abs(p.x - cow.homeCell.x) + Mathf.Abs(p.y - cow.homeCell.y) > radius) continue;
                if (!CanStand(p)) continue;
                if (CowAt(p) != null) continue;

                next = p;
                return true;
            }

            return false;
        }

        // ------------------------------------------------------------ кража врагом

        /// <summary>
        /// Враг схватил корову (ред. 45): корова исчезает, пища сразу уменьшается на
        /// foodPerCow, а враг переходит в «переноску» и идёт к воротам. Возвращает false,
        /// если коровы уже нет в реестре.
        /// </summary>
        public bool GrabCow(RuntimeUnit unit, CowEntity cow)
        {
            if (unit == null || cow == null || _reg == null) return false;
            if (_reg.cows == null || !_reg.cows.Contains(cow)) return false;

            int available = _pool != null ? Mathf.Max(0, _pool.Available(ResourceId.Food)) : 0;
            int amount = Mathf.Min(FoodPerCow, available);

            _reg.cows.Remove(cow);

            if (_pool != null && amount > 0) _pool.Spend(ResourceId.Food, amount);

            unit.cowCarrying = true;
            unit.cowFood = FoodPerCow;
            unit.cowExitCell = NearestEntrance(unit.cell);
            return true;
        }

        /// <summary>Ближайшие ворота (вход волны) — куда враг уносит корову.</summary>
        private GridPos NearestEntrance(GridPos from)
        {
            var entrances = _reg.map != null ? _reg.map.Entrances : null;
            if (entrances == null || entrances.Count == 0) return from;

            GridPos best = entrances[0];
            int bestD = int.MaxValue;

            for (int i = 0; i < entrances.Count; i++)
            {
                int d = MapRules.Distance(from, entrances[i]);
                if (d >= bestD) continue;
                bestD = d;
                best = entrances[i];
            }

            return best;
        }

        // ------------------------------------------------------------ мелочи

        /// <summary>
        /// Шаг коровы (ред. 46): клетка, состояние «гуляет» и направление. Вправо — когда
        /// мировой x растёт (в изометрии x = gx − gy), это и право-верх, и право-низ; иначе влево.
        /// </summary>
        private static void StepCow(CowEntity cow, GridPos next)
        {
            cow.facing = FacingByDelta(next.x - cow.cell.x, next.y - cow.cell.y);
            cow.cell = next;
            cow.state = CowState.Walking;
        }

        /// <summary>Направление «вправо/влево» по разнице клеток: вправо, если мировой x не убывает.</summary>
        private static CowFacing FacingByDelta(int dx, int dy)
            => (dx - dy) >= 0 ? CowFacing.Right : CowFacing.Left;

        /// <summary>
        /// Клетка, где корове можно стоять и шагать: в границах, без здания и юнита,
        /// не вода, не горы и не лес (лес — ресурс, корова в него не заходит).
        /// </summary>
        private bool CanStand(GridPos p)
        {
            if (_reg.map == null || !_reg.map.InBounds(p.x, p.y)) return false;
            if (!Pathfinder.IsSpawnFree(_reg, p)) return false;

            var tile = _reg.map.Get(p);
            var defs = _reg.map.biomeDefs;

            if (defs != null && tile.biome >= 0 && tile.biome < defs.Length)
            {
                var def = defs[tile.biome];
                if (MapRules.IsForest(def) || MapRules.IsMountain(def)) return false;
            }

            return true;
        }

        private CowEntity CowAt(GridPos p)
        {
            var cows = _reg.cows;
            if (cows == null) return null;

            for (int i = 0; i < cows.Count; i++)
            {
                var c = cows[i];
                if (c != null && c.cell.x == p.x && c.cell.y == p.y) return c;
            }

            return null;
        }

        private bool LootAt(GridPos p)
        {
            var loots = _reg.loots;
            if (loots == null) return false;

            for (int i = 0; i < loots.Count; i++)
            {
                var l = loots[i];
                if (l != null && !l.picked && l.cell.x == p.x && l.cell.y == p.y) return true;
            }

            return false;
        }

        private float WaitTime()
        {
            float min = _cfg != null ? Mathf.Max(0.1f, _cfg.waitMin) : 1.5f;
            float max = _cfg != null ? Mathf.Max(min, _cfg.waitMax) : 4f;
            return Random.Range(min, max);
        }

        private float StepTime => _cfg != null ? Mathf.Max(0.05f, _cfg.stepSeconds) : 0.35f;
    }
}
