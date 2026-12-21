using System;
using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    [CreateAssetMenu(fileName = "BiomeConfig", menuName = "GorodTD/Biome")]
    public sealed class BiomeConfig : ScriptableObject
    {
        // new: поле осознанно скрывает Object.name, иначе компилятор даёт CS0108.
        [Tooltip("Имя биома для инспектора и отладки. Рекомендовано: Вода, Песок, Трава, Лес, Горы, Руины — строго в этом порядке: номер биома = позиция в списке.")]
        public new string name = "Biome";

        [Tooltip("Добывается ли ресурс на клетках этого биома. Рекомендовано: true только у Леса и Гор, у остальных false.")]
        public bool hasResource;

        [Tooltip("Какой ресурс даёт биом. Рекомендовано: Лес — Wood, Горы — Stone. У биомов без ресурса значение не используется.")]
        public ResourceId resource;

        [Tooltip("Сколько единиц ресурса в одной клетке. Рекомендовано: Лес 12, Горы 15. У биомов без ресурса не используется.")]
        public int durability = 20;

        [Tooltip("Сколько урона нужно, чтобы снять одну единицу ресурса. Рекомендовано: 10. При 10 и уроне жителя 1 единица добывается примерно за 5 секунд.")]
        public int resourceWeight = 10;

        [Range(1, 10)]
        [Tooltip("Проходимость 1…10: 1 — непроходимо, 10 — свободно. Рекомендовано: Вода 1, Песок 8, Трава 10, Лес 7, Горы 3, Руины 6.")]
        public int passability = 10;

        [Tooltip("Разрешена ли постройка в этом биоме. Рекомендовано: false у Воды и Гор, true у Песка, Травы, Леса и Руин.")]
        public bool buildable = true;

        [Tooltip("Признак биома руин: сюда превращается клетка разрушенного здания. Ровно у одного биома, иначе Bootstrap не запустится. Рекомендовано: true только у Руин.")]
        public bool isRuin;

        [Tooltip("Признак поляны: сюда превращается выработанная клетка леса или гор. Ровно у одного биома. Рекомендовано: true только у Травы.")]
        public bool isClearing;
    }
}
