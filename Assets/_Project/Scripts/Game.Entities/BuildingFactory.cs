using System;
using Game.Config;
using Game.Contracts;

namespace Game.Entities
{
    public sealed class BuildingPlacementResult
    {
        public bool ok;
        public string reason;

        public static BuildingPlacementResult Fail(string r) => new BuildingPlacementResult { ok = false, reason = r };

        public static BuildingPlacementResult Success() => new BuildingPlacementResult { ok = true };
    }

    /// <summary>Проверка и создание здания. Единственное место, где проверяются правила застройки.</summary>
    public static class BuildingPlacement
    {
        public static BuildingPlacementResult CanPlace(EntityRegistry reg, BuildingConfig cfg, int x, int y,
            Func<ResourceId, int> available)
        {
            if (reg == null || reg.map == null) return BuildingPlacementResult.Fail("Карта не готова");
            if (cfg == null) return BuildingPlacementResult.Fail("Не выбрано здание");

            var map = reg.map;

            if (!Grid.InBounds(x, y, map.sizeX, map.sizeY))
                return BuildingPlacementResult.Fail("Клетка вне карты");

            if (Grid.IsPerimeter(x, y, map.sizeX, map.sizeY))
                return BuildingPlacementResult.Fail("Нельзя строить на периметре карты");

            var biome = map.biomeDefs[map.biome[x, y]];
            if (biome == null) return BuildingPlacementResult.Fail("Биом не определён");

            // Биом, перечисленный в allowedBiomes, разрешён явно: лесопилка должна стоять в лесу,
            // каменоломня — в горах, хотя как ресурсные биомы они не «buildable».
            bool listed = cfg.allowedBiomes != null && cfg.allowedBiomes.Contains(biome.id);

            // Добывающее здание ставится на свой ресурсный биом, даже если биом не buildable:
            // лесопилка — в лесу, каменоломня — в горах, ферма — на траве.
            // Ресурс берём из gatherResource, а если галочка hasGatherResource не выставлена —
            // из producedResource добывающего здания: иначе одна незаполненная галочка в ассете
            // делала лесопилку непоставимой в лес.
            bool gathersHere = false;

            if (cfg.productionMode == ProductionMode.Gather && biome.resource.HasValue)
            {
                ResourceId wanted = cfg.hasGatherResource ? cfg.gatherResource : cfg.producedResource;
                gathersHere = biome.resource.Value == wanted;
            }

            bool buildableHere = MapRules.IsBuildable(map.biomeMap, x, y);

            if (!listed && !gathersHere && !buildableHere)
            {
                return BuildingPlacementResult.Fail(cfg.productionMode == ProductionMode.Gather
                    ? "Добывающее здание ставится только на свой ресурсный биом"
                    : "В этом биоме строить нельзя");
            }

            var tile = map.Get(x, y);
            if (tile.buildingId >= 0 && reg.buildings.TryGetValue(tile.buildingId, out var existing) && existing.IsAlive)
                return BuildingPlacementResult.Fail("Клетка занята зданием");

            if (tile.unitId >= 0 && reg.units.TryGetValue(tile.unitId, out var u) && !u.IsDead)
                return BuildingPlacementResult.Fail("На клетке стоит юнит");

            if (cfg.buildCost != null && available != null)
            {
                for (int i = 0; i < cfg.buildCost.Count; i++)
                {
                    var c = cfg.buildCost[i];
                    if (available(c.resource) < c.amount)
                        return BuildingPlacementResult.Fail($"Не хватает {c.resource}");
                }
            }

            if (cfg.hasMaxDistanceFromTownHall && cfg.maxDistanceFromTownHall > 0)
            {
                var th = reg.TownHall;
                if (th != null && MapRules.Distance(th.cell, new GridPos(x, y)) > cfg.maxDistanceFromTownHall)
                    return BuildingPlacementResult.Fail("Слишком далеко от ратуши");
            }

            // Добывающее здание проверяем на доступность, а не только на наличие:
            // лес может быть рядом, но за непроходимым биомом — лесопилка встанет
            // и не начнёт добычу. Правило то же, что и у AI при выборе рейса.
            if (cfg.productionMode == ProductionMode.Gather)
            {
                if (!HasReachableGatherTarget(reg, cfg, new GridPos(x, y)))
                {
                    return BuildingPlacementResult.Fail(
                        $"{cfg.displayName}: нет доступной клетки ресурса в радиусе " +
                        $"{Math.Max(1, cfg.maxResourceRange)} — добыча не начнётся");
                }
            }

            return BuildingPlacementResult.Success();
        }

