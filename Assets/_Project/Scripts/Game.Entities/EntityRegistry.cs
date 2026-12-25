using System.Collections.Generic;
using Game.Config;
using Game.Contracts;

namespace Game.Entities
{
    public struct DamageTicket
    {
        public int buildingId;
        public int amount;
    }

    /// <summary>Реестр сущностей забега. Зависит только от Contracts и Config.</summary>
    public sealed class EntityRegistry
    {
        private int _nextBuildingId = 1;
        private int _nextUnitId = 1;
        private int _nextLootId = 1;
        private int _nextAttentionFlagId = 1;
        private int _nextCowId = 1;

        public readonly Dictionary<int, RuntimeBuilding> buildings = new Dictionary<int, RuntimeBuilding>();
        public readonly Dictionary<int, RuntimeUnit> units = new Dictionary<int, RuntimeUnit>();
        public readonly List<LootEntity> loots = new List<LootEntity>();
        public readonly List<AttentionFlag> attentionFlags = new List<AttentionFlag>();
        /// <summary>Коровы (ред. 45): объекты карты, не юниты и не лут.</summary>
        public readonly List<CowEntity> cows = new List<CowEntity>();
        public readonly List<DamageTicket> buildingDamageQueue = new List<DamageTicket>();

        public ConfigRoot config;
        public MapState map;
        public int townHallId = -1;

        /// <summary>Профессии из GameBootstrap — приоритетнее конфига, чтобы не мутировать SO (P1).</summary>
        public ProfessionConfig[] professions;

        /// <summary>
        /// Коровы (ред. 45): конфиг берётся из ConfigRoot.cowConfig, а если он пуст —
        /// встроенный экземпляр по умолчанию (ставит GameBootstrap). Нужен и виду.
        /// </summary>
        public CowConfig cowConfig;

        public IEnumerable<RuntimeBuilding> AliveBuildings()
        {
            foreach (var b in buildings.Values)
                if (b != null && b.IsAlive) yield return b;
        }

        public IEnumerable<RuntimeUnit> AliveUnits()
        {
            foreach (var u in units.Values)
                if (u != null && !u.IsDead) yield return u;
        }

        public int NewBuildingId() => _nextBuildingId++;
        public int NewUnitId() => _nextUnitId++;
        public int NewLootId() => _nextLootId++;
        public int NewCowId() => _nextCowId++;

        public AttentionFlag AddAttentionFlag(GridPos cell)
        {
            var flag = new AttentionFlag { id = _nextAttentionFlagId++, cell = cell };
            attentionFlags.Add(flag);
            return flag;
        }

        public AttentionFlag AttentionFlagAt(GridPos cell)
        {
            for (int i = 0; i < attentionFlags.Count; i++)
            {
                var f = attentionFlags[i];
                if (f != null && f.cell.x == cell.x && f.cell.y == cell.y) return f;
            }

            return null;
        }

        public bool RemoveAttentionFlagAt(GridPos cell)
        {
            for (int i = attentionFlags.Count - 1; i >= 0; i--)
            {
                var f = attentionFlags[i];
                if (f == null || (f.cell.x == cell.x && f.cell.y == cell.y))
                {
                    attentionFlags.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public AttentionFlag FindAttentionFlag(int id)
        {
            for (int i = 0; i < attentionFlags.Count; i++)
                if (attentionFlags[i] != null && attentionFlags[i].id == id) return attentionFlags[i];

            return null;
        }

        public RuntimeBuilding TownHall =>
            townHallId >= 0 && buildings.TryGetValue(townHallId, out var b) ? b : null;

        /// <summary>Настройки профессии: сначала массив из Bootstrap, затем каталог ConfigRoot.</summary>
        public ProfessionConfig ProfessionOf(ProfessionId id)
        {
            int i = (int)id;
            if (professions != null && i >= 0 && i < professions.Length && professions[i] != null)
                return professions[i];

            return config != null ? config.Profession(id) : null;
        }

        /// <summary>Настройки врага: отдельный ассет, иначе профессия воина.</summary>
        public ProfessionConfig EnemyProfession
        {
            get
            {
                if (config != null && config.enemyProfession != null) return config.enemyProfession;
                return ProfessionOf(ProfessionId.Warrior);
            }
        }

        public RuntimeBuilding BuildingAt(GridPos p)
        {
            if (map == null || !map.InBounds(p.x, p.y)) return null;

            var t = map.Get(p);
            if (t.buildingId < 0) return null;

            return buildings.TryGetValue(t.buildingId, out var b) && b.IsAlive ? b : null;
        }

        public RuntimeUnit UnitAt(GridPos p)
        {
            if (map == null || !map.InBounds(p.x, p.y)) return null;

            var t = map.Get(p);
            if (t.unitId < 0) return null;

            return units.TryGetValue(t.unitId, out var u) && !u.IsDead ? u : null;
        }

        public void MoveUnit(RuntimeUnit u, GridPos to)
        {
            if (u == null || map == null) return;

            var oldCell = u.cell;
            var from = map.Get(oldCell);

            u.cell = to;
            map.Get(to).unitId = u.id;

            // На клетке может стоять несколько своих юнитов (проход сквозь друг друга):
            // уходя, оставляем в клетке id другого живого юнита, а не пустоту.
            if (from.unitId == u.id) from.unitId = FindUnitIdAt(oldCell, u.id);
        }

        /// <summary>Пересчитать, какой живой юнит числится за клеткой (после смерти/ухода).</summary>
        public void RefreshCell(GridPos p)
        {
            if (map == null || !map.InBounds(p.x, p.y)) return;
            map.Get(p).unitId = FindUnitIdAt(p, -1);
        }

        private int FindUnitIdAt(GridPos p, int exceptId)
        {
            foreach (var pair in units)
            {
                var o = pair.Value;
                if (o == null || o.id == exceptId || o.IsDead) continue;
                if (o.cell.x == p.x && o.cell.y == p.y) return o.id;
            }

            return -1;
        }

        public void RegisterBuilding(RuntimeBuilding b)
        {
            buildings[b.id] = b;
            map.Get(b.cell).buildingId = b.id;
            if (b.cfg.isTownHall) townHallId = b.id;
        }

        public void RegisterUnit(RuntimeUnit u)
        {
            units[u.id] = u;
            map.Get(u.cell).unitId = u.id;
        }

        /// <summary>Снимает юнита с клетки и из реестра (смерть, расход в казарме).</summary>
        public void RemoveUnit(RuntimeUnit u)
        {
            if (u == null) return;

            var cell = u.cell;
            units.Remove(u.id);
            RefreshCell(cell);
        }
    }
}
