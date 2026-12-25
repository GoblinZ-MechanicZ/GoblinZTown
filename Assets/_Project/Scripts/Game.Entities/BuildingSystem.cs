using System;
using System.Collections.Generic;
using Game.Config;
using Game.Contracts;

namespace Game.Entities
{
    public sealed class BuildingSystem
    {
        private readonly EntityRegistry _reg;
        private readonly IEventBus _bus;

        public Func<ResourceId, int> Available;
        public Func<ResourceId, int, bool> Spend;
        public Action<RuntimeBuilding> OnCycleCompleted;
        public Func<ProfessionId, GridPos, int> RequestWorker;
        public Action<int> ReleaseWorker;

        /// <summary>Ресурс, собранный с клетки при постройке (BuildingConfig.harvestOnBuild), — в хранилище.</summary>
        public Action<ResourceId, int> OnHarvestOnBuild;

        /// <summary>Возврат ресурсов в казну: снос здания и остатки его склада.</summary>
        public Action<ResourceId, int> Refund;

        /// <summary>id юнита, израсходованного на производство (казарма). Читает Bootstrap.</summary>
        public int ConsumedWorkerId = -1;

        /// <summary>Множитель добычи из руин (RuleConfig.ruinYieldMax).</summary>
        public float PatrolRuinYield = 1f;

        /// <summary>Задержка появления лута, секунды (RuleConfig.lootAppearDelay).</summary>
        public float LootAppearDelay = 3f;

        /// <summary>Ред. 43: гибель юнита вместе со зданием (дозорный в разрушенной башне).
        /// Назначается Bootstrap → CombatSystem.DamageUnit(u, 9999).</summary>
        public Action<RuntimeUnit> KillUnit;

        public BuildingSystem(EntityRegistry reg, IEventBus bus)
        {
            _reg = reg;
            _bus = bus;
        }

        /// <summary>Радиус поиска свободной клетки, куда встаёт вытесненный постройкой юнит.</summary>
        private const int EvictRadius = 6;

        private readonly List<RuntimeUnit> _evictTemp = new List<RuntimeUnit>();

        private int Avail(ResourceId r) => Available != null ? Available(r) : 0;

        public BuildingPlacementResult TryPlace(BuildingConfig cfg, GridPos cell)
        {
            if (cfg == null) return BuildingPlacementResult.Fail("Не выбрано здание");

            var check = BuildingPlacement.CanPlace(_reg, cfg, cell.x, cell.y, Avail);
            if (!check.ok) return check;

            // Списываем ВСЮ стоимость, а не только первый пункт.
            if (cfg.buildCost != null && cfg.buildCost.Count > 0)
            {
                if (Spend == null)
                    return BuildingPlacementResult.Fail("Не назначен обработчик списания ресурсов");

                for (int i = 0; i < cfg.buildCost.Count; i++)
                {
                    var c = cfg.buildCost[i];
                    if (!Spend(c.resource, c.amount))
                        return BuildingPlacementResult.Fail($"Не хватает {c.resource}");
                }
            }

            var b = BuildingPlacement.Instantiate(_reg, cfg, cell, out var harvestedResource, out var harvestedAmount);

            // Ред. 34: дружественный юнит на клетке не мешает строить — уходит на ближайшую
            // свободную клетку. Клетку уже заняло здание, поэтому ищем свободную среди соседних.
            EvacuateFriendlyUnits(b.cell);

            if (harvestedAmount > 0 && OnHarvestOnBuild != null)
                OnHarvestOnBuild(harvestedResource, harvestedAmount);

            _bus.PublishBuildingPlaced(b.id, b.cell);
            _bus.PublishTileChanged(b.cell.x, b.cell.y);

            // Автозапуск только у зданий без работника: ратуша, стена, хранилище.
            if (!b.cfg.hasWorkerProfession) TryStart(b.id, out _);

            return BuildingPlacementResult.Success();
        }

