using System;
using System.Collections.Generic;
using Game.Config;
using Game.Contracts;
using Game.Entities;

namespace Game.Combat
{
    public sealed class CombatSystem
    {
        private readonly EntityRegistry _reg;
        private readonly IEventBus _bus;
        private readonly BuildingSystem _buildings;
        private readonly RuleConfig _rules;
        private readonly EconomyConfig _eco;

        public Action<RuntimeUnit> OnUnitKilled;
        public Action<RuntimeBuilding> OnBuildingKilled;

        /// <summary>
        /// Ред. 47: сколько секунд враг терпит бой, в котором так и не нанёс ни одного удара
        /// (цель недостижима, дорогу держат свои юниты, цель убегает быстрее). Потом он
        /// выходит из боя и отдаётся ИИ. Не меньше двух проходов радиуса зрения при его скорости.
        /// </summary>
        private const float EnemyFightGiveUpSeconds = 3f;

        /// <summary>Ред. 47: сколько секунд после такого выхода враг не вступает в бой заново.</summary>
        private const float EnemyFightBanSeconds = 5f;

        /// <summary>Запрос шага к цели: назначается Bootstrap → UnitSystem.MoveTowards.</summary>
        public Action<RuntimeUnit, GridPos> MoveRequest;

        /// <summary>Куда нести добычу: назначается Bootstrap → AiSystem.FindReceiver (с учётом юнита).</summary>
        public Func<RuntimeUnit, ResourceId, GridPos, GridPos> FindReceiver;

        public CombatSystem(EntityRegistry reg, IEventBus bus, BuildingSystem buildings, RuleConfig rules)
        {
            _reg = reg;
            _bus = bus;
            _buildings = buildings;
            _rules = rules;
            _eco = reg.config != null ? reg.config.economyConfig : null;
        }

        public void Tick(float dt)
        {
            TickUnitCombat(dt);
            TickTowers(dt);
            TickGathering(dt);
        }

        private void TickUnitCombat(float dt)
        {
            var units = new List<RuntimeUnit>(_reg.AliveUnits());

            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u.IsDead) continue;
                if (u.cfg == null) continue;

                if (u.damagedTimer > 0f) u.damagedTimer = Math.Max(0f, u.damagedTimer - dt);
                if (u.combatBanTimer > 0f) u.combatBanTimer = Math.Max(0f, u.combatBanTimer - dt);

                // Ред. 27, п. 6: мирный юнит (не боец и не ополченец) при виде врага
                // убегает; в бой вступает только если его ударили и сняли здоровье.
                bool peaceful = !u.IsEnemy && !u.IsCombat && !u.mobilized;
                if (peaceful) UpdatePeacefulFlee(u);
                else u.fleeing = false;

                if (!u.HasAttack) continue;

                bool inPost = u.profession == ProfessionId.Watchman && IsInTower(u);
                // Ред. 41: назначен в башню и ещё не дошёл — идёт на пост, не отвлекаясь.
                bool towerEnRoute = IsTowerPost(u) && !IsInTower(u);

                bool found = FindTarget(u, out var targetUnit, out var targetBuilding);

                // Голодный житель нападает на своих (EconomyConfig.hungerAttackAllies, по умолчанию выкл.).
                bool hungryFrenzy = false;
                if (!u.IsEnemy && _eco != null && _eco.hungerEnabled && _eco.hungerAttackAllies
                    && u.hunger >= Math.Max(1, _eco.hungerAttackAlliesFromLevel))
                {
                    var allyVictim = FindAllyVictim(u);
                    if (allyVictim != null)
                    {
                        targetUnit = allyVictim;
                        targetBuilding = null;
                        found = true;
                        hungryFrenzy = true;
                    }
                }

