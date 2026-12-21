using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    [CreateAssetMenu(fileName = "EconomyConfig", menuName = "GorodTD/Economy Config")]
    public sealed class EconomyConfig : ScriptableObject
    {
        [Tooltip("Как часто списывается содержание армии, секунды. Рекомендовано: 30.")]
        public float upkeepInterval = 30f;

        [Tooltip("Налог золотом с одного завершённого рабочего цикла. Рекомендовано: 1.")]
        public int goldPerWorkerCycle = 1;

        [Tooltip("Радиус, в котором свободный житель подбирает лут, если «Собирать любой лут» выключено. Рекомендовано: 1.")]
        public int lootPickupRadius = 1;

        [Tooltip("Свободные жители идут за любым лутом на карте: и с врагов, и из погибших товарищей. Рекомендовано: true.")]
        public bool lootPickupAnywhere = true;

        [Tooltip("Время жизни лута на земле, секунды; 0 — не исчезает. Рекомендовано: 0.")]
        public float lootLifetime = 0f;

        [Tooltip("Кто гибнет первым при нехватке еды. Рекомендовано: FreeResident → Worker → Warrior → Watchman (свободный житель, работник, воин, дозорный).")]
        public UnitCategory[] starvationOrder =
        {
            UnitCategory.FreeResident,
            UnitCategory.Worker,
            UnitCategory.Warrior,
            UnitCategory.Watchman
        };

        [Tooltip("Сколько единиц каждого ресурса держит общий пул: пока в нём есть место, " +
                 "ресурс несут в ратушу, затем — в профильный склад. Рекомендовано: 20.")]
        [Range(1, 200)] public int poolCapacity = 20;

        [Header("Голод по циклам (ред. 26)")]
        [Tooltip("Считать голод по циклам: недокормленный получает +1 цикл голода, на пороге умирает. " +
                 "Выключено — прежнее поведение: один покойник за цикл из starvationOrder. Рекомендовано: true.")]
        public bool hungerEnabled = true;

        [Tooltip("Сколько циклов без еды выдерживает юнит, прежде чем умереть. Рекомендовано: 4 (1 — голоден, 2 — истощён, 3 — каннибал).")]
        [Range(1, 10)] public int hungerCyclesToDeath = 4;

        [Tooltip("На сколько падает скорость работы и хода за каждый цикл голода (0.25 = -25 %). Рекомендовано: 0.25.")]
        [Range(0f, 0.9f)] public float hungerWorkPenalty = 0.25f;

        [Tooltip("Нижняя граница эффективности голодного (0.5 = -50 %). Рекомендовано: 0.5.")]
        [Range(0.1f, 1f)] public float hungerMinEfficiency = 0.5f;

        [Tooltip("Голодный съедает еду-лут с земли на месте, не донося её в склад. Рекомендовано: true.")]
        public bool hungerEatLoot = true;

        [Tooltip("С какого цикла голода юнит ест лут-еду с земли. Рекомендовано: 1.")]
        [Range(1, 9)] public int hungerEatLootFromLevel = 1;

        [Tooltip("Голодный нападает на своих (плашка «каннибал»). Рекомендовано: true; снять галочку — не нападает.")]
        public bool hungerAttackAllies = true;

        [Tooltip("С какого цикла голода юнит нападает на своих и над ним плашка «каннибал». Рекомендовано: 3.")]
        [Range(1, 9)] public int hungerAttackAlliesFromLevel = 3;

        [Header("Надписи голода над юнитом (ред. 26)")]
        [Tooltip("Показывать над юнитом плашку голода: ширина — половина тайла, чёрный текст на красном фоне. Рекомендовано: true.")]
        public bool showHungerLabels = true;

        [Tooltip("С какого цикла голода плашка «истощён» (раньше — «голоден»; с hungerAttackAlliesFromLevel — «каннибал»). Рекомендовано: 2.")]
        [Range(1, 9)] public int hungerStarvedFromLevel = 2;

        [Tooltip("Текст плашки: юнит голоден. Рекомендовано: голоден.")]
        public string hungerHungryText = "голоден";
        [Tooltip("Текст плашки: юнит истощён. Рекомендовано: истощен.")]
        public string hungerStarvedText = "истощен";
        [Tooltip("Текст плашки: юнит готов напасть на своих. Рекомендовано: каннибал.")]
        public string hungerCannibalText = "каннибал";
    }
}