        /// <summary>
        /// Ред. 34: дружественный юнит на клетке постройки не мешает строить — он уходит
        /// на ближайшую свободную клетку. Своих юнитов на клетке может стоять несколько
        /// (проход сквозь друг друга, ред. 27), поэтому список собираем заранее и расходимся
        /// по одной свободной клетке каждый. Врагов не трогаем — их CanPlace не пропускает.
        /// </summary>
        private void EvacuateFriendlyUnits(GridPos cell)
        {
            _evictTemp.Clear();

            foreach (var pair in _reg.units)
            {
                var u = pair.Value;
                if (u == null || u.IsDead || u.IsEnemy) continue;
                if (u.cell.x != cell.x || u.cell.y != cell.y) continue;
                _evictTemp.Add(u);
            }

            if (_evictTemp.Count == 0) return;

            for (int i = 0; i < _evictTemp.Count; i++)
            {
                var u = _evictTemp[i];
                if (u == null || u.IsDead) continue;
                if (u.cell.x != cell.x || u.cell.y != cell.y) continue;

                // Свободной клетки рядом нет — юнит остаётся (в дружественном здании он
                // не мешает: вход в свои здания разрешён с ред. 27).
                if (!Pathfinder.TryFindFreeCell(_reg, cell, EvictRadius, out var free)) continue;

                _reg.MoveUnit(u, free);
            }

            _evictTemp.Clear();
        }

        public bool TryStart(int buildingId, out string reason)
        {
            reason = null;

            if (!_reg.buildings.TryGetValue(buildingId, out var b) || !b.IsAlive)
            {
                reason = "Здание не существует";
                return false;
            }

            if (b.state == BuildingState.InProgress) { reason = "Уже работает"; return false; }
            if (b.hp < b.maxHp) { reason = "Сначала отремонтируйте здание"; return false; }
            if (b.workerId >= 0) { reason = "Работник уже назначен"; return false; }

            if (b.cfg.isWall || b.cfg.attackRequiresWorker)
                return TryStartTowerOrWall(b, out reason);

            if (b.cfg.productionMode == ProductionMode.None)
            {
                reason = "Здание без производства";
                return false;
            }

            if (!b.cfg.hasWorkerProfession)
            {
                reason = "Зданию не нужен работник";
                return false;
            }

            int worker = RequestWorker != null ? RequestWorker(b.cfg.workerProfession, b.cell) : -1;
            if (worker < 0) { reason = "Нет свободного жителя нужной профессии"; return false; }

            AssignWorker(b, worker);
            SetState(b, BuildingState.InProgress);
            return true;
        }

        /// <summary>
        /// Остановка вручную (GDD §8.2, §17). Три случая: идёт ремонт — освобождаем
        /// ремонтника, здание остаётся повреждённым; башня — снимаем дозорного, огонь
        /// гаснет; производство — работник свободен, прогресс сохраняется по §8.3.
        /// </summary>
        public bool TryStop(int buildingId, out string reason)
        {
            reason = null;

            if (!_reg.buildings.TryGetValue(buildingId, out var b) || !b.IsAlive)
            {
                reason = "Здание не существует";
                return false;
            }

            if (b.cfg.isWall) { reason = "У стены нет работника"; return false; }

            // Ремонт: работник занят восстановлением прочности.
            if (b.state != BuildingState.InProgress && b.hp < b.maxHp && b.workerId >= 0)
            {
                b.repairTarget = 0;
                ReleaseOccupant(b, true);
                _bus.PublishTileChanged(b.cell.x, b.cell.y);
                return true;
            }

            if (b.workerId < 0) { reason = "На здании нет работника"; return false; }

            // Башня: снятый дозорный снова воин (GDD §9.2, §13.4).
            if (b.cfg.attackRequiresWorker)
            {
                ReleaseOccupant(b, true);
                SetState(b, BuildingState.Idle);
                return true;
            }

            if (b.state != BuildingState.InProgress) { reason = "Здание не работает"; return false; }

            ReleaseOccupant(b, true);
            SetState(b, BuildingState.Idle);
            return true;
        }

        private bool TryStartTowerOrWall(RuntimeBuilding b, out string reason)
        {
            reason = null;

            if (b.cfg.isWall)
            {
                // §8.6: стена не требует работника, поэтому InProgress ей недоступен —
                // иначе нарушается инвариант 3 (§22). Стена просто стоит.
                SetState(b, BuildingState.Idle);
                b.progress = 0f;
                return true;
            }

            if (!b.cfg.hasWorkerProfession)
            {
                reason = "Башне нужен дозорный";
                return false;
            }

            int worker = RequestWorker != null ? RequestWorker(b.cfg.workerProfession, b.cell) : -1;
            if (worker < 0) { reason = "Нет свободного дозорного"; return false; }

            AssignWorker(b, worker);
            if (_reg.units.TryGetValue(worker, out var u)) u.hasTaskTile = false;

            // Ред. 43: башня остаётся Idle, пока дозорный идёт к ней; в InProgress её
            // переводит Tick, когда дозорный встал на клетку башни. Стрелять раньше она
            // всё равно не может — выстрел требует дозорного на клетке (TickTowers).
            return true;
        }

