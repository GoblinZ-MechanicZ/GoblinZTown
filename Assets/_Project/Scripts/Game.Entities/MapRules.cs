using Game.Contracts;

namespace Game.Entities
{
    /// <summary>Правила карты: проходимость, застройка, расстояние.</summary>
    public static class MapRules
    {
        public static bool IsBuildable(BiomeMap map, int x, int y)
        {
            if (map == null || !Grid.InBounds(x, y, map.sizeX, map.sizeY)) return false;
            if (Grid.IsPerimeter(x, y, map.sizeX, map.sizeY)) return false;
            if (map.biomeDefs == null || map.biomeDefs.Length == 0) return false;

            var def = map.biomeDefs[map.biome[x, y]];
            return def != null && def.buildable;
        }

        public static int Passability(BiomeMap map, int x, int y)
        {
            if (map == null || !Grid.InBounds(x, y, map.sizeX, map.sizeY)) return 0;
            if (map.biomeDefs == null || map.biomeDefs.Length == 0) return 0;

            var def = map.biomeDefs[map.biome[x, y]];
            return def != null ? def.passability : 0;
        }

        public static bool IsPassable(BiomeMap map, int x, int y) => Passability(map, x, y) > 1;

        /// <summary>
        /// Лес: ресурсный биом с деревом, ещё не срубленный. Враг сквозь такой биом не пройдёт:
        /// он рубит лес (AiSystem.ChopForest), пока клетка не станет вырубкой (isClearing).
        /// </summary>
        public static bool IsForest(BiomeDef def)
        {
            if (def == null || def.isRuin || def.isClearing) return false;
            if (def.resource == ResourceId.Wood) return true;

            string n = string.IsNullOrEmpty(def.name) ? string.Empty : def.name.ToLowerInvariant();
            return n.Contains("лес") || n.Contains("forest") || n.Contains("wood");
        }

        /// <summary>
        /// Горы: каменный биом. Непроходимы совсем — ни жители, ни враги, ни рабочие
        /// (кроме рабочего своей каменоломни, стоящей на этой клетке). Разрушить их нельзя.
        /// </summary>
        public static bool IsMountain(BiomeDef def)
        {
            if (def == null || def.isRuin || def.isClearing) return false;
            if (def.resource == ResourceId.Stone) return true;

            string n = string.IsNullOrEmpty(def.name) ? string.Empty : def.name.ToLowerInvariant();
            return n.Contains("гор") || n.Contains("mountain") || n.Contains("rock");
        }

        /// <summary>
        /// Нейтральный биом (трава): под ратушей и под дорогами земля становится травой,
        /// иначе под постройкой остаётся лес или гора, а под дорогой — ресурсный биом.
        /// Ищется по имени (Grass / Трава), затем по признакам: без ресурса, не руины,
        /// проходимость 10, стройка разрешена. Возвращает -1, если травы в конфиге нет.
        /// </summary>
        public static int GrassBiome(BiomeMap map)
        {
            if (map == null || map.biomeDefs == null) return -1;

            var defs = map.biomeDefs;

            for (int i = 0; i < defs.Length; i++)
            {
                var d = defs[i];
                if (d == null || string.IsNullOrEmpty(d.name)) continue;

                string n = d.name.ToLowerInvariant();
                if (n.Contains("grass") || n.Contains("трав")) return i;
            }

            for (int i = 0; i < defs.Length; i++)
            {
                var d = defs[i];
                if (d == null || d.resource != null || d.isRuin) continue;
                if (!d.buildable || d.passability < 10) continue;
                return i;
            }

            return -1;
        }

        /// <summary>Клетка становится травой: биом, запас и флаги ресурса сбрасываются (пишем в MapState — P3).</summary>
        public static bool ClearToGrass(MapState map, int x, int y)
            => ClearToGrass(map, x, y, GrassBiome(map != null ? map.biomeMap : null));

        private static bool ClearToGrass(MapState map, int x, int y, int grass)
        {
            if (map == null || grass < 0 || !map.InBounds(x, y)) return false;

            var tile = map.Get(x, y);
            bool wasGrass = map.biome[x, y] == grass && tile.stock == 0 && !tile.hasResource;
            if (wasGrass) return false;

            map.SetBiome(x, y, grass);
            map.SetStock(x, y, 0);

            tile.hasResource = false;
            tile.depleted = false;
            tile.accumulatedDamage = 0;
            return true;
        }

        /// <summary>
        /// Клетка исчерпана до конца: биом становится вырубкой (isClearing).
        /// Возвращает false, если в конфиге нет биома с флагом isClearing.
        /// </summary>
        public static bool DepleteToClearing(MapState map, int x, int y)
        {
            if (map == null || !map.InBounds(x, y)) return false;
            if (map.biomeDefs == null) return false;

            int clearing = -1;
            for (int i = 0; i < map.biomeDefs.Length; i++)
                if (map.biomeDefs[i] != null && map.biomeDefs[i].isClearing) { clearing = i; break; }

            if (clearing < 0) return false;

            map.SetBiome(x, y, clearing);
            return true;
        }

        /// <summary>Дороги укладываются по траве (GDD §5.1): биом под каждым дорожным тайлом — нейтральный.</summary>
        public static int PaveRoads(MapState map)
        {
            if (map == null || map.roadMap == null || map.roadMap.isRoad == null) return 0;

            int grass = GrassBiome(map.biomeMap);
            if (grass < 0) return 0;

            int paved = 0;
            for (int x = 0; x < map.sizeX; x++)
            {
                for (int y = 0; y < map.sizeY; y++)
                {
                    if (!map.roadMap.isRoad[x, y]) continue;
                    if (ClearToGrass(map, x, y, grass)) paved++;
                }
            }

            return paved;
        }

        /// <summary>Ресурс клетки: у руин — свой (из стоимости здания), иначе ресурс биома (GDD §8.5).</summary>
        public static ResourceId? ResourceOf(BiomeMap map, TileState tile)
        {
            if (tile == null) return null;
            if (tile.hasResource) return tile.resource;
            if (map == null || map.biomeDefs == null) return null;
            if (tile.biome < 0 || tile.biome >= map.biomeDefs.Length) return null;

            var def = map.biomeDefs[tile.biome];
            return def != null ? def.resource : null;
        }

        public static int Distance(GridPos a, GridPos b)
            => System.Math.Abs(a.x - b.x) + System.Math.Abs(a.y - b.y);
    }
}
