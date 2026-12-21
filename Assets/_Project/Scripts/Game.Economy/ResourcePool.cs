using System.Collections.Generic;
using Game.Config;
using Game.Contracts;
using Game.Entities;

namespace Game.Economy
{
    /// <summary>
    /// Казна и склады. Правило GDD: у ресурса одно хранилище — ратуша для золота,
    /// профильное здание для камня/дерева/еды.
    /// </summary>
    public sealed class ResourcePool
    {
        private readonly EntityRegistry _reg;
        private readonly ResourceConfig _cfg;

        /// <summary>
        /// Резерв ресурсов, для которых ещё нет склада (старт партии, склад разрушен).
        /// Иначе стартовые дерево/камень просто исчезали бы.
        /// </summary>
        private readonly Dictionary<ResourceId, int> _reserve = new Dictionary<ResourceId, int>();

        public ResourcePool(EntityRegistry reg, ResourceConfig cfg = null)
        {
            _reg = reg;
            _cfg = cfg;
        }

        public int TownHallGold
        {
            get
            {
                var th = _reg.TownHall;
                return th != null && th.IsAlive ? th.gatheredBuffer : 0;
            }
        }

        public int Available(ResourceId r)
        {
            // GDD §28.1: тип хранилища берётся из конфига ресурса.
            // Ратуша хранит только золото; если в конфиге указано иное — работает пул.
            var kind = _cfg != null
                ? _cfg.StorageOf(r)
                : (r == ResourceId.Gold ? StorageKind.TownHall : StorageKind.Pool);

            if (kind == StorageKind.TownHall)
                return r == ResourceId.Gold ? TownHallGold : ReserveOf(r) + SumProduction(r);

            if (kind == StorageKind.Pool)
                return r == ResourceId.Gold ? TownHallGold : ReserveOf(r) + SumProduction(r);

            return 0;
        }

        private int ReserveOf(ResourceId r) => _reserve.TryGetValue(r, out int v) ? v : 0;

        /// <summary>Сколько единиц каждого ресурса вмещает общий пул (задаёт EconomyConfig).</summary>
        public int PoolCapacity = 20;

        /// <summary>Сколько единиц ресурса лежит в общем пуле (ратуша).</summary>
        public int PoolStored(ResourceId r) => ReserveOf(r);

        /// <summary>
        /// Есть ли в пуле место. Пока есть — рабочие и жители несут ресурс в ратушу;
        /// как только лимит заполнен, маршрут уходит в профильные склады.
        /// </summary>
        public bool PoolHasRoom(ResourceId r)
        {
            if (r == ResourceId.Gold) return true;   // казна не ограничена пулом
            return ReserveOf(r) < System.Math.Max(1, PoolCapacity);
        }

        private int SumProduction(ResourceId r)
        {
            int total = 0;

            foreach (var b in _reg.AliveBuildings())
            {
                if (!b.cfg.hasProducedResource || b.cfg.producedResource != r) continue;

                if (b.cfg.productionMode == ProductionMode.Timer) total += b.productStock;
                else if (b.CanStore(r)) total += b.gatheredBuffer;
            }

            return total;
        }

        public bool Spend(ResourceId r, int amount)
        {
            if (amount <= 0) return true;
            if (Available(r) < amount) return false;

            if (r == ResourceId.Gold)
            {
                var th = _reg.TownHall;
                if (th == null) return false;

                th.gatheredBuffer -= amount;
                return true;
            }

            int left = amount;

            // Сначала тратим резерв, затем склады.
            int reserv = ReserveOf(r);
            if (reserv > 0)
            {
                int takeReserve = System.Math.Min(left, reserv);
                _reserve[r] = reserv - takeReserve;
                left -= takeReserve;
            }

            foreach (var b in _reg.AliveBuildings())
            {
                if (left <= 0) break;
                if (!b.CanStore(r) || b.gatheredBuffer <= 0) continue;

                int take = System.Math.Min(left, b.gatheredBuffer);
                b.gatheredBuffer -= take;
                left -= take;
            }

            foreach (var b in _reg.AliveBuildings())
            {
                if (left <= 0) break;
                if (!b.cfg.hasProducedResource || b.cfg.producedResource != r) continue;
                if (b.cfg.productionMode != ProductionMode.Timer || b.productStock <= 0) continue;

                int take = System.Math.Min(left, b.productStock);
                b.productStock -= take;
                left -= take;
            }

            return left <= 0;
        }

        public void AddToStorage(ResourceId r, int amount)
        {
            if (amount <= 0) return;

            if (r == ResourceId.Gold)
            {
                var th = _reg.TownHall;
                if (th != null) th.gatheredBuffer += amount;
                return;
            }

            // 1. Сначала общий пул: он вмещает до PoolCapacity единиц каждого ресурса.
            int room = System.Math.Max(1, PoolCapacity) - ReserveOf(r);
            if (room > 0)
            {
                int take = System.Math.Min(room, amount);
                _reserve[r] = ReserveOf(r) + take;
                amount -= take;
            }

            if (amount <= 0) return;

            // 2. Пул полон — остаток в профильное хранилище.
            //    Сначала настоящий склад (категория Storage), затем прочие хранилища:
            //    каменоломня тоже отвечает CanStore(Stone) и раньше перехватывала ресурс
            //    у специально построенного склада камней.
            if (DepositTo(r, amount, true)) return;
            if (DepositTo(r, amount, false)) return;

            // 3. Склада ещё нет — держим в пуле сверх лимита, чтобы ресурс не пропал.
            _reserve[r] = ReserveOf(r) + amount;
        }

        private bool DepositTo(ResourceId r, int amount, bool onlyStorageCategory)
        {
            foreach (var b in _reg.AliveBuildings())
            {
                if (!b.CanStore(r)) continue;
                if (onlyStorageCategory && b.cfg.category != BuildingCategory.Storage) continue;

                b.gatheredBuffer += amount;
                return true;
            }

            return false;
        }

        public int PocketGoldTotal()
        {
            int total = 0;

            foreach (var u in _reg.AliveUnits())
            {
                if (u.IsEnemy) continue;
                total += u.pocketGold;
            }

            return total;
        }
    }
}
