using System;
using System.Collections.Generic;
using Game.Config;
using Game.Contracts;
using Game.Entities;

namespace Game.Economy
{
    public enum StarvationDecision { None, FreeResident, Worker, Warrior, Watchman }

    /// <summary>
    /// Содержание армии и налоги. Голод: сперва свободные, затем рабочие, затем боевые (GDD §12).
    /// Нечем заплатить боевому — он дезертирует.
    /// </summary>
    public sealed class EconomySystem
    {
        private readonly EntityRegistry _reg;
        private readonly IEventBus _bus;
        private readonly ResourcePool _pool;
        private readonly EconomyConfig _cfg;
        private readonly RuleConfig _rules;

        private float _upkeepTimer;

        public readonly Dictionary<ResourceId, int> lastPublished = new Dictionary<ResourceId, int>();

        public Action<RuntimeUnit> OnStarved;

        public EconomySystem(EntityRegistry reg, IEventBus bus, ResourcePool pool, EconomyConfig cfg, RuleConfig rules)
        {
            _reg = reg;
            _bus = bus;
            _pool = pool;
            _cfg = cfg;
            _rules = rules;
        }

        public ResourcePool Pool => _pool;

        public float TimeToUpkeep => Math.Max(0f, _cfg.upkeepInterval - _upkeepTimer);

        public void Tick(float dt)
        {
            _upkeepTimer += dt;

            if (_upkeepTimer >= _cfg.upkeepInterval)
            {
                _upkeepTimer -= _cfg.upkeepInterval;
                RunUpkeep();
            }

            PublishResources();
        }

        private void RunUpkeep()
        {
            RunFoodUpkeep();
            RunGoldUpkeep();
        }

        private void RunFoodUpkeep()
        {
            var mouths = new List<RuntimeUnit>(16);
            int totalFood = 0;

            foreach (var u in _reg.AliveUnits())
            {
                if (u.IsEnemy) continue;          // враги себя кормят сами
                if (u.cfg == null) continue;
                mouths.Add(u);
                totalFood += Math.Max(0, u.cfg.upkeepFood);
            }

            if (mouths.Count == 0) return;

            int foodAvailable = _pool.Available(ResourceId.Food);

            // Голод по циклам (ред. 26): кормим в порядке, обратном starvationOrder (кто гибнет
            // первым — ест последним), остальные получают +1 цикл голода. На пороге
            // hungerCyclesToDeath юнит умирает. Флаг hungerEnabled = false возвращает
            // прежнее правило «один покойник за цикл».
            if (!_cfg.hungerEnabled)
            {
                RunFoodUpkeepLegacy(mouths, totalFood, foodAvailable);
                return;
            }

            int foodLeft = foodAvailable;

            foreach (var u in FeedOrder(mouths))
            {
                if (u.IsDead) continue;

                int cost = Math.Max(0, u.cfg.upkeepFood);

                if (foodLeft >= cost)
                {
                    foodLeft -= cost;
                    u.hunger = 0;
                    continue;
                }

                u.hunger++;
                if (u.hunger >= Math.Max(1, _cfg.hungerCyclesToDeath)) Kill(u);
            }

            int spent = foodAvailable - foodLeft;
            if (spent > 0) _pool.Spend(ResourceId.Food, Math.Min(spent, _pool.Available(ResourceId.Food)));

            ApplyHungerEfficiency(mouths);
        }

        /// <summary>Кого кормить первым: обратный starvationOrder, затем все остальные.</summary>
        private List<RuntimeUnit> FeedOrder(List<RuntimeUnit> mouths)
        {
            var order = new List<RuntimeUnit>(mouths.Count);

            if (_cfg.starvationOrder != null)
            {
                for (int k = _cfg.starvationOrder.Length - 1; k >= 0; k--)
                {
                    var cat = _cfg.starvationOrder[k];
                    for (int i = 0; i < mouths.Count; i++)
                        if (Classify(mouths[i]) == cat && !order.Contains(mouths[i])) order.Add(mouths[i]);
                }
            }

            for (int i = 0; i < mouths.Count; i++)
                if (!order.Contains(mouths[i])) order.Add(mouths[i]);

            return order;
        }

