using System;
using System.Collections.Generic;
using Game.Config;
using Game.Contracts;

namespace Game.Entities
{
    public sealed class UnitSystem
    {
        private readonly EntityRegistry _reg;
        private readonly IEventBus _bus;

        /// <summary>Юнит завершил цикл добычи (донёс ресурс). Экономика начисляет налог.</summary>
        public Action<RuntimeUnit> OnDelivered;

        /// <summary>Куда положить доставленный ресурс: пул ратуши → профильный склад.</summary>
        public Action<ResourceId, int> Store;

        /// <summary>
        /// Точка выгрузки для работника с грузом (Bootstrap → AiSystem.FindReceiver).
        /// Нужна, когда прежняя точка стала недостижима: ищем другую по доступности пути.
        /// </summary>
        public Func<RuntimeUnit, ResourceId, GridPos, GridPos> FindReceiver;

        /// <summary>Задержка появления лута, секунды (RuleConfig.lootAppearDelay).</summary>
        public float LootAppearDelay = 3f;

        private readonly Random _rng = new Random(12345);

        public UnitSystem(EntityRegistry reg, IEventBus bus)
        {
            _reg = reg;
            _bus = bus;
        }

        public RuntimeUnit Spawn(ProfessionId prof, GridPos cell, bool enemy = false, int homeBuildingId = -1,
            ProfessionConfig statsOverride = null)
        {
            // Каждая профессия берёт свой конфиг (раньше все получали один professionConfig).
            // Ред. 38: у варианта врага из RuleConfig.enemyVariants свои характеристики;
            // пусто — общий вражеский профиль ConfigRoot.enemyProfession, как раньше.
            var cfg = enemy
                ? (statsOverride != null ? statsOverride : _reg.EnemyProfession)
                : _reg.ProfessionOf(prof);

            var u = new RuntimeUnit
            {
                id = _reg.NewUnitId(),
                profession = prof,
                cfg = cfg,
                cell = cell,
                hp = cfg != null ? cfg.maxHp : 10,
                state = UnitState.Free,
                IsEnemy = enemy,
                homeBuildingId = homeBuildingId,
                patrolCenter = cell
            };

            // Мародёрство: враг приходит с золотом в кармане, при гибели оно падает лутом.
            if (enemy)
                u.pocketGold = EnemyPocket();

            _reg.RegisterUnit(u);
            _bus.PublishUnitSpawned(u.id, cell, prof);
            return u;
        }

        private int EnemyPocket()
        {
            if (_reg.config == null || _reg.config.ruleConfig == null) return 0;
            return Math.Max(0, _reg.config.ruleConfig.enemyPocketGold);
        }

        public void SetState(RuntimeUnit u, UnitState next)
        {
            if (u.state == next) return;

            var from = u.state;
            u.state = next;
            _bus.PublishUnitStateChanged(u.id, from, next);
        }

        /// <summary>
        /// Освободить юнита от здания и работы. Нужно мобилизации: работник бросает
        /// место и уходит защищать базу. Груз падает лутом по §10.5.
        /// </summary>
        public void Release(RuntimeUnit u, bool dropCargo)
        {
            if (u == null || u.IsDead) return;

            if (dropCargo && u.carrying)
            {
                _reg.loots.Add(new LootEntity
                {
                    id = _reg.NewLootId(),
                    resource = u.carriedResource,
                    amount = Math.Max(1, u.carriedAmount),
                    cell = u.cell,
                    picked = false,
                    lifetime = -LootAppearDelay
                });
            }

            u.carrying = false;
            u.carriedAmount = 1;
            u.homeBuildingId = -1;
            u.hasTaskTile = false;
            u.hasPatrol = false;

            // Флаг «Внимание» снимает с исполнителя: следующий свободный житель
            // подхватит его в AiSystem.
            if (u.hasAttentionOrder)
            {
                var flag = _reg.FindAttentionFlag(u.attentionFlagId);
                if (flag != null) flag.workerId = -1;
                u.hasAttentionOrder = false;
                u.attentionFlagId = -1;
            }

            // Снятый с башни дозорный снова воин (GDD §9.2).
            if (u.profession == ProfessionId.Watchman)
            {
                u.profession = ProfessionId.Warrior;
                var wcfg = _reg.ProfessionOf(ProfessionId.Warrior);
                if (wcfg != null) u.cfg = wcfg;
            }

            SetState(u, UnitState.Free);
        }