        private void AssignWorker(RuntimeBuilding b, int workerId)
        {
            b.workerId = workerId;

            if (!_reg.units.TryGetValue(workerId, out var unit)) return;

            // GDD §9.2: дозорный — это воин на посту башни, отдельной профессии не требуется.
            if (b.cfg.hasWorkerProfession && b.cfg.workerProfession == ProfessionId.Watchman
                && unit.profession != ProfessionId.Watchman)
            {
                unit.profession = ProfessionId.Watchman;
                var wcfg = _reg.ProfessionOf(ProfessionId.Watchman);
                if (wcfg != null) unit.cfg = wcfg;
            }

            unit.homeBuildingId = b.id;
            unit.hasTaskTile = false;
            unit.carrying = false;
            unit.hasPatrol = false;                 // иначе патрульный не пойдёт к зданию
            unit.seekLoot = false;
            unit.lootTargetId = -1;
            ReleaseAttentionFlag(unit);
            SetUnitState(unit, UnitState.Assigned);
        }

        /// <summary>
        /// Ред. 40: назначение работника в здание имеет наивысший приоритет — флаг
        /// «Внимание» с него снимается и освобождается, его возьмёт другой свободный житель.
        /// Раньше сбрасывался только сам приказ, а flag.workerId оставался — флаг «залипал»
        /// на ушедшем в здание жителе.
        /// </summary>
        private void ReleaseAttentionFlag(RuntimeUnit unit)
        {
            if (unit == null) return;

            if (unit.hasAttentionOrder || unit.attentionFlagId >= 0)
            {
                var flags = _reg.attentionFlags;
                for (int i = 0; i < flags.Count; i++)
                {
                    var f = flags[i];
                    if (f != null && f.workerId == unit.id) f.workerId = -1;
                }
            }

            unit.hasAttentionOrder = false;
            unit.attentionFlagId = -1;
        }

        public bool TryRepair(int buildingId, out string reason)
        {
            reason = null;

            if (!_reg.buildings.TryGetValue(buildingId, out var b) || !b.IsAlive)
            {
                reason = "Здание не существует";
                return false;
            }

            if (b.hp >= b.maxHp) { reason = "Прочность полная"; return false; }

            if (b.workerId >= 0)
            {
                reason = b.cfg.attackRequiresWorker
                    ? "Сначала снимите дозорного"
                    : "На здании уже работает житель";
                return false;
            }

            int worker = RequestWorker != null ? RequestWorker(ProfessionId.Resident, b.cell) : -1;
            if (worker < 0) { reason = "Нет свободного жителя"; return false; }

            return BeginRepair(b, worker, out reason);
        }

        /// <summary>
        /// Ремонт конкретным жителем (ред. 28): так флаг «Внимание» поручает
        /// ремонт именно тому, кто пришёл проверять клетку.
        /// </summary>
        public bool TryRepairWith(int buildingId, int workerId, out string reason)
        {
            reason = null;

            if (!_reg.buildings.TryGetValue(buildingId, out var b) || !b.IsAlive)
            {
                reason = "Здание не существует";
                return false;
            }

            if (b.hp >= b.maxHp) { reason = "Прочность полная"; return false; }

            if (b.workerId >= 0)
            {
                reason = b.cfg.attackRequiresWorker
                    ? "Сначала снимите дозорного"
                    : "На здании уже работает житель";
                return false;
            }

            if (!_reg.units.TryGetValue(workerId, out var unit) || unit == null || unit.IsDead
                || unit.IsEnemy || unit.IsCombat || unit.mobilized)
            {
                reason = "Нет свободного жителя";
                return false;
            }

            return BeginRepair(b, workerId, out reason);
        }