        /// <summary>
        /// Есть ли рядом ресурс, к которому реально можно подойти: сама ресурсная
        /// клетка или её проходимый сосед достижимы от места постройки. Повторяет
        /// поиск AiSystem.TryChooseTile, поэтому «зелёный» призрак не превращается
        /// в лесопилку, которая встанет и не начнёт добычу.
        /// </summary>
        public static bool HasReachableGatherTarget(EntityRegistry reg, BuildingConfig cfg, GridPos cell)
        {
            if (reg == null || reg.map == null || cfg == null) return false;

            ResourceId wanted = cfg.hasGatherResource ? cfg.gatherResource : cfg.producedResource;
            int range = cfg.hasMaxResourceRange ? Math.Max(1, cfg.maxResourceRange) : 8;

            var dist = Pathfinder.DistanceMap(reg, cell, false);
            if (dist == null) return false;

            int sx = reg.map.sizeX;

            for (int dx = -range; dx <= range; dx++)
            {
                for (int dy = -range; dy <= range; dy++)
                {
                    if (Math.Abs(dx) + Math.Abs(dy) > range) continue;

                    int x = cell.x + dx;
                    int y = cell.y + dy;
                    if (!reg.map.InBounds(x, y)) continue;

                    // Клетка под самим зданием после постройки ресурсом быть
                    // перестаёт (Instantiate обнуляет её запас), поэтому не в счёт.
                    if (x == cell.x && y == cell.y) continue;

                    var tile = reg.map.Get(x, y);
                    if (tile.depleted || tile.stock <= 0) continue;
                    if (tile.buildingId >= 0 || tile.unitId >= 0) continue;

                    var biome = reg.map.biomeDefs[tile.biome];
                    if (biome == null) continue;

                    ResourceId? tileResource = MapRules.ResourceOf(reg.map.biomeMap, tile);
                    if (!tileResource.HasValue || tileResource.Value != wanted) continue;

                    if (dist[Grid.Index(x, y, sx)] > 0) return true;

                    // Ресурсная клетка занята/непроходима — проверяем подход к ней.
                    for (int i = 0; i < Grid.Neighbours4.Length; i++)
                    {
                        int nx = x + Grid.Neighbours4[i].x;
                        int ny = y + Grid.Neighbours4[i].y;
                        if (!reg.map.InBounds(nx, ny)) continue;
                        if (!Pathfinder.IsWalkable(reg, nx, ny, false)) continue;
                        if (dist[Grid.Index(nx, ny, sx)] > 0) return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Возвращает здание и, если включён cfg.harvestOnBuild, запас ресурсной клетки,
        /// который вызывающий отправляет в хранилище (ресурс не пропадает даром).
        /// </summary>
        public static RuntimeBuilding Instantiate(EntityRegistry reg, BuildingConfig cfg, GridPos cell,
            out ResourceId harvestedResource, out int harvestedAmount)
        {
            harvestedResource = default;
            harvestedAmount = 0;

            var b = new RuntimeBuilding
            {
                id = reg.NewBuildingId(),
                configId = cfg.id,
                cfg = cfg,
                cell = cell,
                hp = cfg.maxHp,
                maxHp = cfg.maxHp,
                state = BuildingState.Idle,
                workerId = -1,
                gatheredBuffer = 0,
                productStock = 0,
                progress = 0f
            };

            reg.RegisterBuilding(b);

            // Клетка под зданием перестаёт быть ресурсным тайлом: иначе лесопилка
            // стоит на лесе, а дерево под ней считается ещё и запасом на карте.
            var tile = reg.map != null ? reg.map.Get(cell) : null;

            if (tile != null && tile.hasResource)
            {
                // «Ресурс собирается в хранилище» — по флагу конфига здания.
                if (cfg.harvestOnBuild && tile.stock > 0)
                {
                    harvestedResource = tile.resource;
                    harvestedAmount = tile.stock;
                }

                reg.map.SetStock(cell.x, cell.y, 0);
                tile.hasResource = false;
                tile.depleted = true;
            }

            return b;
        }

        /// <summary>Постройка без сбора ресурса (ратуша и служебные вызовы).</summary>
        public static RuntimeBuilding Instantiate(EntityRegistry reg, BuildingConfig cfg, GridPos cell)
        {
            ResourceId ignoredResource;
            int ignoredAmount;
            return Instantiate(reg, cfg, cell, out ignoredResource, out ignoredAmount);
        }
    }
}
