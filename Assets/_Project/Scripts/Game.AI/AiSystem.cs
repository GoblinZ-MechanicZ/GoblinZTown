using System;
using Game.Config;
using Game.Contracts;
using Game.Entities;

namespace Game.AI
{
    /// <summary>
    /// ИИ: раздача работы добытчикам, патрули, подбор лута, поведение врагов.
    /// Состоянием зданий управляет только через BuildingSystem (GDD §20).
    /// </summary>
    public sealed class AiSystem
    {
        private readonly EntityRegistry _reg;
        private readonly IEventBus _bus;
        private readonly RuleConfig _rules;
        private readonly EconomyConfig _eco;
        private readonly BuildingSystem _buildings;

        /// <summary>Сколько ресурса доступно (пул + склады): назначается Bootstrap → ResourcePool.Available.</summary>
        public Func<ResourceId, int> Available;

        /// <summary>Есть ли место в пуле ратуши: назначается Bootstrap → ResourcePool.PoolHasRoom.</summary>
        public Func<ResourceId, bool> PoolHasRoom;

        /// <summary>
        /// Ред. 45: враг схватил корову. Назначается Bootstrap → CowSystem.GrabCow:
        /// корова исчезает, пища −5, враг получает «переноску». false — коровы уже нет.
        /// </summary>
        public Func<RuntimeUnit, CowEntity, bool> OnCowGrab;

        public AiSystem(EntityRegistry reg, IEventBus bus, RuleConfig rules, EconomyConfig eco,
            BuildingSystem buildings)
        {
            _reg = reg;
            _bus = bus;
            _rules = rules;
            _eco = eco;
            _buildings = buildings;
        }

        public void Tick(float dt)
        {
            AssignGatherWorkers();
            AutoPickupLoot(dt);
            UpdateAttentionFlags(dt);
            EnemyBehaviour(dt);
        }

        private void AssignGatherWorkers()
        {
            foreach (var b in _reg.AliveBuildings())
            {
                if (!b.ProducesByGather) continue;
                if (b.state != BuildingState.InProgress) continue;
                if (b.workerId < 0) continue;
                if (!_reg.units.TryGetValue(b.workerId, out var u) || u.IsDead) continue;
                if (u.state == UnitState.Fighting || u.state == UnitState.Hauling) continue;
                if (u.mobilized) continue;   // ополченец не берёт добычу
                if (u.hasTaskTile && !IsTaskValid(u, b))
                {
                    // Задание устарело: тайл срублен или занят (врагом, стройкой, руинами),
                    // либо до места добычи больше не дойти. Раньше лесоруб с hasTaskTile = true
                    // не получал нового задания никогда: рубка молча пропускала такой тайл,
                    // а раздача работы — самого работника (он «залипал» в лесу).
                    ClearTask(u);
                }
                if (u.hasTaskTile) continue;
                // Рабочий считается «на месте», если стоит в здании или рядом с ним:
                // клетка здания бывает занята или окружена непроходимым биомом.
                if (MapRules.Distance(u.cell, b.cell) > 1) continue;

                if (TryChooseTile(b, u, out var tile))
                {
                    u.hasTaskTile = true;
                    u.taskTile = tile;
                    // Ред. 27, п. 4: добыча идёт только с клетки, на которой стоит рабочий.
                    u.hasTaskStand = true;
                    u.taskStand = tile;
                    if (u.state != UnitState.Assigned) SetUnitState(u, UnitState.Assigned);
                }
                else
                {
                    // Ресурсов в радиусе нет — или они есть, но до них не дойти (горы,
                    // постройки). Раньше во втором случае работник оставался ни с чем:
                    // здание считало его своим, а вызов другого здания он не слышал
                    // (он не Free) — то самое «залипание». Освобождаем через владельца FSM.
                    _buildings.ReleaseGatherWorker(b);
                }
            }
        }

        /// <summary>
        /// Ближайшая добываемая клетка, на которую рабочий может встать. Ресурсный биом
        /// (лес, горы) может быть непроходимым — для рабочего этой добычи он проходим
        /// (ред. 27, пп. 4–5), поэтому «стоять рядом» больше не нужно.
        /// </summary>
        private bool TryChooseTile(RuntimeBuilding b, RuntimeUnit unit, out GridPos result)
        {
            result = default;
            if (_reg.map == null || unit == null) return false;

            // Нужный ресурс: gatherResource, а если галочка hasGatherResource не выставлена —
            // producedResource добывающего здания. Иначе шахтёр уходит в лес за деревом.
            ResourceId? wanted = null;

            if (b.cfg.productionMode == ProductionMode.Gather)
                wanted = b.cfg.hasGatherResource ? b.cfg.gatherResource : b.cfg.producedResource;
            int range = b.cfg.hasMaxResourceRange ? Math.Max(1, b.cfg.maxResourceRange) : 8;
            var dist = Pathfinder.UnitDistanceMap(_reg, unit, b.cell);
            if (dist == null) return false;

            int sx = _reg.map.sizeX;
            int best = int.MaxValue;
            bool found = false;

            for (int dx = -range; dx <= range; dx++)
            {
                for (int dy = -range; dy <= range; dy++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) > range) continue;

                    int x = b.cell.x + dx;
                    int y = b.cell.y + dy;
                    if (!_reg.map.InBounds(x, y)) continue;

                    var tile = _reg.map.Get(x, y);
                    if (tile.depleted || tile.stock <= 0) continue;
                    if (tile.buildingId >= 0) continue;
                    if (tile.unitId >= 0 && tile.unitId != unit.id) continue;

                    var biome = _reg.map.biomeDefs[tile.biome];
                    if (biome == null) continue;
                    ResourceId? tileResource = MapRules.ResourceOf(_reg.map.biomeMap, tile);
                    if (!tileResource.HasValue) continue;
                    if (wanted.HasValue && tileResource.Value != wanted.Value) continue;
                    if (!Pathfinder.IsWalkable(_reg, x, y, false, unit)) continue;

                    int d = dist[Grid.Index(x, y, sx)];
                    if (d <= 0 || d > range || d >= best) continue;

                    best = d;
                    result = new GridPos(x, y);
                    found = true;
                }
            }