        private bool BeginRepair(RuntimeBuilding b, int worker, out string reason)
        {
            reason = null;
            b.workerId = worker;
            b.repairTarget = b.maxHp;

            if (_reg.units.TryGetValue(worker, out var unit))
            {
                unit.homeBuildingId = b.id;
                unit.hasTaskTile = false;
                unit.seekLoot = false;
                unit.lootTargetId = -1;
                ReleaseAttentionFlag(unit);
                SetUnitState(unit, UnitState.Repairing);
            }

            return true;
        }

        public void Tick(float dt)
        {
            foreach (var b in _reg.AliveBuildings())
            {
                if (b.state == BuildingState.Destroyed) continue;

                // Ремонт: работник дошёл — чиним, иначе ждём. Башня сама не чинится:
                // §8.4 требует ручного ремонта, а дозорный занят обороной.
                if (b.hp < b.maxHp && b.workerId >= 0 && b.state != BuildingState.InProgress
                    && !b.cfg.attackRequiresWorker)
                {
                    TickRepair(b, dt);
                    continue;
                }

                if (b.state == BuildingState.InProgress && b.workerId < 0 && !b.cfg.isWall)
                {
                    SetState(b, BuildingState.Idle);
                    continue;
                }

                // Ред. 43: башня встаёт в работу, когда дозорный дошёл до её клетки.
                if (b.cfg.attackRequiresWorker)
                {
                    if (b.state == BuildingState.Idle && b.workerId >= 0
                        && _reg.units.TryGetValue(b.workerId, out var watch) && watch != null && !watch.IsDead
                        && watch.cell.x == b.cell.x && watch.cell.y == b.cell.y)
                    {
                        SetState(b, BuildingState.InProgress);
                    }

                    continue;
                }

                if (b.state != BuildingState.InProgress) continue;
                if (b.cfg.isWall) continue;

                if (!_reg.units.TryGetValue(b.workerId, out var w) || w.IsDead)
                {
                    b.workerId = -1;
                    SetState(b, BuildingState.Idle);
                    continue;
                }

                if (w.state == UnitState.Fighting) continue;
                if (MapRules.Distance(w.cell, b.cell) > 1) continue;
                if (!b.ProducesOnSite) continue;

                bool canProduce = b.hp == b.maxHp && b.productStock < b.cfg.maxStock;
                if (!canProduce) continue;

                SetUnitState(w, UnitState.Working);
                b.progress += dt;

                float cycleTime = Math.Max(0.01f, b.cfg.productionTime);

                // Прогресс обнуляет только сам цикл и только когда стоимость списана.
                if (b.progress >= cycleTime)
                    CompleteTimerCycle(b);
            }
        }

        private void TickRepair(RuntimeBuilding b, float dt)
        {
            if (!_reg.units.TryGetValue(b.workerId, out var w) || w.IsDead)
            {
                b.workerId = -1;
                return;
            }

            if (MapRules.Distance(w.cell, b.cell) > 1) return;

            b.hp += UnityEngine.Mathf.RoundToInt(Math.Max(1, b.cfg.repairSpeed) * dt);
            if (b.hp < b.maxHp) return;

            b.hp = b.maxHp;
            b.repairTarget = 0;
            b.workerId = -1;

            w.homeBuildingId = -1;
            SetUnitState(w, UnitState.Free);
            SetState(b, BuildingState.Idle);
        }

        /// <summary>
        /// Один цикл производства. Возвращает false, если ресурсов на цикл не хватило:
        /// тогда прогресс остаётся на 100 % и попытка повторяется на следующем тике.
        /// </summary>
        private bool CompleteTimerCycle(RuntimeBuilding b)
        {
            if (!HasCycleCost(b)) return false;

            SpendCycleCost(b);
            b.progress = 0f;

            if (b.cfg.ConsumesWorkerEffective)
            {
                ConsumedWorkerId = b.workerId;
                ReleaseOccupant(b, false);
                SetState(b, BuildingState.Idle);
            }
            else if (b.cfg.hasProducedUnit)
            {
                // Юнит выпущен (OnCycleCompleted вызовет спавн). По флагу конфига
                // здание после этого встаёт: работник свободен, нужен новый запуск.
                if (b.cfg.stopAfterProducedUnit)
                {
                    ReleaseOccupant(b, false);
                    SetState(b, BuildingState.Idle);
                }
            }
            else if (b.cfg.hasProducedResource)
            {
                b.productStock = Math.Min(b.cfg.maxStock, b.productStock + 1);
            }

            OnCycleCompleted?.Invoke(b);
            return true;
        }