                bool shouldEngage;
                // Ред. 45: враг с украденной коровой идёт к воротам и в бой не вступает.
                // Ред. 47: после боя, из которого враг не смог подойти, он EnemyFightBanSeconds
                // не вступает в бой заново — успевает уйти по маршруту ИИ.
                if (u.IsEnemy) shouldEngage = found && targetUnit != null && !u.cowCarrying
                                                  && u.combatBanTimer <= 0f; // здания враг бьёт через ИИ
                // Ред. 42: скрытый в здании работник не стреляет «из невидимости»: за башню
                // стреляет сама башня (TickTowers, attackRequiresWorker). Юнит в бой не
                // вступает и остаётся скрытым — только отвечает на прямую атаку по нему.
                else if (IsHiddenInside(u)) shouldEngage = hungryFrenzy
                                                           || (found && u.damagedTimer > 0f && targetUnit != null);
                // Ред. 41: боец, назначенный в башню и ещё не дошедший, торопится на пост:
                // на вид врага и на угрозу зданиям рядом не реагирует. Исключение — прямая
                // атака по нему (damagedTimer) или враг на пути (следующий шаг маршрута).
                // Дойдя до башни, он снова стреляет по врагам в зоне видимости (inPost ниже);
                // при включённой hideWorkerInside за него стреляет сама башня (см. выше).
                else if (towerEnRoute) shouldEngage = hungryFrenzy
                    || (found && targetUnit != null && (u.damagedTimer > 0f || EnemyOnTowerPath(u)));
                else if (u.IsAggressive) shouldEngage = found;
                // Мобилизованный житель бросается на врага в радиусе обороны,
                // не дожидаясь, пока тот ударит по конкретному зданию.
                else if (u.mobilized) shouldEngage = found;
                else if (inPost) shouldEngage = found;
                else if (peaceful) shouldEngage = hungryFrenzy
                                                  || (found && u.damagedTimer > 0f && targetUnit != null);
                else shouldEngage = hungryFrenzy || (found && IsThreatNearby(u));