        /// <summary>
        /// Мобилизация: житель бросает место и груз (груз падает лутом, §10.5)
        /// и переходит в ополчение. Дом и задание забываются: после отбоя работу
        /// выдаёт заново здание или игрок.
        /// </summary>
        public bool TryMobilize(RuntimeUnit u)
        {
            if (u == null || u.IsDead || u.IsEnemy) return false;
            if (u.mobilized) return true;

            Release(u, true);

            u.mobilized = true;
            u.mobilizeUntil = 0f;   // 0 — бессрочно, до отбоя
            u.targetId = -1;
            u.attackTimer = 0f;
            return true;
        }

        /// <summary>Отбой: житель снова свободен. Бой не обрываем — его доиграет CombatSystem.</summary>
        public void Demobilize(RuntimeUnit u)
        {
            if (u == null || u.IsDead) return;

            u.mobilized = false;
            u.mobilizeUntil = 0f;
            u.targetId = -1;

            if (u.state == UnitState.Free) return;
            if (u.state == UnitState.Fighting) return;

            SetState(u, UnitState.Free);
        }

        public void Tick(float dt)
        {
            var dead = new List<int>(4);

            foreach (var u in _reg.units.Values)
            {
                if (u == null) continue;
                if (u.IsDead) { dead.Add(u.id); continue; }

                // Врагами управляет AiSystem.EnemyBehaviour.
                if (u.IsEnemy) continue;
                if (u.state == UnitState.Fighting) continue;
                if (IsInTower(u)) continue;
                if (u.cfg == null) continue;

                // Здание-дом исчезло, а юнит всё ещё «приписан» — освобождаем.
                if (u.state != UnitState.Hauling
                    && u.homeBuildingId >= 0
                    && (!_reg.buildings.TryGetValue(u.homeBuildingId, out var homeB) || !homeB.IsAlive))
                {
                    u.homeBuildingId = -1;
                    u.hasTaskTile = false;
                    SetState(u, UnitState.Free);
                    continue;
                }

                // Дом жив, но юнит ему больше не работник: например, после боя восстановился
                // старый preCombatBuildingId, а здание уже занято другим. Раньше такой юнит
                // оставался «приписанным» навсегда и до конца партии стоял в чужом здании.
                if (!u.IsCombat
                    && u.state != UnitState.Hauling
                    && u.homeBuildingId >= 0
                    && _reg.buildings.TryGetValue(u.homeBuildingId, out var homeOwner)
                    && homeOwner.IsAlive
                    && homeOwner.workerId != u.id)
                {
                    u.homeBuildingId = -1;
                    u.hasTaskTile = false;
                    u.hasTaskStand = false;
                    SetState(u, UnitState.Free);
                    continue;
                }

                // «При здании», а дома нет — так быть не должно: возвращаем в свободные.
                if ((u.state == UnitState.Assigned || u.state == UnitState.Working || u.state == UnitState.Repairing)
                    && u.homeBuildingId < 0)
                {
                    u.hasTaskTile = false;
                    u.hasTaskStand = false;
                    SetState(u, UnitState.Free);
                    continue;
                }

                // Патруль без области обхода — идти некуда: возвращаем в строй.
                if (u.state == UnitState.Patrolling && !u.hasPatrol)
                {
                    SetState(u, UnitState.Free);
                    continue;
                }

                float speed = Math.Max(0.1f, u.cfg.moveSpeed * Math.Max(0.1f, u.efficiency));
                u.moveTimer += dt * speed;
                if (u.moveTimer < 1f) continue;
                u.moveTimer = 0f;

                // Ред. 27, п. 6: мирный юнит, заметивший врага, убегает, а не работает.
                if (u.fleeing && !u.IsCombat && !u.mobilized)
                {
                    TickFlee(u);
                    continue;
                }

                if (u.state == UnitState.Free)
                {
                    TickFree(u);
                    continue;
                }

                if (!TryGetMoveTarget(u, out var target)) continue;

                if (u.cell.Equals(target))
                {
                    Arrive(u);
                    continue;
                }

                if (!MoveTowards(u, target) && u.state == UnitState.Hauling)
                {
                    // Путь к точке выгрузки пропал по дороге (перекрыли постройки, горы,
                    // сменилась ратуша) — назначаем другую достижимую точку.
                    RetargetCarry(u);
                }
            }

            for (int i = 0; i < dead.Count; i++)
            {
                if (_reg.units.TryGetValue(dead[i], out var deadUnit)) _reg.RemoveUnit(deadUnit);
            }
        }