            return found;
        }

        /// <summary>Нужный зданию ресурс: gatherResource, а если галочка не выставлена — producedResource.</summary>
        private ResourceId? WantedResource(RuntimeBuilding b)
        {
            if (b.cfg.productionMode != ProductionMode.Gather) return null;
            return b.cfg.hasGatherResource ? b.cfg.gatherResource : b.cfg.producedResource;
        }

        /// <summary>
        /// Годится ли ещё задание работника (ред. 25). Тайл мог быть срублен врагом
        /// (AiSystem.ChopForest), занят постройкой или руинами, а место добычи — стать
        /// недостижимым. Раньше такой работник оставался с hasTaskTile = true навсегда:
        /// рубка молча пропускала его тайл, а раздача работы — самого работника.
        /// </summary>
        private bool IsTaskValid(RuntimeUnit u, RuntimeBuilding b)
        {
            var map = _reg.map;
            if (map == null || !map.InBounds(u.taskTile.x, u.taskTile.y)) return false;

            var tile = map.Get(u.taskTile);
            if (tile.depleted || tile.stock <= 0) return false;
            if (tile.buildingId >= 0) return false;   // на клетке ресурса встало здание

            var biome = map.biomeDefs != null && tile.biome >= 0 && tile.biome < map.biomeDefs.Length
                ? map.biomeDefs[tile.biome] : null;
            if (biome == null) return false;

            ResourceId? res = MapRules.ResourceOf(map.biomeMap, tile);
            if (!res.HasValue) return false;

            ResourceId? wanted = WantedResource(b);
            if (wanted.HasValue && res.Value != wanted.Value) return false;

            GridPos stand = u.taskTile;
            if (!Pathfinder.IsWalkable(_reg, stand.x, stand.y, false, u)) return false;

            // Дорогу проверяем только идущему (Assigned): стоящий на месте не тратит BFS.
            if (u.state == UnitState.Assigned && !u.cell.Equals(stand)
                && Pathfinder.UnitDistance(_reg, u, u.cell, stand) < 0) return false;
            return true;
        }

        /// <summary>Снять задание; работник у здания снова «назначен» и ждёт новую клетку.</summary>
        private void ClearTask(RuntimeUnit u)
        {
            u.hasTaskTile = false;
            u.hasTaskStand = false;
            if (u.state == UnitState.Working) SetUnitState(u, UnitState.Assigned);
        }

        private void AutoPickupLoot(float dt)
        {
            if (_reg.loots.Count == 0) return;

            bool foodRisk = IsFoodRisk();
            bool released = false;   // одного работника за тик достаточно

            for (int i = _reg.loots.Count - 1; i >= 0; i--)
            {
                var l = _reg.loots[i];
                if (l == null) { _reg.loots.RemoveAt(i); continue; }

                if (l.picked) { _reg.loots.RemoveAt(i); continue; }

                if (l.lifetime < 0f)
                {
                    l.lifetime += dt; // «людоедский» лут появляется с задержкой
                    continue;
                }

                if (_eco.lootLifetime > 0f)
                {
                    l.lifetime += dt;
                    if (l.lifetime >= _eco.lootLifetime) { _reg.loots.RemoveAt(i); continue; }
                }

                // Еда при риске голода важнее очереди: её несёт ближайший свободный
                // житель с любого расстояния, а если свободных нет — ближайший работник.
                bool urgentFood = l.resource == ResourceId.Food && foodRisk;

                // Голодный съедает еду с земли на месте (EconomyConfig.hungerEatLoot):
                // единица еды уходит в счётчик голода, а не в склад.
                if (_eco.hungerEnabled && _eco.hungerEatLoot && l.resource == ResourceId.Food
                    && TryEatLootOnSpot(l))
                {
                    if (l.amount <= 0) l.picked = true;
                    continue;
                }

                // Ред. 27, п. 4: лут подбирает только юнит, стоящий на его клетке.
                if (TryPickupOnTile(l))
                {
                    if (l.amount <= 0) l.picked = true;
                    continue;
                }

                // Свободный житель идёт к луту и подберёт его, только когда встанет на клетку.
                AssignLootSeeker(l, urgentFood, ref released);
            }
        }

        /// <summary>Подбор лута юнитом, который стоит на клетке лута. Одна единица за раз.</summary>
        private bool TryPickupOnTile(LootEntity l)
        {
            foreach (var u in _reg.AliveUnits())
            {
                if (!CanPickupLoot(u)) continue;
                if (u.cell.x != l.cell.x || u.cell.y != l.cell.y) continue;

                GridPos target = FindReceiver(u, l.resource, u.cell);
                if (target.x < 0) continue;

                // GDD §22.9: в руках ровно одна единица — стак дробится при подборе.
                u.hasPreLootState = true;
                u.preLootState = u.state;
                u.carrying = true;
                u.carriedResource = l.resource;
                u.carriedAmount = 1;
                u.carryTarget = target;
                u.seekLoot = false;
                u.lootTargetId = -1;
                SetUnitState(u, UnitState.Hauling);

                l.amount -= 1;
                return true;
            }

            return false;
        }

        /// <summary>Может ли этот юнит подобрать лут: любой свой, но не в бою, не с грузом и не на посту.</summary>
        private bool CanPickupLoot(RuntimeUnit u)
        {
            if (u == null || u.IsDead || u.IsEnemy || u.cfg == null) return false;
            if (u.mobilized || u.carrying) return false;
            if (u.state == UnitState.Hauling || u.state == UnitState.Fighting
                || u.state == UnitState.Dead) return false;

            if (u.homeBuildingId >= 0
                && _reg.buildings.TryGetValue(u.homeBuildingId, out var home)
                && home != null && home.IsAlive && home.cfg.attackRequiresWorker
                && u.cell.x == home.cell.x && u.cell.y == home.cell.y)
                return false;

            // Ред. 40: назначение в башню не прерывается — лут по дороге на пост не подбираем.
            if (u.homeBuildingId >= 0
                && _reg.buildings.TryGetValue(u.homeBuildingId, out var post)
                && post != null && post.IsAlive && post.cfg.attackRequiresWorker
                && post.workerId == u.id)
                return false;

            return true;
        }

        /// <summary>Назначить свободного жителя идти к луту (или снять работника ради еды).</summary>
        private void AssignLootSeeker(LootEntity l, bool urgentFood, ref bool released)
        {
            bool anyDistance = _eco.lootPickupAnywhere || urgentFood;
            RuntimeUnit picker = null;
            int best = int.MaxValue;

            foreach (var u in _reg.AliveUnits())
            {
                if (u.IsEnemy || !u.CanWork || u.mobilized) continue;
                if (u.state != UnitState.Free) continue;
                if (u.hasAttentionOrder) continue;
                if (u.seekLoot && u.lootTargetId >= 0 && u.lootTargetId != l.id) continue;

                int d = MapRules.Distance(u.cell, l.cell);
                if (!anyDistance && d > Math.Max(0, _eco.lootPickupRadius)) continue;
                if (d >= best) continue;
                if (!Pathfinder.CanReach(_reg, u, u.cell, l.cell)) continue;

                best = d;
                picker = u;
            }

            if (picker == null && urgentFood && !released)
            {
                foreach (var u in _reg.AliveUnits())
                {
                    if (u.IsEnemy || !u.CanWork || u.mobilized) continue;
                    if (u.state != UnitState.Assigned && u.state != UnitState.Working) continue;
                    if (u.hasAttentionOrder) continue;

                    int d = MapRules.Distance(u.cell, l.cell);
                    if (d >= best) continue;
                    if (!Pathfinder.CanReach(_reg, u, u.cell, l.cell)) continue;

                    best = d;
                    picker = u;
                }

                if (picker != null)
                {
                    if (!ReleaseForFood(picker)) picker = null;
                    else released = true;
                }
            }

            if (picker == null) return;
            if (!Pathfinder.CanReach(_reg, picker, picker.cell, l.cell)) return;

            picker.seekLoot = true;
            picker.lootTargetId = l.id;
            picker.lootTargetCell = l.cell;
        }

        /// <summary>
        /// Флаги «Внимание» (ред. 28): ближайший свободный житель бежит на клетку,
        /// по прибытии выполняет ближайшую задачу — подбор лута или ремонт.
        /// </summary>
        private void UpdateAttentionFlags(float dt)
        {
            var flags = _reg.attentionFlags;

            for (int i = flags.Count - 1; i >= 0; i--)
            {
                var f = flags[i];
                if (f == null) { flags.RemoveAt(i); continue; }

                f.age += dt;

                RuntimeUnit u = null;
                if (f.workerId >= 0) _reg.units.TryGetValue(f.workerId, out u);

                if (u == null || u.IsDead || u.IsEnemy || u.IsCombat || u.mobilized)
                {
                    if (u != null) { u.hasAttentionOrder = false; u.attentionFlagId = -1; }
                    f.workerId = -1;
                    u = null;
                }

                if (u == null)
                {
                    u = FindAttentionWorker(f.cell);
                    if (u == null) continue;

                    f.workerId = u.id;
                    u.hasAttentionOrder = true;
                    u.attentionFlagId = f.id;
                    u.attentionCell = f.cell;
                    u.seekLoot = false;
                    u.lootTargetId = -1;
                }

                if (!u.cell.Equals(f.cell)) continue;

                // Бой на клетке флага не отменяет проверку: подождём, пока бой закончится.
                if (u.state == UnitState.Fighting) continue;

                // Прибежал и подобрал лут по дороге — задача уже выполнена.
                if (u.state == UnitState.Hauling || u.carrying)
                {
                    u.hasAttentionOrder = false;
                    u.attentionFlagId = -1;
                    flags.RemoveAt(i);
                    continue;
                }

                if (u.state != UnitState.Free)
                {
                    u.hasAttentionOrder = false;
                    u.attentionFlagId = -1;
                    f.workerId = -1;
                    continue;
                }

                ExecuteAttentionTask(u, f);
                u.hasAttentionOrder = false;
                u.attentionFlagId = -1;
                flags.RemoveAt(i);
            }
        }

        private RuntimeUnit FindAttentionWorker(GridPos cell)
        {
            RuntimeUnit best = null;
            int bestD = int.MaxValue;

            foreach (var u in _reg.AliveUnits())
            {
                if (u == null || u.IsEnemy || u.IsDead || u.IsCombat) continue;
                if (!u.CanWork || u.mobilized || u.fleeing) continue;
                if (u.state != UnitState.Free || u.carrying) continue;
                if (u.hasAttentionOrder) continue;

                int d = MapRules.Distance(u.cell, cell);
                if (d >= bestD) continue;
                if (!Pathfinder.CanReach(_reg, u, u.cell, cell)) continue;

                bestD = d;
                best = u;
            }

            return best;
        }

        private bool ExecuteAttentionTask(RuntimeUnit u, AttentionFlag f)
        {
            // Ближайшая задача от клетки флага: лут или ремонт повреждённого здания.
            LootEntity bestLoot = null;
            int bestLootD = int.MaxValue;

            for (int i = 0; i < _reg.loots.Count; i++)
            {
                var l = _reg.loots[i];
                if (l == null || l.picked || l.lifetime < 0f) continue;

                int d = MapRules.Distance(f.cell, l.cell);
                if (d >= bestLootD) continue;

                bestLootD = d;
                bestLoot = l;
            }

            RuntimeBuilding bestRepair = null;
            int bestRepairD = int.MaxValue;

            foreach (var b in _reg.AliveBuildings())
            {
                if (b == null || b.cfg == null) continue;
                if (b.hp >= b.maxHp || b.workerId >= 0) continue;
                if (b.cfg.attackRequiresWorker) continue;

                int d = MapRules.Distance(f.cell, b.cell);
                if (d >= bestRepairD) continue;

                bestRepairD = d;
                bestRepair = b;
            }

            if (bestLoot != null && (bestRepair == null || bestLootD <= bestRepairD))
            {
                u.seekLoot = true;
                u.lootTargetId = bestLoot.id;
                u.lootTargetCell = bestLoot.cell;
                return true;
            }

            if (bestRepair != null && _buildings.TryRepairWith(bestRepair.id, u.id, out _))
                return true;

            return false;
        }

        /// <summary>
        /// Куда нести ресурс. Сначала общий пул ратуши (до EconomyConfig.poolCapacity),
        /// затем профильный склад. Точка выгрузки выбирается только среди достижимых
        /// для этого работника: если ратуша отрезана горами или постройками, ресурс
        /// пойдёт на склад или на своё добывающее здание, а не встанет намертво.
        /// Возвращает (-1, -1), если достижимого приёмника нет вовсе.
        /// </summary>
        public GridPos FindReceiver(RuntimeUnit unit, ResourceId r, GridPos from)
        {
            var th = _reg.TownHall;
            bool hallAlive = th != null && th.IsAlive;
            bool hallReachable = hallAlive && Pathfinder.CanReach(_reg, unit, from, th.cell);

            if (hallAlive)
            {
                bool poolRoom = r == ResourceId.Gold || PoolHasRoom == null || PoolHasRoom(r);

                if (poolRoom && hallReachable)
                    return th.cell;
            }

            RuntimeBuilding bestB = null;

            if (r != ResourceId.Gold)
            {
                // Сначала настоящий склад (категория Storage), затем прочие хранилища:
                // каменоломня тоже умеет хранить камень, но приоритет у склада камней.
                bestB = NearestStore(unit, r, from, true);
                if (bestB == null) bestB = NearestStore(unit, r, from, false);
            }

            if (bestB != null) return bestB.cell;

            // Склада нет или он недостижим, но к ратуше путь есть — несём в ратушу.
            if (hallReachable) return th.cell;

            return new GridPos(-1, -1);
        }

        /// <summary>
        /// Ближайший склад ресурса, до которого этот работник реально дойдёт.
        /// onlyStorageCategory — рассматривать только здания категории Storage
        /// (настоящие склады), иначе — любое здание с CanStore.
        /// </summary>
        private RuntimeBuilding NearestStore(RuntimeUnit unit, ResourceId r, GridPos from, bool onlyStorageCategory)
        {
            RuntimeBuilding best = null;
            int bestD = int.MaxValue;

            foreach (var b in _reg.AliveBuildings())
            {
                if (!b.CanStore(r)) continue;
                if (onlyStorageCategory && b.cfg.category != BuildingCategory.Storage) continue;

                // Доступность для этого работника, а не «вообще»: своё добывающее здание
                // в горах достижимо только для своего рабочего.
                int d = Pathfinder.UnitDistance(_reg, unit, from, b.cell);
                if (d < 0) continue; // недостижимый склад не рассматриваем
                if (d < bestD) { bestD = d; best = b; }
            }

            return best;
        }

        /// <summary>Голодный съедает единицу еды-лута с земли: голод = 0, в склад ничего не идёт.</summary>
        private bool TryEatLootOnSpot(LootEntity l)
        {
            RuntimeUnit eater = null;
            int best = int.MaxValue;

            foreach (var u in _reg.AliveUnits())
            {
                if (u.IsEnemy || !u.CanWork || u.mobilized) continue;
                if (u.state != UnitState.Free) continue;
                if (u.hunger < Math.Max(1, _eco.hungerEatLootFromLevel)) continue;
                // Ред. 27, п. 4: съесть еду можно, только стоя на её клетке.
                if (u.cell.x != l.cell.x || u.cell.y != l.cell.y) continue;

                int d = MapRules.Distance(u.cell, l.cell);
                if (d >= best) continue;

                best = d;
                eater = u;
            }

            if (eater == null) return false;

            eater.hunger = 0;
            eater.seekLoot = false;
            eater.lootTargetId = -1;
            l.amount -= 1;
            return true;
        }

        /// <summary>Риск голода: еды меньше, чем нужно на ближайшее содержание.</summary>
        private bool IsFoodRisk()
        {
            int need = 0;

            foreach (var u in _reg.AliveUnits())
            {
                if (u.IsEnemy || u.cfg == null) continue;
                need += Math.Max(0, u.cfg.upkeepFood);
            }

            if (need <= 0) return false;

            int have = Available != null ? Available(ResourceId.Food) : 0;
            return have < need;
        }

        /// <summary>Снять работника с места ради еды: только не в бою и без груза.</summary>
        private bool ReleaseForFood(RuntimeUnit u)
        {
            if (u == null || u.homeBuildingId < 0) return false;
            if (u.state != UnitState.Assigned && u.state != UnitState.Working) return false;

            if (!_reg.buildings.TryGetValue(u.homeBuildingId, out var b) || b == null || !b.IsAlive) return false;
            if (b.workerId != u.id) return false;

            return _buildings.TryStop(b.id, out _);
        }

        private void EnemyBehaviour(float dt)
        {
            var th = _reg.TownHall;

            foreach (var e in new System.Collections.Generic.List<RuntimeUnit>(_reg.AliveUnits()))
            {
                if (!e.IsEnemy || e.IsDead) continue;
                if (e.state == UnitState.Fighting) continue; // бой с юнитами ведёт CombatSystem
                if (e.cfg == null) continue;

                _hasBlocked = false;

                // 0) Ред. 45: враг с коровой идёт к воротам и уходит с ней с карты.
                if (e.cowCarrying)
                {
                    CarryCowToGate(e, StepReady(e, dt));
                    continue;
                }

                // Скорость врага подчиняется тому же правилу, что и у жителей:
                // один шаг за накопленные cfg.moveSpeed «клеток в секунду».
                // Раньше враг шагал каждый тик (10 Гц) и обгонял жителя в 5–10 раз.
                bool canStep = StepReady(e, dt);

                // 1) Ред. 45: приоритет врага — украсть корову. Корова в поле зрения:
                // идём к ней и хватаем. Нет коровы — остальной маршрут без изменений.
                if (TryStealCow(e, canStep)) continue;

                // 1а) Ратуша рядом — бьём.
                if (th != null && th.IsAlive && MapRules.Distance(e.cell, th.cell) <= 1)
                {
                    AttackBuilding(e, th, dt);
                    continue;
                }

                // 2) Дорожный маршрут (GDD §14.1): шаг по дороге к точке схождения.
                if (TryRoadStep(e, out var roadStep))
                {
                    if (canStep) _reg.MoveUnit(e, roadStep);
                    continue;
                }

                // 3) Обход в пределах wallDetourMaxTiles (инвариант 22).
                if (TryDetourStep(e, out var detour))
                {
                    if (canStep) _reg.MoveUnit(e, detour);
                    continue;
                }

                // 4) Обхода нет — ломаем здание, которое держит проход.
                var routeBlocker = BlockerOnRoute(e);
                if (routeBlocker != null)
                {
                    if (MapRules.Distance(e.cell, routeBlocker.cell) <= 1)
                    {
                        AttackBuilding(e, routeBlocker, dt);
                        continue;
                    }

                    if (Pathfinder.TryNextStep(_reg, e.cell, routeBlocker.cell, true, out var rstep)
                        && Pathfinder.CanEnter(_reg, rstep.x, rstep.y, e)
                        && canStep)
                    {
                        _reg.MoveUnit(e, rstep);
                    }

                    continue;
                }

                // 4б) Лес на пути. Ред. 24: лес непроходим и не рубится — ветка выключена
                // флагом RuleConfig.enemyChopsForest (по умолчанию false). Враг обходит лес,
                // как горы; проход через лес появляется только там, где дорога заранее
                // заменила лес поляной (MapRules.PaveRoads) или лесопилка выработала клетку.
                if (_rules.enemyChopsForest && TryForestOnRoute(e, out var forestOnRoad))
                {
                    if (MapRules.Distance(e.cell, forestOnRoad) <= 1)
                    {
                        ChopForest(e, forestOnRoad, dt);
                        continue;
                    }

                    if (Pathfinder.TryNextStep(_reg, e.cell, forestOnRoad, true, out var wstep)
                        && Pathfinder.CanEnter(_reg, wstep.x, wstep.y, e)
                        && canStep)
                    {
                        _reg.MoveUnit(e, wstep);
                    }

                    continue;
                }

                // 5) Дорог нет вовсе — резервный маршрут по проходимости.
                GridPos goal = th != null && th.IsAlive ? th.cell : _reg.map.ConvergencePoint;

                if (Pathfinder.TryNextStep(_reg, e.cell, goal, true, out var step)
                    && Pathfinder.CanEnter(_reg, step.x, step.y, e)
                    && canStep)
                {
                    _reg.MoveUnit(e, step);
                    continue;
                }

                var blocker = FindBlocker(e, goal);
                if (blocker != null)
                {
                    if (MapRules.Distance(e.cell, blocker.cell) <= 1)
                    {
                        AttackBuilding(e, blocker, dt);
                        continue;
                    }

                    if (Pathfinder.TryNextStep(_reg, e.cell, blocker.cell, true, out var bstep)
                        && Pathfinder.CanEnter(_reg, bstep.x, bstep.y, e)
                        && canStep)
                    {
                        _reg.MoveUnit(e, bstep);
                    }

                    continue;
                }

                // 6) Зданий рядом нет — путь держит лес. Ред. 24: лес не рубим
                // (флаг RuleConfig.enemyChopsForest), враг остаётся на месте.
                if (_rules.enemyChopsForest && FindForestBlocker(e, goal, out var forestCell))
                {
                    if (MapRules.Distance(e.cell, forestCell) <= 1)
                    {
                        ChopForest(e, forestCell, dt);
                        continue;
                    }

                    if (Pathfinder.TryNextStep(_reg, e.cell, forestCell, true, out var fstep)
                        && Pathfinder.CanEnter(_reg, fstep.x, fstep.y, e)
                        && canStep)
                    {
                        _reg.MoveUnit(e, fstep);
                    }
                }
            }
        }

        // ------------------------------------------------------------ коровы (ред. 45)

        /// <summary>Ближайшая корова в поле зрения врага; null — коров рядом нет.</summary>
        private CowEntity NearestCowInSight(RuntimeUnit e)
        {
            var cows = _reg.cows;
            if (cows == null || cows.Count == 0) return null;

            int sight = Math.Max(1, e.cfg != null ? e.cfg.visionRange : 3);
            CowEntity best = null;
            int bestD = int.MaxValue;

            for (int i = 0; i < cows.Count; i++)
            {
                var cow = cows[i];
                if (cow == null) continue;

                int d = MapRules.Distance(e.cell, cow.cell);
                if (d > sight || d >= bestD) continue;

                bestD = d;
                best = cow;
            }

            return best;
        }

        /// <summary>
        /// Приоритет врага (ред. 45): украсть корову. Корова в поле зрения — враг идёт к ней,
        /// а встав рядом (или на её клетку), хватает: корова исчезает, пища −5, враг
        /// переходит в «переноску». Коровы нет — враг идёт дальше своим маршрутом.
        /// </summary>
        private bool TryStealCow(RuntimeUnit e, bool canStep)
        {
            var cow = NearestCowInSight(e);
            if (cow == null) return false;

            int d = MapRules.Distance(e.cell, cow.cell);

            if (d <= 1)
            {
                if (OnCowGrab == null || !OnCowGrab(e, cow)) return false;
                SetUnitState(e, UnitState.Hauling);   // «переноска»
                return true;
            }

            if (canStep && Pathfinder.TryNextStep(_reg, e.cell, cow.cell, true, out var step)
                && Pathfinder.CanEnter(_reg, step.x, step.y, e))
            {
                _reg.MoveUnit(e, step);
                return true;
            }

            return false;
        }

        /// <summary>Враг с коровой: шаг к воротам; дошёл — уходит с карты вместе с коровой.</summary>
        private void CarryCowToGate(RuntimeUnit e, bool canStep)
        {
            // Встал к воротам — ушёл с карты. В саму клетку периметра не заходим: она
            // непроходима по правилам карты, поэтому «у ворот» — это соседняя клетка.
            // Вид юнита убирается тем же событием, что и при смерти.
            if (MapRules.Distance(e.cell, e.cowExitCell) <= 1)
            {
                _reg.RemoveUnit(e);
                _bus.PublishUnitDied(e.id, e.cell);
                return;
            }

            if (canStep && Pathfinder.TryNextStep(_reg, e.cell, e.cowExitCell, true, out var step)
                && Pathfinder.CanEnter(_reg, step.x, step.y, e))
            {
                _reg.MoveUnit(e, step);
            }
        }

        /// <summary>
        /// Копилка шага: враг делает один шаг за столько тиков, сколько нужно,
        /// чтобы набрать cfg.moveSpeed. Без этого враги шли со скоростью тика.
        /// </summary>
        private static bool StepReady(RuntimeUnit u, float dt)
        {
            if (u.cfg == null) return false;

            float speed = System.Math.Max(0.1f, u.cfg.moveSpeed);
            u.moveTimer += dt * speed;

            if (u.moveTimer < 1f) return false;

            u.moveTimer = 0f;
            return true;
        }

        // ---------------------------------------------------------- дорожный маршрут

        /// <summary>Поле расстояний по дорогам от точки схождения. -1 — дороги нет.</summary>
        private int[] _roadDist;
        private int _roadW, _roadH;
        private bool _roadDirty = true;

        private int[] _detourDist;
        private int[] _detourPrev;
        private readonly System.Collections.Generic.Queue<int> _detourQ =
            new System.Collections.Generic.Queue<int>();

        private GridPos _blocked;
        private bool _hasBlocked;

        private void RebuildRoadField()
        {
            var map = _reg.map;
            if (map == null || map.roadMap == null) { _roadDist = null; return; }

            int sx = map.sizeX, sy = map.sizeY;
            int total = sx * sy;

            if (_roadDist == null || _roadW != sx || _roadH != sy)
            {
                _roadDist = new int[total];
                _roadW = sx;
                _roadH = sy;
            }

            for (int i = 0; i < total; i++) _roadDist[i] = -1;

            var start = map.ConvergencePoint;
            if (!map.InBounds(start.x, start.y)) { _roadDirty = false; return; }

            int s = Grid.Index(start.x, start.y, sx);
            _roadDist[s] = 0;

            var q = new System.Collections.Generic.Queue<int>();
            q.Enqueue(s);

            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                int cx = Grid.ToX(cur, sx), cy = Grid.ToY(cur, sx);

                for (int i = 0; i < Grid.Neighbours4.Length; i++)
                {
                    int nx = cx + Grid.Neighbours4[i].x;
                    int ny = cy + Grid.Neighbours4[i].y;
                    if (nx < 0 || ny < 0 || nx >= sx || ny >= sy) continue;

                    int ni = Grid.Index(nx, ny, sx);
                    if (_roadDist[ni] >= 0) continue;
                    if (!map.roadMap.isRoad[nx, ny]) continue;

                    _roadDist[ni] = _roadDist[cur] + 1;
                    q.Enqueue(ni);
                }
            }

            _roadDirty = false;
        }

        private bool TryRoadStep(RuntimeUnit e, out GridPos step)
        {
            step = e.cell;

            var map = _reg.map;
            if (map == null) return false;

            if (_roadDirty) RebuildRoadField();
            if (_roadDist == null) return false;

            int sx = map.sizeX;
            int cur = Grid.Index(e.cell.x, e.cell.y, sx);
            if (cur < 0 || cur >= _roadDist.Length) return false;

            int d = _roadDist[cur];
            if (d <= 0) return false;

            for (int i = 0; i < Grid.Neighbours4.Length; i++)
            {
                int nx = e.cell.x + Grid.Neighbours4[i].x;
                int ny = e.cell.y + Grid.Neighbours4[i].y;
                if (!map.InBounds(nx, ny)) continue;

                int ni = Grid.Index(nx, ny, sx);
                if (_roadDist[ni] != d - 1) continue;

                if (Pathfinder.CanEnter(_reg, nx, ny, e))
                {
                    step = new GridPos(nx, ny);
                    return true;
                }

                // Дорога перекрыта: запоминаем клетку — по ней ищем здание-виновник.
                _blocked = new GridPos(nx, ny);
                _hasBlocked = true;
            }

            return false;
        }

        /// <summary>Обход в пределах wallDetourMaxTiles (GDD §14.4, инвариант 22).</summary>
        private bool TryDetourStep(RuntimeUnit e, out GridPos step)
        {
            step = e.cell;

            var map = _reg.map;
            if (map == null) return false;
            if (_roadDirty) RebuildRoadField();

            int sx = map.sizeX, sy = map.sizeY;
            int total = sx * sy;

            if (_detourDist == null || _detourDist.Length != total)
            {
                _detourDist = new int[total];
                _detourPrev = new int[total];
            }

            for (int i = 0; i < total; i++) { _detourDist[i] = -1; _detourPrev[i] = -1; }

            int maxDepth = Math.Max(1, _rules.wallDetourMaxTiles);
            int start = Grid.Index(e.cell.x, e.cell.y, sx);
            int startDist = _roadDist != null ? _roadDist[start] : -1;

            _detourDist[start] = 0;
            _detourQ.Clear();
            _detourQ.Enqueue(start);

            int target = -1;

            while (_detourQ.Count > 0 && target < 0)
            {
                int cur = _detourQ.Dequeue();
                int cd = _detourDist[cur];
                if (cd >= maxDepth) continue;

                int cx = Grid.ToX(cur, sx), cy = Grid.ToY(cur, sx);

                for (int i = 0; i < Grid.Neighbours4.Length; i++)
                {
                    int nx = cx + Grid.Neighbours4[i].x;
                    int ny = cy + Grid.Neighbours4[i].y;
                    if (!map.InBounds(nx, ny)) continue;

                    int ni = Grid.Index(nx, ny, sx);
                    if (_detourDist[ni] >= 0) continue;
                    if (!Pathfinder.CanEnter(_reg, nx, ny, e)) continue;

                    _detourDist[ni] = cd + 1;
                    _detourPrev[ni] = cur;

                    bool onRoute = _roadDist != null && _roadDist[ni] >= 0
                                   && (startDist < 0 || _roadDist[ni] < startDist);

                    if (onRoute) { target = ni; break; }

                    _detourQ.Enqueue(ni);
                }
            }

            if (target < 0) return false;

            int walk = target;
            int guard = 0;
            while (_detourPrev[walk] != start)
            {
                walk = _detourPrev[walk];
                if (walk < 0 || ++guard > maxDepth) return false;
            }

            step = new GridPos(Grid.ToX(walk, sx), Grid.ToY(walk, sx));
            return true;
        }

        /// <summary>Здание, занимающее следующую клетку дорожного маршрута.</summary>
        private RuntimeBuilding BlockerOnRoute(RuntimeUnit e)
        {
            var map = _reg.map;
            if (map == null) return null;

            // Сначала — клетка, в которую враг не смог шагнуть по дороге.
            if (_hasBlocked && map.InBounds(_blocked.x, _blocked.y))
            {
                var bt = map.Get(_blocked.x, _blocked.y);
                if (bt.buildingId >= 0
                    && _reg.buildings.TryGetValue(bt.buildingId, out var bb)
                    && bb.IsAlive)
                {
                    return bb;
                }
            }

            if (_roadDist == null) return null;

            int sx = map.sizeX;
            int cur = Grid.Index(e.cell.x, e.cell.y, sx);
            if (cur < 0 || cur >= _roadDist.Length) return null;
            if (_roadDist[cur] <= 0) return null;

            for (int i = 0; i < Grid.Neighbours4.Length; i++)
            {
                int nx = e.cell.x + Grid.Neighbours4[i].x;
                int ny = e.cell.y + Grid.Neighbours4[i].y;
                if (!map.InBounds(nx, ny)) continue;

                int ni = Grid.Index(nx, ny, sx);
                if (_roadDist[ni] != _roadDist[cur] - 1) continue;

                var tile = map.Get(nx, ny);
                if (tile.buildingId >= 0
                    && _reg.buildings.TryGetValue(tile.buildingId, out var b)
                    && b.IsAlive)
                {
                    return b;
                }
            }

            return null;
        }

        private void AttackBuilding(RuntimeUnit e, RuntimeBuilding b, float dt)
        {
            // Ред. 47: удар только вплотную. Дистанцию проверяют все вызывающие выше
            // (MapRules.Distance <= 1), но проверка держится и здесь: урон по зданию
            // уходит в очередь без дистанции (GameLoop.DrainDamageQueue), и «выстрел
            // через карту» из-за новой ветви ИИ больше не случится.
            if (e == null || b == null || MapRules.Distance(e.cell, b.cell) > 1) return;

            e.attackTimer -= dt;
            if (e.attackTimer > 0f) return;

            e.attackTimer = Math.Max(0.05f, e.cfg.attackCooldown);

            _reg.buildingDamageQueue.Add(new DamageTicket
            {
                buildingId = b.id,
                amount = Math.Max(1, e.cfg.attackDamage)
            });
        }

        /// <summary>
        /// Лес, перекрывающий врагу дорогу: его можно срубить (в отличие от горы).
        /// Сначала — клетка, в которую враг не смог шагнуть по дороге, затем — лес
        /// среди соседей по маршруту.
        /// </summary>
        private bool TryForestOnRoute(RuntimeUnit e, out GridPos cell)
        {
            cell = e.cell;
            var map = _reg.map;
            if (map == null) return false;

            if (_hasBlocked && map.InBounds(_blocked.x, _blocked.y) && IsForestTile(map, _blocked.x, _blocked.y))
            {
                cell = _blocked;
                return true;
            }

            if (_roadDist == null) return false;

            int sx = map.sizeX;
            int cur = Grid.Index(e.cell.x, e.cell.y, sx);
            if (cur < 0 || cur >= _roadDist.Length) return false;
            if (_roadDist[cur] <= 0) return false;

            for (int i = 0; i < Grid.Neighbours4.Length; i++)
            {
                int nx = e.cell.x + Grid.Neighbours4[i].x;
                int ny = e.cell.y + Grid.Neighbours4[i].y;
                if (!map.InBounds(nx, ny)) continue;
                if (_roadDist[Grid.Index(nx, ny, sx)] != _roadDist[cur] - 1) continue;
                if (!IsForestTile(map, nx, ny)) continue;

                cell = new GridPos(nx, ny);
                return true;
            }

            return false;
        }

        /// <summary>Клетка — ещё не срубленный лес (не вырубка и с запасом дерева).</summary>
        private static bool IsForestTile(MapState map, int x, int y)
        {
            if (map == null || !map.InBounds(x, y)) return false;

            var tile = map.Get(x, y);
            if (tile.depleted || tile.stock <= 0) return false;

            var biome = map.biomeDefs != null && tile.biome >= 0 && tile.biome < map.biomeDefs.Length
                ? map.biomeDefs[tile.biome] : null;
            return MapRules.IsForest(biome);
        }

        /// <summary>
        /// Враг рубит лес, который держит проход: удар копится, как у лесопилки, дерево
        /// снимается по одному, последняя единица запаса превращает клетку в вырубку —
        /// и путь открывается. Горам это не грозит: у них нет лесного ресурса.
        /// </summary>
        private void ChopForest(RuntimeUnit e, GridPos cell, float dt)
        {
            var map = _reg.map;
            if (map == null || !map.InBounds(cell.x, cell.y)) return;
            if (!IsForestTile(map, cell.x, cell.y)) return;

            var tile = map.Get(cell);
            var biome = map.biomeDefs != null && tile.biome >= 0 && tile.biome < map.biomeDefs.Length
                ? map.biomeDefs[tile.biome] : null;
            if (biome == null) return;

            e.attackTimer -= dt;
            if (e.attackTimer > 0f) return;

            e.attackTimer = Math.Max(0.05f, e.cfg.attackCooldown);

            tile.accumulatedDamage += Math.Max(1, e.cfg.attackDamage);
            if (tile.accumulatedDamage <= Math.Max(1, biome.resourceWeight)) return;

            tile.accumulatedDamage = 0;
            tile.stock -= 1;

            if (tile.stock <= 0)
            {
                tile.stock = 0;
                tile.depleted = true;
                MapRules.DepleteToClearing(map, cell.x, cell.y);
            }

            _bus.PublishTileChanged(cell.x, cell.y);
        }

        /// <summary>Ближайший лес, перекрывающий путь (радиус — wallDetourMaxTiles).</summary>
        private bool FindForestBlocker(RuntimeUnit e, GridPos goal, out GridPos cell)
        {
            cell = e.cell;

            var map = _reg.map;
            if (map == null) return false;

            int radius = Math.Max(1, _rules.wallDetourMaxTiles);
            int bestScore = int.MaxValue;
            bool found = false;

            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dy = -radius; dy <= radius; dy++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) > radius) continue;

                    int x = e.cell.x + dx, y = e.cell.y + dy;
                    if (!IsForestTile(map, x, y)) continue;

                    int d = MapRules.Distance(e.cell, new GridPos(x, y));
                    int score = d * 4 + MapRules.Distance(new GridPos(x, y), goal);
                    if (score >= bestScore) continue;

                    bestScore = score;
                    cell = new GridPos(x, y);
                    found = true;
                }
            }

            return found;
        }

        /// <summary>Ближайшее здание, перекрывающее путь (радиус — wallDetourMaxTiles).</summary>
        private RuntimeBuilding FindBlocker(RuntimeUnit e, GridPos goal)
        {
            int radius = Math.Max(1, _rules.wallDetourMaxTiles);
            RuntimeBuilding best = null;
            int bestScore = int.MaxValue;

            foreach (var b in _reg.AliveBuildings())
            {
                if (!b.IsAlive) continue;
                int d = MapRules.Distance(e.cell, b.cell);
                if (d > radius) continue;

                int score = d * 4 + MapRules.Distance(b.cell, goal);
                if (score < bestScore) { bestScore = score; best = b; }
            }

            return best;
        }

        private void SetUnitState(RuntimeUnit u, UnitState next)
        {
            if (u.state == next) return;

            var from = u.state;
            u.state = next;
            _bus.PublishUnitStateChanged(u.id, from, next);
        }
    }
}