        private bool HasCycleCost(RuntimeBuilding b)
        {
            if (b.cfg.productionCost == null || b.cfg.productionCost.Count == 0) return true;

            for (int i = 0; i < b.cfg.productionCost.Count; i++)
            {
                var c = b.cfg.productionCost[i];
                if (Avail(c.resource) < c.amount) return false;
            }

            return true;
        }

        private void SpendCycleCost(RuntimeBuilding b)
        {
            if (b.cfg.productionCost == null || b.cfg.productionCost.Count == 0) return;

            for (int i = 0; i < b.cfg.productionCost.Count; i++)
            {
                var c = b.cfg.productionCost[i];
                if (Spend != null) Spend(c.resource, c.amount);
            }
        }

        public void ApplyDamage(RuntimeBuilding b, int dmg)
        {
            if (b == null || !b.IsAlive) return;

            b.hp = Math.Max(0, b.hp - dmg);
            _bus.PublishBuildingDamaged(b.id, b.hp);

            if (b.hp <= 0)
            {
                Destroy(b);
                return;
            }

            if (b.cfg.attackRequiresWorker)
            {
                // Дозорный остаётся на посту, огонь продолжается (§13.4).
                SetState(b, BuildingState.Damaged);
                return;
            }

            ReleaseOccupant(b, true);
            SetState(b, BuildingState.Damaged);
        }

        private void DropLoot(ResourceId r, GridPos cell)
        {
            _reg.loots.Add(new LootEntity
            {
                id = _reg.NewLootId(),
                resource = r,
                amount = 1,
                cell = cell,
                picked = false,
                lifetime = -LootAppearDelay
            });
        }

        public void Destroy(RuntimeBuilding b)
        {
            if (b.state == BuildingState.Destroyed) return;

            // Ред. 43: дозорный в разрушенной башне гибнет вместе с ней, сколько бы
            // хитов у него ни осталось — он внутри и выйти не успевает.
            if (b.cfg.attackRequiresWorker && b.workerId >= 0
                && _reg.units.TryGetValue(b.workerId, out var watch) && watch != null && !watch.IsDead
                && watch.cell.x == b.cell.x && watch.cell.y == b.cell.y)
            {
                KillUnit?.Invoke(watch);
            }

            ReleaseOccupant(b, true);

            SetState(b, BuildingState.Destroyed);
            _reg.map.Get(b.cell).buildingId = -1;
            CreateRuins(b);
            _bus.PublishBuildingDestroyed(b.id, b.cell);
            _bus.PublishTileChanged(b.cell.x, b.cell.y);
        }

        /// <summary>
        /// Снос по приказу игрока (GDD §8.2, §17). Возвращает в казну половину
        /// стоимости постройки и всё, что лежало на складе здания. Руины не
        /// создаются: компенсация уже выдана, лута сноса нет.
        /// </summary>
        public bool Demolish(int buildingId, out string reason, List<ResourceAmount> refund)
        {
            reason = null;
            if (refund != null) refund.Clear();

            if (!_reg.buildings.TryGetValue(buildingId, out var b) || !b.IsAlive)
            {
                reason = "Здание не существует";
                return false;
            }

            if (b.cfg.isTownHall)
            {
                reason = "Ратушу разрушить нельзя";
                return false;
            }

            int stored = b.cfg.hasProducedResource ? b.gatheredBuffer + b.productStock : 0;
            ResourceId storedResource = b.cfg.producedResource;

            // Сначала снимаем здание с карты: иначе возврат «на склад» может
            // положить ресурс обратно в это же здание, и он сгорит вместе с ним.
            ReleaseOccupant(b, true);
            SetState(b, BuildingState.Destroyed);
            _reg.map.Get(b.cell).buildingId = -1;

            // 1. Остатки склада возвращаются целиком: это имущество игрока, не награда.
            Return(storedResource, stored, refund);

            // 2. Половина стоимости постройки, округление вниз.
            if (b.cfg.buildCost != null)
            {
                for (int i = 0; i < b.cfg.buildCost.Count; i++)
                {
                    var cost = b.cfg.buildCost[i];
                    Return(cost.resource, cost.amount / 2, refund);
                }
            }

            _bus.PublishBuildingDestroyed(b.id, b.cell);
            _bus.PublishTileChanged(b.cell.x, b.cell.y);
            return true;
        }