        /// <summary>Радиус ожидания у ратуши: свободный житель стоит на расстоянии 1–2 клеток.</summary>
        private const int WaitRadius = 2;

        private void TickFree(RuntimeUnit u)
        {
            // Мобилизованный житель не гуляет: он держится у ратуши и ждёт цели.
            if (u.mobilized) return;

            // Флаг «Внимание» (ред. 28): бежим проверять клетку, задачу выдаст AiSystem по прибытии.
            if (u.hasAttentionOrder)
            {
                var flag = _reg.FindAttentionFlag(u.attentionFlagId);
                if (flag == null)
                {
                    u.hasAttentionOrder = false;
                    u.attentionFlagId = -1;
                }
                else if (u.cell.x == u.attentionCell.x && u.cell.y == u.attentionCell.y)
                {
                    return;
                }
                else if (Pathfinder.CanReach(_reg, u, u.cell, u.attentionCell))
                {
                    MoveTowards(u, u.attentionCell);
                    return;
                }
                else
                {
                    u.hasAttentionOrder = false;
                    u.attentionFlagId = -1;
                    flag.workerId = -1;
                }
            }

            // Ред. 27, п. 4: идём к луту; подбор произойдёт только на его клетке.
            if (u.seekLoot)
            {
                LootEntity loot = FindLoot(u.lootTargetId);
                if (loot == null || loot.picked)
                {
                    u.seekLoot = false;
                    u.lootTargetId = -1;
                }
                else if (u.cell.x == loot.cell.x && u.cell.y == loot.cell.y)
                {
                    return;   // стоит на луте — его заберёт AiSystem в этом же тике
                }
                else if (Pathfinder.CanReach(_reg, u, u.cell, loot.cell))
                {
                    MoveTowards(u, loot.cell);
                    return;
                }
                else
                {
                    u.seekLoot = false;
                    u.lootTargetId = -1;
                }
            }

            // Свободные жители ждут назначения у ратуши: 1–2 клетки от неё, в основном idle.
            // Стоящие рядом не двигаются; те, кто дальше (или в самой ратуше), идут к кольцу.
            var hall = _reg.TownHall;
            bool inRing = false;

            if (!u.IsCombat && hall != null && hall.IsAlive)
            {
                int toHall = MapRules.Distance(u.cell, hall.cell);
                inRing = toHall >= 1 && toHall <= WaitRadius;

                // Кольцо занято (жителей больше, чем мест) или до него не дойти —
                // не стоим колом: юнит гуляет по любой свободной клетке.
                if (!inRing && TryWaitingCell(u, hall, out var spot))
                {
                    MoveTowards(u, spot);
                    return;
                }
            }

            bool wander = _reg.config != null && _reg.config.viewConfig != null && _reg.config.viewConfig.freeWander;
            if (!wander) return;
            if (_rng.Next(0, 4) != 0) return;

            var n = Grid.Neighbours4[_rng.Next(0, Grid.Neighbours4.Length)];
            int nx = u.cell.x + n.x;
            int ny = u.cell.y + n.y;

            if (!Pathfinder.CanEnter(_reg, nx, ny, u)) return;

            // Из кольца ожидания не выходим: шаг только внутри него (если юнит в кольце).
            if (inRing && hall != null && hall.IsAlive)
            {
                int d = MapRules.Distance(new GridPos(nx, ny), hall.cell);
                if (d < 1 || d > WaitRadius) return;
            }

            _reg.MoveUnit(u, new GridPos(nx, ny));
        }