        /// <summary>Прежнее правило (hungerEnabled = false): один покойник за цикл — и всё.</summary>
        private void RunFoodUpkeepLegacy(List<RuntimeUnit> mouths, int totalFood, int foodAvailable)
        {
            for (int i = 0; i < mouths.Count; i++)
            {
                mouths[i].hunger = 0;
                mouths[i].efficiency = 1f;
            }

            if (foodAvailable < totalFood)
            {
                var victim = PickStarvationVictim();

                if (victim != null)
                {
                    totalFood -= Math.Max(0, victim.cfg != null ? victim.cfg.upkeepFood : 0);

                    // При «канибалах» труп даёт еду: голод кормит следующий цикл.
                    Kill(victim);
                }
            }

            if (totalFood > 0)
                _pool.Spend(ResourceId.Food, Math.Min(totalFood, _pool.Available(ResourceId.Food)));
        }

        /// <summary>Множитель работы и хода по уровню голода: 1 - penalty*hunger, не ниже min.</summary>
        private void ApplyHungerEfficiency(List<RuntimeUnit> mouths)
        {
            float step = _cfg.hungerWorkPenalty < 0f ? 0f : _cfg.hungerWorkPenalty;
            float min = _cfg.hungerMinEfficiency <= 0f ? 0.1f : _cfg.hungerMinEfficiency;

            for (int i = 0; i < mouths.Count; i++)
            {
                var u = mouths[i];
                if (u == null || u.IsDead) continue;

                float eff = 1f - step * Math.Max(0, u.hunger);
                u.efficiency = eff < min ? min : (eff > 1f ? 1f : eff);
            }
        }

        private void RunGoldUpkeep()
        {
            var soldiers = new List<RuntimeUnit>();

            foreach (var u in _reg.AliveUnits())
            {
                if (u.IsEnemy) continue;
                if (!u.IsCombat || u.cfg == null) continue;
                if (u.cfg.upkeepGold <= 0) continue;
                soldiers.Add(u);
            }

            for (int i = 0; i < soldiers.Count; i++)
            {
                var u = soldiers[i];
                if (u.IsDead) continue;

                int pay = u.cfg.upkeepGold;
                int pocket = RoundToInt(pay * Clamp01(u.cfg.goldPocketFraction));
                int toTreasury = pay - pocket;

                if (toTreasury > 0 && _pool.Available(ResourceId.Gold) < toTreasury)
                {
                    // Нечем платить — воин уходит (дезертирует). Раньше он служил бесплатно.
                    Kill(u);
                    continue;
                }

                if (toTreasury > 0) _pool.Spend(ResourceId.Gold, toTreasury);
                u.pocketGold += pocket;
            }
        }

        private static int RoundToInt(float v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

        private RuntimeUnit PickStarvationVictim()
        {
            if (_cfg.starvationOrder == null || _cfg.starvationOrder.Length == 0) return null;

            foreach (var cat in _cfg.starvationOrder)
            {
                int count = 0;

                foreach (var u in _reg.AliveUnits())
                {
                    if (u.IsEnemy) continue;
                    if (Classify(u) != cat) continue;
                    count++;
                }

                if (count == 0) continue;

                int pick = UnityEngine.Random.Range(0, count);
                int i = 0;

                foreach (var u in _reg.AliveUnits())
                {
                    if (u.IsEnemy) continue;
                    if (Classify(u) != cat) continue;
                    if (i++ == pick) return u;
                }
            }

            return null;
        }

        public static UnitCategory Classify(RuntimeUnit u)
        {
            if (u.profession == ProfessionId.Warrior || u.profession == ProfessionId.Archer) return UnitCategory.Warrior;
            if (u.profession == ProfessionId.Watchman) return UnitCategory.Watchman;
            if (u.state == UnitState.Free) return UnitCategory.FreeResident;
            return UnitCategory.Worker;
        }

        private void Kill(RuntimeUnit u) => OnStarved?.Invoke(u);

        /// <summary>Налог за завершённый цикл работы (добыча или производство).</summary>
        public void OnWorkerCycleCompleted(RuntimeUnit u)
        {
            if (u == null || u.IsDead || u.IsEnemy) return;
            if (u.IsCombat) return;

            var th = _reg.TownHall;
            if (th == null || !th.IsAlive) return;

            th.gatheredBuffer += Math.Max(1, _cfg.goldPerWorkerCycle);
        }

        private void PublishResources()
        {
            foreach (ResourceId r in Enum.GetValues(typeof(ResourceId)))
            {
                int v = _pool.Available(r);
                if (lastPublished.TryGetValue(r, out int prev) && prev == v) continue;

                lastPublished[r] = v;
                _bus.PublishResourceChanged(r, v);
            }
        }

        public bool CheckVictory()
        {
            var th = _reg.TownHall;
            if (th == null || !th.IsAlive) return false;

            return _pool.Available(ResourceId.Gold) >= _rules.winGoldTarget;
        }
    }
}
