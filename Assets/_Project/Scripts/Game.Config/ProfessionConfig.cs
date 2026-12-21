using System;
using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    [CreateAssetMenu(fileName = "ProfessionConfig", menuName = "GorodTD/Profession")]
    public sealed class ProfessionConfig : ScriptableObject
    {
        // new: поле осознанно скрывает Object.name, иначе компилятор даёт CS0108.
        [Tooltip("Имя профессии для инспектора. Рекомендовано: Житель, Воин, Дозорный, Враг.")]
        public new string name = "Profession";

        [Tooltip("Может ли профессия работать в зданиях и добывать ресурс. Рекомендовано: true только у Жителя; у Воина, Дозорного и Врага false.")]
        public bool canWork;

        [Tooltip("Боевая ли профессия: участвует в бою, платит содержание и гибнет от голода последней. Рекомендовано: true у Воина, Дозорного и Врага; false у Жителя.")]
        public bool isCombat;

        [Tooltip("Прочность юнита. Рекомендовано: Житель 10, Воин 14, Дозорный 12, Враг 10.")]
        public int maxHp = 10;

        [Tooltip("Скорость перемещения, тайлов в секунду. Рекомендовано: Житель 2, Воин 2.2, Дозорный 2, Враг 1.8.")]
        public float moveSpeed = 2f;

        [Tooltip("Радиус обнаружения цели в тайлах. Рекомендовано: Житель 3, Воин 4, Дозорный 5, Враг 4.")]
        public int visionRange = 3;

        [Tooltip("Радиус области патруля для этой профессии, тайлы. 0 — взять RuleConfig.patrolRadius. Рекомендовано: Воин 3, Дозорный 2.")]
        public int patrolRadius = 3;

        [Tooltip("Урон за удар; у жителя это ещё и скорость добычи. 0 — не атакует. Рекомендовано: Житель 1, Воин 3, Дозорный 2, Враг 2.")]
        public int attackDamage = 0;

        [Tooltip("Дальность атаки в тайлах. Рекомендовано: Житель 1, Воин 1.2, Дозорный 2.5, Враг 1.")]
        public float attackRange = 1f;

        [Tooltip("Пауза между ударами, секунды. Рекомендовано: Житель 1, Воин 1, Дозорный 1.2, Враг 1.2.")]
        public float attackCooldown = 1f;

        [Tooltip("Сколько еды съедает за цикл содержания. Рекомендовано: Житель 1, Воин 1, Дозорный 1, Враг 0.")]
        public int upkeepFood = 1;

        [Tooltip("Жалование золотом за цикл; если в казне не хватает, юнит дезертирует. Рекомендовано: Воин 1, остальные 0.")]
        public int upkeepGold = 0;

        [Range(0f, 1f)]
        [Tooltip("Доля налога, которую юнит несёт в кармане: при смерти она выпадает лутом. Рекомендовано: Житель 0, Воин 0.5, Дозорный 0.3, Враг 0.5.")]
        public float goldPocketFraction = 0f;
    }
}