        private LootEntity FindLoot(int lootId)
        {
            if (lootId < 0) return null;

            var list = _reg.loots;
            for (int i = 0; i < list.Count; i++)
            {
                var l = list[i];
                if (l != null && l.id == lootId) return l;
            }

            return null;
        }

        /// <summary>
        /// Бегство мирного юнита: к ратуше, если там нет врага, иначе в сторону от
        /// ближайшего врага (ред. 27, п. 6). Нормальный FSM не трогаем — после
        /// опасности юнит вернётся к работе.
        /// </summary>
        private void TickFlee(RuntimeUnit u)
        {
            var map = _reg.map;
            if (map == null) { u.fleeing = false; return; }

            RuntimeUnit enemy = NearestEnemy(u);
            if (enemy == null) { u.fleeing = false; return; }

            var hall = _reg.TownHall;
            bool hallSafe = hall != null && hall.IsAlive
                            && MapRules.Distance(hall.cell, enemy.cell) > 2;

            if (hallSafe && !u.cell.Equals(hall.cell)
                && MapRules.Distance(u.cell, hall.cell) > 1
                && Pathfinder.CanReach(_reg, u, u.cell, hall.cell))
            {
                if (MoveTowards(u, hall.cell)) return;
            }

            // Ратуша под угрозой или путь к ней закрыт: шаг в сторону от врага,
            // по возможности ближе к ратуше.
            GridPos best = u.cell;
            int bestScore = int.MinValue;

            for (int i = 0; i < Grid.Neighbours4.Length; i++)
            {
                int nx = u.cell.x + Grid.Neighbours4[i].x;
                int ny = u.cell.y + Grid.Neighbours4[i].y;
                if (!map.InBounds(nx, ny)) continue;
                if (!Pathfinder.IsWalkable(_reg, nx, ny, false, u)) continue;

                int toEnemy = MapRules.Distance(new GridPos(nx, ny), enemy.cell);
                if (toEnemy == 0) continue;

                int toHall = hall != null && hall.IsAlive
                    ? MapRules.Distance(new GridPos(nx, ny), hall.cell)
                    : 0;
                int score = toEnemy * 10 - toHall;

                if (score <= bestScore) continue;
                bestScore = score;
                best = new GridPos(nx, ny);
            }

            if (!best.Equals(u.cell) && Pathfinder.CanEnter(_reg, best.x, best.y, u))
                _reg.MoveUnit(u, best);
        }

        private RuntimeUnit NearestEnemy(RuntimeUnit u)
        {
            RuntimeUnit best = null;
            int bestD = int.MaxValue;
            int range = Math.Max(1, u.cfg != null ? u.cfg.visionRange : 3);

            foreach (var e in _reg.AliveUnits())
            {
                if (e == null || e.IsEnemy == u.IsEnemy || e.IsDead) continue;

                int d = MapRules.Distance(u.cell, e.cell);
                if (d > range) continue;
                if (d >= bestD) continue;

                bestD = d;
                best = e;
            }

            return best;
        }

        /// <summary>
        /// Свободная клетка ожидания у ратуши: 1–2 клетки по Манхэттену, без здания и
        /// без чужого юнита, достижимая. Начало перебора сдвинуто на id — жители
        /// расходятся по кольцу, а не встают в одну точку.
        /// </summary>
        private bool TryWaitingCell(RuntimeUnit u, RuntimeBuilding hall, out GridPos spot)
        {
            spot = u.cell;

            var map = _reg.map;
            if (map == null) return false;

            var ring = new List<GridPos>(16);

            for (int dy = -WaitRadius; dy <= WaitRadius; dy++)
            {
                for (int dx = -WaitRadius; dx <= WaitRadius; dx++)
                {
                    int m = Math.Abs(dx) + Math.Abs(dy);
                    if (m < 1 || m > WaitRadius) continue;

                    int x = hall.cell.x + dx, y = hall.cell.y + dy;
                    if (!map.InBounds(x, y)) continue;
                    if (Grid.IsPerimeter(x, y, map.sizeX, map.sizeY)) continue;

                    var tile = map.Get(x, y);
                    if (tile.buildingId >= 0) continue;
                    if (tile.unitId >= 0 && tile.unitId != u.id) continue;

                    ring.Add(new GridPos(x, y));
                }
            }

            if (ring.Count == 0) return false;

            int start = Math.Abs(u.id) % ring.Count;

            for (int k = 0; k < ring.Count; k++)
            {
                var c = ring[(start + k) % ring.Count];
                if (!Pathfinder.CanEnter(_reg, c.x, c.y, u)) continue;
                if (Pathfinder.Distance(_reg, u.cell, c, false) < 0) continue;

                spot = c;
                return true;
            }

            return false;
        }

