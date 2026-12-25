using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    [CreateAssetMenu(fileName = "ConfigRoot", menuName = "GorodTD/Config Root")]
    public sealed class ConfigRoot : ScriptableObject
    {
        [Header("Пять конфигов (P1: неизменяемы в рантайме)")]
        [Tooltip("Параметры генерации карты: размеры, шум, пороги биомов. Рекомендовано: 64×64, noiseScale 0.08, step 0.1.")]
        public MapGenConfig mapGenConfig;

        [Tooltip("Дороги: сколько входов в долину и сколько стоит проход по каждому биому. Рекомендовано: 2 входа.")]
        public RoadConfig roadConfig;

        [Tooltip("Вид: размеры тайла в мировых единицах. Рекомендовано: 1 × 0.5 (изометрия 2:1).")]
        public ViewConfig viewConfig;

        [Tooltip("Правила партии: победа, стартовый запас, голод, патруль, волны. Рекомендовано: цель 1000 золота, 6 жителей на старте.")]
        public RuleConfig ruleConfig;

        [Tooltip("Экономика: содержание армии, налог с цикла, подбор лута. Рекомендовано: содержание раз в 30 с, налог 1 золото за цикл.")]
        public EconomyConfig economyConfig;

        [Header("Каталоги")]
        [Tooltip("Справочник ресурсов: где каждый ресурс хранится. Можно оставить пустым — тогда камень, дерево и еда считаются через пул, золото через ратушу. Рекомендовано: четыре записи, где Gold — TownHall, остальные — Pool.")]
        public ResourceConfig resourceConfig;

        [Tooltip("Единый конфиг профессии, если не заполнен массив professions. Рекомендовано: заполнить массив из трёх записей и оставить это поле пустым.")]
        public ProfessionConfig professionConfig;

        [Tooltip("Девять зданий в порядке ратуша → стена. Порядок задаёт id и попадает в клетки карты, поэтому после первой партии его не меняют.")]
        public List<BuildingConfig> buildings = new List<BuildingConfig>();

        [Tooltip("Шесть биомов строго в порядке: вода, песок, трава, лес, горы, руины. Номер биома = позиция в списке = индекс в thresholds и roadCostByBiome.")]
        public List<BiomeConfig> biomes = new List<BiomeConfig>();

        [Tooltip("Спрайты дорог. Необязателен: без него Bootstrap рисует коричневые ромбы.")]
        public RoadSpriteConfig roadSpriteConfig;

        [Tooltip("Оформление HUD: фоны, иконки ресурсов и зданий, кнопки, размеры и цвета. Пусто — однотонные плашки.")]
        public HudConfig hudConfig;

        [Tooltip("Звуки (ред. 36): GBS, клики по тайлам, статусы зданий и юнитов, бой, лут, предупреждения. " +
                 "Пусто — звука нет. Ассет создаётся: Create → GorodTD/Sound Config.")]
        public SoundConfig soundConfig;

        [Tooltip("Коровы (ред. 45): пища на корову (5), радиусы появления и прогулки, кадры «гуляет» и «ждёт». " +
                 "Пусто — берутся встроенные значения по умолчанию. Ассет: Create → GorodTD/Cow Config.")]
        public CowConfig cowConfig;

        [Header("Профессии")]
        [Tooltip("Четыре профессии по индексу ProfessionId: 0 житель, 1 воин, 2 дозорный, 3 лучник. " +
                 "Пустой или короткий массив добирается профессией по умолчанию; для лучника при отсутствии записи создаётся встроенный пресет.")]
        public ProfessionConfig[] professions;

        [Tooltip("Профессия врага: используется для волн. Рекомендовано: отдельный ассет с isCombat = true, upkeepFood 0 и canWork = false.")]
        public ProfessionConfig enemyProfession;

        /// <summary>Настройки профессии: массив, иначе единый professionConfig.</summary>
        public ProfessionConfig Profession(ProfessionId id)
        {
            if (professions == null) return professionConfig;

            int i = (int)id;
            if (i >= 0 && i < professions.Length && professions[i] != null)
                return professions[i];

            return professionConfig;
        }

        /// <summary>Преобразование ассетов биомов в данные для генератора.</summary>
        public BiomeDef[] ToBiomeDefs()
        {
            int count = biomes != null ? biomes.Count : 0;
            var list = new BiomeDef[count];

            for (int i = 0; i < count; i++)
            {
                var b = biomes[i];
                if (b == null)
                {
                    list[i] = new BiomeDef { id = i, name = $"Biome{i}", buildable = false };
                    continue;
                }

                list[i] = new BiomeDef
                {
                    id = i,
                    name = b.name,
                    resource = b.hasResource ? b.resource : (ResourceId?)null,
                    durability = b.hasResource ? b.durability : -1,
                    resourceWeight = b.resourceWeight,
                    passability = b.passability,
                    buildable = b.buildable,
                    isRuin = b.isRuin,
                    isClearing = b.isClearing
                };

                // Инвариант: если в биоме можно строить, он обязан быть проходимым.
                // Иначе лесопилка в лесу или каменоломня в горах оказываются в клетке,
                // куда рабочий не может войти, и добыча не запускается никогда.
                // Правится не ассет, а копия данных для генератора (P1).
                if (list[i].buildable && list[i].passability <= 1)
                {
                    list[i].passability = 2;
                    Debug.LogWarning($"[ConfigRoot] Биом «{b.name}»: buildable = true при passability = {b.passability}. " +
                                     "Проходимость поднята до 2, иначе рабочие не смогут войти в здание на этом биоме. " +
                                     "Поставьте лесу 7, горам 3, либо снимите галочку Buildable.");
                }
            }

            return list;
        }

        public const int ProfessionCount = 4;

        public ProfessionConfig[] BuildProfessionTable(ProfessionConfig[] overrideTable)
        {
            var table = new ProfessionConfig[ProfessionCount];

            for (int i = 0; i < ProfessionCount; i++)
            {
                if (overrideTable != null && i < overrideTable.Length && overrideTable[i] != null)
                {
                    table[i] = overrideTable[i];
                    continue;
                }

                if (professions != null && i < professions.Length && professions[i] != null)
                {
                    table[i] = professions[i];
                    continue;
                }

                if (i < 3)
                {
                    table[i] = professionConfig;
                    continue;
                }

                // Лучник (ред. 28): если в ассетах нет отдельной записи, игра не падает
                // и лучник получает рабочий пресет. Настраивается в ProfessionConfig.
                table[i] = CreateArcherFallback();
            }

            return table;
        }

        private static ProfessionConfig CreateArcherFallback()
        {
            var cfg = ScriptableObject.CreateInstance<ProfessionConfig>();
            cfg.name = "Лучник";
            cfg.canWork = false;
            cfg.isCombat = true;
            cfg.maxHp = 9;
            cfg.moveSpeed = 2f;
            cfg.visionRange = 5;
            cfg.patrolRadius = 3;
            cfg.attackDamage = 2;
            cfg.attackRange = 3f;
            cfg.attackCooldown = 1.2f;
            cfg.upkeepFood = 1;
            cfg.upkeepGold = 1;
            cfg.goldPocketFraction = 0.5f;
            return cfg;
        }
    }
}