        private void Return(ResourceId resource, int amount, List<ResourceAmount> refund)
        {
            if (amount <= 0) return;

            if (Refund != null) Refund(resource, amount);

            if (refund == null) return;

            for (int i = 0; i < refund.Count; i++)
            {
                if (refund[i].resource != resource) continue;
                refund[i] = new ResourceAmount(resource, refund[i].amount + amount);
                return;
            }

            refund.Add(new ResourceAmount(resource, amount));
        }

        private void CreateRuins(RuntimeBuilding b)
        {
            ResourceId? res = PickCostliest(b.cfg);
            if (!res.HasValue) return;

            int amount = 0;
            for (int i = 0; i < b.cfg.buildCost.Count; i++)
                if (b.cfg.buildCost[i].resource == res.Value) { amount = b.cfg.buildCost[i].amount; break; }

            float maxRoll = amount * Math.Max(0f, PatrolRuinYield);
            int stock = maxRoll > 0f
                ? UnityEngine.Mathf.FloorToInt(UnityEngine.Random.Range(0f, maxRoll))
                : 0;

            var map = _reg.map;
            var tile = map.Get(b.cell);

            tile.accumulatedDamage = 0;
            tile.hasResource = true;      // §8.5/§22.20: ресурс руин — из стоимости здания
            tile.resource = res.Value;
            tile.depleted = stock <= 0;
            map.SetStock(b.cell.x, b.cell.y, stock);

            if (stock > 0)
            {
                int ruinBiome = -1;
                for (int i = 0; i < map.biomeDefs.Length; i++)
                    if (map.biomeDefs[i].isRuin) { ruinBiome = i; break; }

                if (ruinBiome >= 0) map.SetBiome(b.cell.x, b.cell.y, ruinBiome);
            }
            else
            {
                // §23.5: запас 0 — руины сразу становятся поляной.
                int clearing = -1;
                for (int i = 0; i < map.biomeDefs.Length; i++)
                    if (map.biomeDefs[i].isClearing) { clearing = i; break; }

                if (clearing >= 0) map.SetBiome(b.cell.x, b.cell.y, clearing);
            }
        }

        private static ResourceId? PickCostliest(BuildingConfig cfg)
        {
            if (cfg.buildCost == null || cfg.buildCost.Count == 0) return null;

            var best = cfg.buildCost[0];
            for (int i = 1; i < cfg.buildCost.Count; i++)
                if (cfg.buildCost[i].amount > best.amount) best = cfg.buildCost[i];

            return best.resource;
        }

        /// <summary>
        /// Единственный путь освобождения работника здания: конец цикла, ручная
        /// остановка, урон, разрушение и решение ИИ. Груз падает лутом по §10.5.
        /// </summary>
        private void ReleaseOccupant(RuntimeBuilding b, bool dropCargo)
        {
            int wid = b.workerId;
            b.workerId = -1;

            if (wid < 0) return;
            if (!_reg.units.TryGetValue(wid, out var w) || w.IsDead) return;

            if (dropCargo && w.carrying)
            {
                DropLoot(w.carriedResource, w.cell);
                w.carrying = false;
            }

            w.homeBuildingId = -1;
            w.hasTaskTile = false;

            // Снятый с башни дозорный снова воин (GDD §9.2).
            if (w.profession == ProfessionId.Watchman)
            {
                w.profession = ProfessionId.Warrior;
                var wcfg = _reg.ProfessionOf(ProfessionId.Warrior);
                if (wcfg != null) w.cfg = wcfg;
            }

            SetUnitState(w, UnitState.Free);
        }

        /// <summary>ИИ освобождает работника, не трогая FSM здания напрямую (GDD §20).</summary>
        public void ReleaseGatherWorker(RuntimeBuilding b)
        {
            if (b == null) return;

            ReleaseOccupant(b, true);
            SetState(b, BuildingState.Idle);
        }

        public void SetState(RuntimeBuilding b, BuildingState next)
        {
            if (b.state == next) return;

            var from = b.state;
            b.state = next;
            _bus.PublishBuildingStatusChanged(b.id, from, next);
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