        private bool IsInTower(RuntimeUnit u)
        {
            if (u.homeBuildingId < 0) return false;
            if (!_reg.buildings.TryGetValue(u.homeBuildingId, out var b)) return false;

            return b.IsAlive && b.cfg.attackRequiresWorker
                   && u.cell.x == b.cell.x && u.cell.y == b.cell.y;
        }

        private bool TryGetMoveTarget(RuntimeUnit u, out GridPos t)
        {
            t = u.cell;

            switch (u.state)
            {
                case UnitState.Patrolling:
                    if (!u.hasPatrol) return false;
                    t = NextPatrolCell(u);
                    return true;

                case UnitState.Hauling:
                    t = u.carryTarget;
                    return true;

                case UnitState.Repairing:
                    if (u.homeBuildingId < 0) return false;
                    if (!_reg.buildings.TryGetValue(u.homeBuildingId, out var rb) || !rb.IsAlive) return false;
                    t = rb.cell;
                    return true;

                case UnitState.Assigned:
                case UnitState.Working:
                    if (u.hasTaskTile) { t = u.hasTaskStand ? u.taskStand : u.taskTile; return true; }

                    if (u.homeBuildingId >= 0)
                    {
                        if (!_reg.buildings.TryGetValue(u.homeBuildingId, out var b) || !b.IsAlive) return false;
                        t = b.cell;
                        return true;
                    }

                    return false;

                default:
                    return false;
            }
        }

