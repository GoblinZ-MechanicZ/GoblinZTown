using Game.Config;
using Game.Contracts;

namespace Game.Entities
{
    public sealed class RuntimeUnit
    {
        public int id;
        public ProfessionId profession;
        public ProfessionConfig cfg;

        public GridPos cell;
        public int hp;
        public UnitState state = UnitState.Free;

        public int homeBuildingId = -1;

        // Память боя: куда вернуться после драки.
        public UnitState preCombatState = UnitState.Free;
        public int preCombatBuildingId = -1;
        public bool preCombatWasPatrolling;

        // Добыча
        public bool hasTaskTile;
        public GridPos taskTile;
        /// <summary>Клетка, на которую надо встать, чтобы добывать taskTile (может совпадать с ним).</summary>
        public bool hasTaskStand;
        public GridPos taskStand;

        // Перенос ресурса
        public bool carrying;
        public ResourceId carriedResource;
        public int carriedAmount = 1;
        public GridPos carryTarget;

        public float actionTimer;
        public float moveTimer;
        public int targetId = -1;
        public bool targetIsBuilding;
        public float attackTimer;
        /// <summary>Ред. 47: секунды боя, в котором враг не нанёс ни одного удара (не дошёл до цели).</summary>
        public float combatNoHitTimer;
        /// <summary>Ред. 47: сколько секунд враг после такого боя не вступает в бой заново.</summary>
        public float combatBanTimer;

        // Патруль
        public bool hasPatrol;
        public GridPos patrolCenter;
        public int patrolIndex;

        // Мобилизация: житель бросил работу и защищает базу.
        public bool mobilized;
        /// <summary>До какого момента действует приказ (Time.time). 0 — бессрочно, до отбоя.</summary>
        public float mobilizeUntil;

        public float upkeepTimer;
        public int pocketGold;
        // Голод по циклам (ред. 26): 0 — сыт, 1 — голоден, 2 — истощён, ...; смерть на hungerCyclesToDeath.
        public int hunger;
        /// <summary>Множитель скорости добычи и хода от голода (1 — сыт). Ставит EconomySystem.</summary>
        public float efficiency = 1f;

        public bool IsEnemy;

        // Лут и поведение
        public int lootTargetId = -1;
        public GridPos lootTargetCell;
        public float lootCooldown;
        public bool seekLoot;    // работник донёс ресурс и ищет лут рядом
        public bool fleeing;     // мирный житель убегает к ратуше
        public bool hasPreLootState;
        public UnitState preLootState = UnitState.Free;

        // Флаг «Внимание» (ред. 28): свободный житель идёт проверять клетку.
        public bool hasAttentionOrder;
        public int attentionFlagId = -1;
        public GridPos attentionCell;

        // Корова (ред. 45): враг схватил корову и несёт её к воротам.
        public bool cowCarrying;
        /// <summary>Сколько пищи упадёт из врага, если его убить по дороге (5).</summary>
        public int cowFood;
        /// <summary>Ворота, к которым враг уносит корову.</summary>
        public GridPos cowExitCell;

        /// <summary>Сколько секунд ещё мирный юнит считается атакованным (может отвечать на удар).</summary>
        public float damagedTimer;
        /// <summary>Кто последним нанёс урон — цель для ответного боя мирного юнита.</summary>
        public int lastAttackerId = -1;

        public bool IsFree => state == UnitState.Free;
        public bool IsDead => state == UnitState.Dead;
        public bool CanWork => cfg != null && cfg.canWork;
        public bool IsCombat => cfg != null && cfg.isCombat;
        public bool IsAggressive => (profession == ProfessionId.Warrior || profession == ProfessionId.Archer) && HasAttack;
        public bool HasAttack => cfg != null && cfg.attackDamage > 0;
    }
}