                if (shouldEngage && found)
                {
                    if (u.state != UnitState.Fighting)
                    {
                        u.preCombatState = u.state;
                        u.preCombatBuildingId = u.homeBuildingId;
                        u.preCombatWasPatrolling = u.state == UnitState.Patrolling;
                        SetState(u, UnitState.Fighting);
                    }

                    var targetCell = targetUnit != null ? targetUnit.cell : targetBuilding.cell;
                    int dist = MapRules.Distance(u.cell, targetCell);
                    int range = Math.Max(1, (int)Math.Ceiling(u.cfg.attackRange));

                    if (dist > range)
                    {
                        // Скорость шага — общая для всех (жители, маршрут ИИ, бой):
                        // один шаг за cfg.moveSpeed «клеток в секунду».
                        float speed = Math.Max(0.1f, u.cfg.moveSpeed * Math.Max(0.1f, u.efficiency));

                        // Дозорный в башне не покидает пост. Остальные подходят на дистанцию удара,
                        // а не бьют через всю карту.
                        if (!inPost)
                        {
                            // Ред. 47: подход в бою — тем же счётчиком шага, что маршрут ИИ и
                            // жители (один шаг за cfg.moveSpeed «клеток в секунду»). Раньше бой
                            // шагал каждый тик (10 Гц): дерущийся обгонял свой вид в 5–10 раз,
                            // спрайт отставал на несколько клеток, и удар с соседней клетки
                            // выглядел ударом издалека. Теперь ход боя и вид идут в одном темпе.
                            u.moveTimer += dt * speed;

                            if (u.moveTimer >= 1f)
                            {
                                u.moveTimer = 0f;
                                MoveRequest?.Invoke(u, targetCell);
                            }
                        }

                        // Ред. 47: враг, который в бою EnemyFightGiveUpSeconds не нанёс ни одного
                        // удара, выходит из боя и возвращается к маршруту ИИ. Причины: цель на
                        // недостижимой клетке (лес, горы), дорогу держат свои юниты
                        // (Pathfinder.CanEnter), цель убегает быстрее врага (житель 2.0 против 1.8).
                        // Без этого враг стоял в Fighting на расстоянии с анимацией удара, а
                        // AiSystem.EnemyBehaviour врагов в Fighting пропускает — волна вставала.
                        // Вышли из боя — EnemyFightBanSeconds враг не вступает в бой заново
                        // и успевает уйти по маршруту (за коровой, к ратуше).
                        if (u.IsEnemy)
                        {
                            u.combatNoHitTimer += dt;

                            // Порог не меньше двух проходов радиуса зрения при его скорости:
                            // медленный враг должен успеть дойти, а не сдаться на полпути.
                            float giveUp = Math.Max(EnemyFightGiveUpSeconds,
                                2f * Math.Max(1, u.cfg.visionRange) / speed);

                            if (u.combatNoHitTimer >= giveUp)
                            {
                                u.combatBanTimer = EnemyFightBanSeconds;
                                LeaveCombat(u);
                                continue;
                            }
                        }
                        continue;
                    }

                    u.combatNoHitTimer = 0f;

                    u.attackTimer -= dt;
                    if (u.attackTimer > 0f) continue;

                    u.attackTimer = Math.Max(0.05f, u.cfg.attackCooldown);

                    // Дозорный в башне и лучник стреляют той же навесной стрелой (визуал в Game.MapView).
                    if (inPost || u.profession == ProfessionId.Archer)
                        _bus.PublishTowerShot(u.cell, targetCell);

                    // Ред. 36: звук боя — на каждый удар (SoundRuntime, только в кадре камеры).
                    _bus.PublishUnitAttack(u.id, u.cell);

                    if (targetUnit != null) DamageUnit(targetUnit, u.cfg.attackDamage, u);
                    else if (targetBuilding != null) _buildings.ApplyDamage(targetBuilding, u.cfg.attackDamage);
                }
                else if (u.state == UnitState.Fighting)
                {
                    LeaveCombat(u);
                }
            }
        }

        /// <summary>
        /// Ред. 47: выход из боя — общий путь для «цель пропала» и «враг не нанёс удара».
        /// Возвращает юнита туда, откуда он пришёл в бой, или в свободные.
        /// </summary>
        private void LeaveCombat(RuntimeUnit u)
        {
            u.targetId = -1;
            u.hasTaskTile = false; // тайл мог быть исчерпан, пока шёл бой
            u.attackTimer = 0f;
            u.combatNoHitTimer = 0f;

            if (u.mobilized)
            {
                // Возвращаться некуда: место работы брошено при мобилизации.
                u.homeBuildingId = -1;
                SetState(u, UnitState.Free);
            }
            else if (u.preCombatWasPatrolling && u.hasPatrol)
            {
                SetState(u, UnitState.Patrolling);
            }
            else if (u.preCombatBuildingId >= 0
                     && _reg.buildings.TryGetValue(u.preCombatBuildingId, out var home)
                     && home.IsAlive
                     && home.workerId == u.id)
            {
                // Возвращаемся только в своё здание: если за время боя его работником
                // стал кто-то другой (или работника сняли), юнит «повисал» в чужом
                // здании без задания навсегда. Груз, который несли до боя, несём дальше.
                u.homeBuildingId = u.preCombatBuildingId;
                SetState(u, u.carrying && u.preCombatState == UnitState.Hauling
                    ? UnitState.Hauling
                    : UnitState.Assigned);
            }
            else
            {
                u.homeBuildingId = -1;
                SetState(u, UnitState.Free);
            }
        }

        /// <summary>Мирный юнит: видит врага — бежит; получил урон — дерётся (ред. 27, п. 6).</summary>
        private void UpdatePeacefulFlee(RuntimeUnit u)
        {
            bool enemySeen = false;
            int range = Math.Max(1, u.cfg != null ? u.cfg.visionRange : 3);

            foreach (var e in _reg.AliveUnits())
            {
                if (e == null || !e.IsEnemy || e.IsDead) continue;
                if (MapRules.Distance(u.cell, e.cell) > range) continue;
                enemySeen = true;
                break;
            }

            // Получил урон — отвечает в бою; без урона при виде врага убегает.
            u.fleeing = enemySeen && u.damagedTimer <= 0f;
        }

        /// <summary>Ближайший свой юнит в радиусе обзора — цель голодного (hungerAttackAllies).</summary>
        private RuntimeUnit FindAllyVictim(RuntimeUnit u)
        {
            int range = Math.Max(1, u.cfg.visionRange);
            RuntimeUnit best = null;
            int bestD = int.MaxValue;

            foreach (var e in _reg.AliveUnits())
            {
                if (e == null || e == u || e.IsDead || e.IsEnemy) continue;

                int d = MapRules.Distance(u.cell, e.cell);
                if (d > range) continue;
                if (d >= bestD) continue;

                bestD = d;
                best = e;
            }

            return best;
        }

        private bool IsInTower(RuntimeUnit u)
        {
            if (u.homeBuildingId < 0) return false;
            if (!_reg.buildings.TryGetValue(u.homeBuildingId, out var b)) return false;

            return b.IsAlive && b.cfg.attackRequiresWorker
                   && u.cell.x == b.cell.x && u.cell.y == b.cell.y;
        }

        /// <summary>
        /// Ред. 42: работник скрыт в здании по BuildingConfig.hideWorkerInside
        /// (см. RuntimeBuilding.HidesWorker). Такой работник как юнит не воюет:
        /// за башню стреляет сама башня (TickTowers).
        /// </summary>
        private bool IsHiddenInside(RuntimeUnit u)
        {
            if (u == null || u.IsEnemy || u.homeBuildingId < 0) return false;
            if (!_reg.buildings.TryGetValue(u.homeBuildingId, out var b) || b == null || !b.IsAlive) return false;
            return b.HidesWorker(u);
        }

        /// <summary>
        /// Ред. 40: боец назначен в башню — он работник башни с attackRequiresWorker.
        /// </summary>
        private bool IsTowerPost(RuntimeUnit u)
        {
            if (u == null || u.homeBuildingId < 0) return false;
            if (!_reg.buildings.TryGetValue(u.homeBuildingId, out var b) || b == null || !b.IsAlive) return false;
            if (b.cfg == null || !b.cfg.attackRequiresWorker) return false;

            return b.workerId == u.id;
        }

        /// <summary>
        /// Ред. 41: враг на пути к башне. Маршрут строится без учёта занятости, а пройти
        /// сквозь вражеского юнита нельзя (Pathfinder.CanEnter) — если следующий шаг
        /// маршрута занят врагом, боец на пути к посту вступает в бой.
        /// </summary>
        private bool EnemyOnTowerPath(RuntimeUnit u)
        {
            if (u == null || u.homeBuildingId < 0) return false;
            if (!_reg.buildings.TryGetValue(u.homeBuildingId, out var b) || b == null || !b.IsAlive) return false;
            if (u.cell.x == b.cell.x && u.cell.y == b.cell.y) return false;
            if (_reg.map == null) return false;

            if (!Pathfinder.TryNextStepFor(_reg, u, u.cell, b.cell, out var step)) return false;

            var tile = _reg.map.Get(step);
            if (tile.unitId < 0) return false;

            return _reg.units.TryGetValue(tile.unitId, out var other)
                   && other != null && !other.IsDead && other.IsEnemy;
        }

        private bool IsThreatNearby(RuntimeUnit u)
        {
            int range = Math.Max(1, u.cfg.visionRange);

            foreach (var e in _reg.AliveUnits())
            {
                if (!e.IsEnemy || e.IsDead) continue;
                if (MapRules.Distance(u.cell, e.cell) > range) continue;
                if (e.state == UnitState.Fighting) return true;

                // §13.1: угроза — это и враг, бьющий здание рядом (ратушу, башню, своё место работы).
                foreach (var b in _reg.AliveBuildings())
                {
                    if (b == null || !b.IsAlive) continue;
                    if (MapRules.Distance(u.cell, b.cell) > range) continue;
                    if (MapRules.Distance(e.cell, b.cell) <= 1) return true;
                }
            }

            return false;
        }

        private bool FindTarget(RuntimeUnit attacker, out RuntimeUnit unit, out RuntimeBuilding building)
        {
            unit = null;
            building = null;

            int range = Math.Max(1, attacker.cfg.visionRange);

            // Мобилизованный ищет цель на весь радиус обороны вокруг ратуши
            // (RuleConfig.mobilizeRadius), а не на свой visionRange.
            var hall = attacker.mobilized ? _reg.TownHall : null;
            bool defendBase = attacker.mobilized && hall != null && hall.IsAlive;

            if (attacker.mobilized)
            {
                if (!defendBase) return false;
                range = Math.Max(range, Math.Max(1, _rules.mobilizeRadius));
            }

            int bestDist = int.MaxValue;
            int bestPriority = int.MaxValue;

            foreach (var e in _reg.AliveUnits())
            {
                if (e.IsEnemy == attacker.IsEnemy) continue;
                if (e.IsDead) continue;

                // Ред. 43: скрытый в здании работник (BuildingConfig.hideWorkerInside) врагу
                // не цель — он внутри. Дозорный в башне врагу не виден: враг ломает саму
                // башню (здание-преграду, AiSystem.AttackBuilding), урон идёт только ей.
                if (attacker.IsEnemy && IsHiddenInside(e)) continue;

                // Ред. 46: враг не может войти в клетку здания (IsWalkable для врага её не пускает),
                // поэтому юнит, стоящий на клетке здания, ему не цель — он за стеной. Без этого
                // враг брал в цель работника фермы, вставал в трёх клетках от неё в бою,
                // не мог подойти (Pathfinder.TryNextStepFor не доводит до клетки здания) и
                // оставался в состоянии Fighting навсегда, никого не атакуя.
                if (attacker.IsEnemy && _reg.map != null && _reg.map.Get(e.cell).buildingId >= 0) continue;

                // Ополчение защищает базу, а не гоняется за врагом по всей карте.
                if (defendBase && MapRules.Distance(e.cell, hall.cell) > range) continue;

                int d = MapRules.Distance(attacker.cell, e.cell);
                if (d > range) continue;

                int priority = e.IsCombat ? 0 : 1;
                if (!(d < bestDist || (d == bestDist && priority < bestPriority))) continue;

                // Ред. 47: враг не берёт в цель юнита, к которому не может подойти.
                // Лес, горы, вода, стена, здание и периметр врагу непроходимы (Pathfinder.IsWalkable),
                // поэтому лесоруб на клетке леса или шахтёр на клетке горы для него недостижимы:
                // раньше враг включал Fighting на расстоянии до 4 клеток, шага не делал (маршрута
                // нет), а AiSystem.EnemyBehaviour таких пропускает — волна вставала.
                if (attacker.IsEnemy && d > 1 && !EnemyCanReach(attacker, e)) continue;

                bestDist = d;
                bestPriority = priority;
                unit = e;
            }

            // Здания — цели только для врагов, иначе свои бойцы ломали свою же ратушу.
            if (attacker.IsEnemy)
            {
                foreach (var b in _reg.AliveBuildings())
                {
                    int d = MapRules.Distance(attacker.cell, b.cell);
                    if (d > range) continue;

                    const int priority = 2;
                    if (d < bestDist || (d == bestDist && priority < bestPriority))
                    {
                        bestDist = d;
                        bestPriority = priority;
                        building = b;
                    }
                }
            }

            return unit != null || building != null;
        }

        /// <summary>
        /// Ред. 47: дойдёт ли враг до клетки цели. Сначала — проходима ли сама клетка для врага,
        /// потом маршрут по его правилам (Pathfinder.CanReach). Дойдя до клетки цели, враг
        /// встанет вплотную (на клетку с мирным жителем его не пускает Pathfinder.CanEnter),
        /// и дистанции хватит для удара. Лесоруб на клетке леса, шахтёр на горе, житель за
        /// водой или стеной — не цель.
        /// </summary>
        private bool EnemyCanReach(RuntimeUnit attacker, RuntimeUnit target)
        {
            if (attacker == null || target == null || _reg.map == null) return false;
            if (!Pathfinder.IsWalkable(_reg, target.cell.x, target.cell.y, true)) return false;
            return Pathfinder.CanReach(_reg, attacker, attacker.cell, target.cell);
        }

        /// <summary>
        /// Нанести урон юниту. source — кто ударил (для мирного это повод ответить
        /// в бою, ред. 27, п. 6); у башни и голода источника нет.
        /// </summary>
        public void DamageUnit(RuntimeUnit u, int dmg, RuntimeUnit source = null)
        {
            if (u == null || u.IsDead) return;

            int before = u.hp;
            u.hp = Math.Max(0, u.hp - dmg);

            if (u.hp < before && !u.IsEnemy && source != null && source.IsEnemy)
            {
                u.damagedTimer = 5f;
                u.lastAttackerId = source.id;
            }

            if (u.hp <= 0) KillUnit(u);
        }

        private void KillUnit(RuntimeUnit u)
        {
            if (u.IsDead) return;
            SetState(u, UnitState.Dead);

            // То, что юнит нёс, остаётся на месте смерти (§10.5).
            if (u.carrying)
            {
                _reg.loots.Add(new LootEntity
                {
                    id = _reg.NewLootId(),
                    resource = u.carriedResource,
                    amount = Math.Max(1, u.carriedAmount),
                    cell = u.cell,
                    picked = false,
                    lifetime = -_rules.lootAppearDelay
                });

                u.carrying = false;
                u.carriedAmount = 1;
            }

            // Плюс золото из кармана: доля зарплаты, которая не дошла до казны.
            if (u.pocketGold > 0)
            {
                _reg.loots.Add(new LootEntity
                {
                    id = _reg.NewLootId(),
                    resource = ResourceId.Gold,
                    amount = u.pocketGold,
                    cell = u.cell,
                    picked = false,
                    lifetime = -_rules.lootAppearDelay
                });
                u.pocketGold = 0;
            }

            // Ред. 45: враг нёс украденную корову — из него выпадает пища (5 единиц),
            // обычным лутом и с той же задержкой появления. Пища уже была списана при краже,
            // вернётся в пул — корова появится снова.
            if (u.cowCarrying)
            {
                _reg.loots.Add(new LootEntity
                {
                    id = _reg.NewLootId(),
                    resource = ResourceId.Food,
                    amount = Math.Max(1, u.cowFood),
                    cell = u.cell,
                    picked = false,
                    lifetime = -_rules.lootAppearDelay
                });

                u.cowCarrying = false;
                u.cowFood = 0;
            }

            if (u.homeBuildingId >= 0 && _reg.buildings.TryGetValue(u.homeBuildingId, out var b))
            {
                if (b.IsAlive && b.workerId == u.id)
                {
                    b.workerId = -1;
                    if (b.state == BuildingState.InProgress) _buildings.SetState(b, BuildingState.Idle);
                }
            }

            _reg.RefreshCell(u.cell);

            if (_rules.cannibal)
            {
                _reg.loots.Add(new LootEntity
                {
                    id = _reg.NewLootId(),
                    resource = ResourceId.Food,
                    // Правило из теста: каждый труп даёт 5 еды; поле конфига может только увеличить норму.
                    amount = Math.Max(5, _rules.cannibalFoodAmount),
                    cell = u.cell,
                    picked = false,
                    lifetime = -_rules.cannibalLootDelay
                });
            }

            _bus.PublishUnitDied(u.id, u.cell);
            OnUnitKilled?.Invoke(u);
        }

        private void TickTowers(float dt)
        {
            foreach (var b in _reg.AliveBuildings())
            {
                if (!b.IsTower) continue;

                if (b.attackTimer > 0f) b.attackTimer -= dt;

                if (b.cfg.attackRequiresWorker)
                {
                    if (b.workerId < 0) continue;
                    if (!_reg.units.TryGetValue(b.workerId, out var w) || w.IsDead) continue;
                    if (w.cell.x != b.cell.x || w.cell.y != b.cell.y) continue;
                }

                if (b.attackTimer > 0f) continue;

                RuntimeUnit target = null;
                int best = int.MaxValue;

                // Цель выбирается только по расстоянию в клетках: гора, лес, стена или
                // крыша между башней и врагом выстрелу не мешают (TowerCanShoot).
                foreach (var e in _reg.AliveUnits())
                {
                    if (!TowerCanShoot(b, e)) continue;

                    int d = MapRules.Distance(b.cell, e.cell);
                    if (d < best) { best = d; target = e; }
                }

                if (target == null) continue;

                b.attackTimer = Math.Max(0.05f, b.cfg.attackCooldown);

                // Стрела летит навесом: событие для Game.MapView, там её рисует ArrowEffect.
                _bus.PublishTowerShot(b.cell, target.cell);

                if (b.cfg.attackDamage > 0) DamageUnit(target, b.cfg.attackDamage);
            }
        }

        /// <summary>
        /// Может ли башня стрелять по этому врагу. Проверяется только дистанция в клетках:
        /// ни биом под целью (гора, лес, вода), ни здания на линии не проверяются —
        /// преград для выстрела башни нет, она стреляет «поверх» ландшафта и построек.
        /// </summary>
        private static bool TowerCanShoot(RuntimeBuilding b, RuntimeUnit e)
        {
            if (b == null || b.cfg == null) return false;
            if (e == null || e.IsDead || !e.IsEnemy) return false;
            return MapRules.Distance(b.cell, e.cell) <= b.cfg.attackRange;
        }

        private void TickGathering(float dt)
        {
            foreach (var u in _reg.AliveUnits())
            {
                if (u.IsEnemy) continue;
                // Работника уже назначило здание, поэтому флаг canWork здесь не проверяем:
                // при canWork = false в ассете профессии добыча молча не работала бы вовсе.
                if (u.cfg == null) continue;
                if (u.state != UnitState.Working) continue;
                if (!u.hasTaskTile) continue;
                // Ред. 27, п. 4: добыча идёт только с клетки, на которой стоит рабочий.
                if (u.cell.x != u.taskTile.x || u.cell.y != u.taskTile.y) continue;

                var tile = _reg.map.Get(u.taskTile);
                if (tile.depleted || tile.stock <= 0) continue;

                var biome = _reg.map.biomeDefs[tile.biome];
                ResourceId? tileResource = MapRules.ResourceOf(_reg.map.biomeMap, tile);
                if (!tileResource.HasValue) continue;
                if (biome == null) continue;

                u.actionTimer += dt * Math.Max(0.1f, u.efficiency);
                if (u.actionTimer < 0.5f) continue;
                u.actionTimer = 0f;

                int damage = u.cfg.attackDamage > 0 ? u.cfg.attackDamage : 1;
                tile.accumulatedDamage += damage;

                int weight = Math.Max(1, biome.resourceWeight);
                if (tile.accumulatedDamage <= weight) continue;

                tile.accumulatedDamage = 0;
                tile.stock -= 1;
                if (tile.stock <= 0) DepleteTile(u.taskTile, tile);

                if (u.homeBuildingId >= 0
                    && _reg.buildings.TryGetValue(u.homeBuildingId, out var home)
                    && home.IsAlive)
                {
                    u.carrying = true;
                    u.carriedResource = tileResource.Value;
                    u.carriedAmount = 1;
                    // Пул ратуши наполняется первым (EconomyConfig.poolCapacity),
                    // затем ресурс уходит в профильный склад — решает AiSystem.
                    u.carryTarget = FindReceiver != null
                        ? FindReceiver(u, tileResource.Value, u.cell)
                        : home.cell;

                    if (u.carryTarget.x < 0) u.carryTarget = home.cell;
                    u.hasTaskTile = false;
                    u.hasTaskStand = false;
                    SetState(u, UnitState.Hauling);
                }
                else
                {
                    _reg.loots.Add(new LootEntity
                    {
                        id = _reg.NewLootId(),
                        resource = tileResource.Value,
                        amount = 1,
                        cell = u.cell,
                        picked = false,
                        lifetime = -_rules.lootAppearDelay
                    });
                }

                _bus.PublishTileChanged(u.taskTile.x, u.taskTile.y);
            }
        }

        private void DepleteTile(GridPos pos, TileState tile)
        {
            tile.stock = 0;
            tile.depleted = true;

            // Меняем и сырую карту, и кэш клетки — иначе View рисует старый биом.
            MapRules.DepleteToClearing(_reg.map, pos.x, pos.y);

            foreach (var u in _reg.AliveUnits())
            {
                if (!u.hasTaskTile || !u.taskTile.Equals(pos)) continue;
                u.hasTaskTile = false;
                if (u.state == UnitState.Working) SetState(u, UnitState.Assigned);
            }

            _bus.PublishTileChanged(pos.x, pos.y);
        }

        private void SetState(RuntimeUnit u, UnitState next)
        {
            if (u.state == next) return;

            var from = u.state;
            u.state = next;
            _bus.PublishUnitStateChanged(u.id, from, next);
        }
    }
}