        private GridPos NextPatrolCell(RuntimeUnit u)
        {
            // Радиус патруля — из профессии, если задан, иначе общий из RuleConfig (GDD §10).
            int ruleRadius = _reg.config != null ? _reg.config.ruleConfig.patrolRadius : 3;
            int r = Math.Max(1, u.cfg != null && u.cfg.patrolRadius > 0 ? u.cfg.patrolRadius : ruleRadius);
            int cx = u.patrolCenter.x;
            int cy = u.patrolCenter.y;

            // GDD §13.5: область — заливка (все клетки в радиусе), обход по возрастанию индекса.
            var map = _reg.map;
            if (map == null) return u.cell;

            var area = new List<GridPos>((2 * r + 1) * (2 * r + 1));
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) > r) continue;
                    int x = cx + dx, y = cy + dy;
                    if (!map.InBounds(x, y)) continue;
                    if (Grid.IsPerimeter(x, y, map.sizeX, map.sizeY)) continue;
                    area.Add(new GridPos(x, y));
                }
            }

            if (area.Count == 0) return u.cell;

            area.Sort((a, b) => Grid.Index(a.x, a.y, map.sizeX).CompareTo(Grid.Index(b.x, b.y, map.sizeX)));

            for (int i = 0; i < area.Count; i++)
            {
                u.patrolIndex = (u.patrolIndex + 1) % area.Count;
                var p = area[u.patrolIndex];
                if (!Pathfinder.IsWalkable(_reg, p.x, p.y, false)) continue;
                return p;
            }

            return u.cell;
        }

        /// <summary>Приказ патруля (GDD §13.5): дозорный получает область вокруг указанной клетки.</summary>
        public bool AssignPatrol(RuntimeUnit u, GridPos center)
        {
            if (u == null || u.IsDead || u.IsEnemy) return false;
            if (u.mobilized) return false;   // ополченец не уходит в патруль
            if (u.cfg == null || !u.cfg.isCombat) return false;
            if (u.state != UnitState.Free && u.state != UnitState.Patrolling) return false;

            u.patrolCenter = center;
            u.hasPatrol = true;
            u.patrolIndex = -1;

            if (u.state != UnitState.Patrolling) SetState(u, UnitState.Patrolling);
            return true;
        }

        private void Arrive(RuntimeUnit u)
        {
            switch (u.state)
            {
                case UnitState.Hauling:
                    Deliver(u);
                    break;

                case UnitState.Assigned:
                    SetState(u, UnitState.Working);
                    break;

                case UnitState.Patrolling:
                    u.actionTimer = Math.Max(0.1f, _reg.config != null ? _reg.config.ruleConfig.patrolPause : 0.5f);
                    break;
            }
        }

        /// <summary>
        /// Точка выгрузки недостижима. Спрашиваем другую (ратуша → склад → своё здание),
        /// а если достижимых приёмников нет — целимся в свою клетку: Deliver положит
        /// ресурс в здание под ногами, если оно принимает, иначе уронит его лутом.
        /// </summary>
        private void RetargetCarry(RuntimeUnit u)
        {
            if (u == null || !u.carrying) return;
            if (Pathfinder.CanReach(_reg, u, u.cell, u.carryTarget)) return; // маршрут есть — ждём шага

            var next = FindReceiver != null
                ? FindReceiver(u, u.carriedResource, u.cell)
                : new GridPos(-1, -1);

            u.carryTarget = next.x >= 0 ? next : u.cell;
        }

        private void Deliver(RuntimeUnit u)
        {
            var dst = _reg.BuildingAt(u.carryTarget);
            bool stored = false;

            if (dst != null && dst.IsAlive)
            {
                // Ратуша принимает любой ресурс: её пул — первая остановка, дальше
                // ResourcePool сам решает, пул это или профильный склад.
                bool accepted = dst.IsTownHall || dst.CanStore(u.carriedResource);
                if (accepted)
                {
                    int amount = Math.Max(1, u.carriedAmount);

                    if (Store != null) Store(u.carriedResource, amount);
                    else dst.gatheredBuffer += amount;

                    stored = true;
                }
            }

            if (!stored)
            {
                _reg.loots.Add(new LootEntity
                {
                    id = _reg.NewLootId(),
                    resource = u.carriedResource,
                    amount = Math.Max(1, u.carriedAmount),
                    cell = u.cell,
                    picked = false,
                    lifetime = -LootAppearDelay
                });
            }
            else
            {
                // Налог за цикл добычи начисляет экономика.
                OnDelivered?.Invoke(u);
            }

            u.carrying = false;
            u.carriedAmount = 1;

            // Патрульный, подобравший лут, возвращается на маршрут, а не в свободные.
            if (u.hasPreLootState)
            {
                var previous = u.preLootState;
                u.hasPreLootState = false;

                if (previous == UnitState.Patrolling && u.hasPatrol)
                {
                    SetState(u, UnitState.Patrolling);
                    return;
                }
            }

            if (u.homeBuildingId >= 0
                && _reg.buildings.TryGetValue(u.homeBuildingId, out var home)
                && home.IsAlive)
            {
                SetState(u, UnitState.Assigned);
            }
            else
            {
                u.homeBuildingId = -1;
                u.hasTaskTile = false;
                SetState(u, UnitState.Free);
            }
        }

        /// <summary>Один шаг к цели по маршруту. true — юнит сдвинулся.</summary>
        public bool MoveTowards(RuntimeUnit u, GridPos target)
        {
            if (u == null || u.IsDead) return false;
            if (u.cell.Equals(target)) return false;

            if (!Pathfinder.TryNextStepFor(_reg, u, u.cell, target, out var step))
            {
                // BFS не нашёл маршрут: цель может стоять на «непроходимом» биоме.
                if (MapRules.Distance(u.cell, target) != 1) return false;
                step = target;
            }

            if (!Pathfinder.CanEnter(_reg, step.x, step.y, u))
            {
                return false;
            }

            _reg.MoveUnit(u, step);
            return true;
        }

        /// <summary>Проходима ли клетка для юнита (с учётом занятости).</summary>
        public bool IsWalkable(GridPos p, RuntimeUnit mover) => Pathfinder.CanEnter(_reg, p.x, p.y, mover);
    }
}
