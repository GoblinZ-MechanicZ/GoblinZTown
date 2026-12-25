using Game.Config;
using Game.Contracts;

namespace Game.Entities
{
    public sealed class RuntimeBuilding
    {
        public int id;
        public int configId;
        public BuildingConfig cfg;

        public GridPos cell;
        public int hp;
        public int maxHp;
        public BuildingState state = BuildingState.Idle;

        public int workerId = -1;
        public int productStock;
        public float progress;
        public int gatheredBuffer;
        public int repairTarget;
        public float attackTimer;

        public bool IsDamaged => hp < maxHp;
        public bool IsAlive => state != BuildingState.Destroyed;
        public bool HasWorker => workerId >= 0;
        public bool IsTownHall => cfg.isTownHall;
        public bool IsWall => cfg.isWall;

        public bool IsTower => cfg.category == BuildingCategory.Defense
                               && !cfg.isWall && cfg.attackDamage > 0;

        public bool ProducesOnSite => cfg.productionMode == ProductionMode.Timer;
        public bool ProducesByGather => cfg.productionMode == ProductionMode.Gather;
        public bool ProducesNothing => cfg.productionMode == ProductionMode.None;

        /// <summary>Склад: держит добытый ресурс (лесопилка, шахта), но не «таймерные» фермы.</summary>
        public bool HasStorage => cfg.hasProducedResource
                                  && cfg.productionMode == ProductionMode.None
                                  && cfg.category == BuildingCategory.Production;

        public bool CanStore(ResourceId r) => cfg.hasProducedResource
                                              && cfg.producedResource == r
                                              && cfg.productionMode != ProductionMode.Timer;

        /// <summary>
        /// Ред. 40: BuildingConfig.hideWorkerInside — работник скрыт в здании: стоит на его
        /// клетке и работает по заявке здания (Working; дозорный в башне — Assigned, он
        /// в клетке башни не доходит до Arrive). Ремонт — внешнее воздействие, не скрывается.
        /// </summary>
        public bool HidesWorker(RuntimeUnit u)
        {
            if (u == null || u.IsDead || cfg == null || !cfg.hideWorkerInside) return false;
            if (!IsAlive || workerId != u.id) return false;
            if (u.cell.x != cell.x || u.cell.y != cell.y) return false;
            if (u.state == UnitState.Repairing) return false;

            return u.state == UnitState.Working
                   || (cfg.attackRequiresWorker && u.state == UnitState.Assigned);
        }
    }
}
