using System;
using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    /// <summary>
    /// Вариант врага в волне (ред. 38): профессия, профиль характеристик и вероятность появления.
    /// Пока вариант один; список в RuleConfig.enemyVariants готов к нескольким.
    /// </summary>
    [Serializable]
    public sealed class EnemyVariant
    {
        [Tooltip("Подпись для инспектора; в игре не используется.")]
        public string name = "Враг";

        [Tooltip("Профессия: поведение (воин бьёт, лучник стреляет), спрайт и анимации.")]
        public ProfessionId profession = ProfessionId.Warrior;

        [Tooltip("Характеристики врага: здоровье, урон, скорость, содержание. Пусто — ConfigRoot.enemyProfession.")]
        public ProfessionConfig stats;

        [Tooltip("Вероятность появления в волне (вес): доли всех вариантов приводятся к 100 % — " +
                 "1 и 3 дают 25 % и 75 %.")]
        [Min(0f)]
        public float probability = 1f;
    }

    [CreateAssetMenu(fileName = "RuleConfig", menuName = "GorodTD/Rules")]
    public sealed class RuleConfig : ScriptableObject
    {
        [Header("Победа и поражение")]
        [Tooltip("Сколько золота должно накопиться в казне ратуши для победы. Рекомендовано: 1000.")]
        public int winGoldTarget = 1000;

        [Tooltip("Поражение при разрушении ратуши. Рекомендовано: true.")]
        public bool loseOnTownHallDestroyed = true;

        [Header("Старт")]
        [Tooltip("Стартовый запас ресурсов. Рекомендовано: Wood 50, Stone 30, Food 20; золото из этого списка сразу попадает в казну ратуши.")]
        public List<ResourceAmount> startingResources = new List<ResourceAmount>();

        [Tooltip("Сколько жителей появляется у ратуши на старте. Рекомендовано: 6.")]
        public int startingUnitCount = 6;

        [Tooltip("Профессия воина для стартовых отрядов. В текущей версии не используется: стартовые юниты создаются только жителями. Рекомендовано: Warrior.")]
        public ProfessionId startingWarriorProfession = ProfessionId.Warrior;

        [Header("Голод")]
        [Tooltip("Людоедство: смерть юнита даёт еду. Рекомендовано: false.")]
        public bool cannibal = false;

        [Tooltip("Задержка перед появлением еды с трупа, секунды. Рекомендовано: 2.")]
        public float cannibalLootDelay = 2f;

        [Tooltip("Сколько еды даёт один труп. Ниже 5 не опускается: правило из теста. Рекомендовано: 5.")]
        public int cannibalFoodAmount = 5;

        [Header("Мародёрство и лут")]
        [Tooltip("Сколько золота враг несёт в кармане: при гибели выпадает лутом. Золото своих бойцов даёт goldPocketFraction. Рекомендовано: 2.")]
        public int enemyPocketGold = 2;

        [Tooltip("Через сколько секунд после смерти юнита лут становится виден и доступен для подбора. Рекомендовано: 3.")]
        public float lootAppearDelay = 3f;

        [Header("Тревога и мобилизация")]
        [Tooltip("Радиус тревоги вокруг ратуши, тайлы: враг внутри включает «База атакована». Рекомендовано: 8.")]
        public int alarmRadius = 8;

        [Tooltip("Сколько секунд тревога держится после последнего врага рядом, чтобы кнопка не мигала на каждой волне. Рекомендовано: 3.")]
        public float alarmCooldown = 3f;

        [Tooltip("Радиус поиска цели мобилизованным жителем, тайлы. Рекомендовано: 12.")]
        public int mobilizeRadius = 12;

        [Tooltip("Перезарядка кнопки «Мобилизация», секунды. Рекомендовано: 60.")]
        public float mobilizeCooldown = 60f;

        [Tooltip("Возвращать ли жителя на прежнее здание после отбоя. Рекомендовано: false: мобилизация должна чего-то стоить.")]
        public bool mobilizeReturnToWork = false;

        [Header("Поведение")]
        [Tooltip("Радиус области патруля в тайлах: ромб по манхэттенскому расстоянию, без клеток периметра. Рекомендовано: 3.")]
        public int patrolRadius = 3;

        [Tooltip("Радиус привязки бойца к казарме: без приказа патруля боец не отходит от казармы дальше, тайлы. Рекомендовано: 3.")]
        public int barracksLeashRadius = 3;

        [Tooltip("Пауза в каждой клетке патруля, секунды. Рекомендовано: 0.5.")]
        public float patrolPause = 0.5f;

        [Tooltip("Множитель запаса руин: floor(random(0, количество ресурса в стоимости здания × множитель)). Рекомендовано: 1.")]
        public float ruinYieldMax = 1f;

        [Tooltip("На сколько тайлов враг ищет обход стены, прежде чем начать её ломать. Рекомендовано: 4.")]
        public int wallDetourMaxTiles = 4;

        [Tooltip("Враг рубит лес, если тот перекрывает путь. false — лес непроходим и не рубится: " +
                 "враг обходит его, как гору (ред. 24). Рекомендовано: false.")]
        public bool enemyChopsForest = false;

        [Tooltip("Сколько попыток генерации карты делается до перехода на резервную карту. Рекомендовано: 5.")]
        public int maxGenerationAttempts = 5;

        [Tooltip("Частота тика симуляции, герц. Рекомендовано: 10.")]
        public int tickRate = 10;

        [Tooltip("Считать золото, заработанное за партию (для статистики). Рекомендовано: false.")]
        public bool trackLifetimeGold = false;

        [Header("Волны")]
        [Tooltip("Задержка до первой волны врагов, секунды. Рекомендовано: 60.")]
        public float firstWaveDelay = 60f;

        [Tooltip("Время между волнами, секунды: отсчёт от последнего врага предыдущей волны. Рекомендовано: 45.")]
        public float waveInterval = 45f;

        [Tooltip("Базовое число врагов в первой волне. Рекомендовано: 3.")]
        public int waveBaseCount = 3;

        [Tooltip("Прирост числа врагов за каждую следующую волну. Рекомендовано: 2.")]
        public int waveCountGrowth = 2;

        [Tooltip("Разброс момента появления врагов внутри одной волны, секунды. Рекомендовано: 0.6.")]
        public float waveSpawnStagger = 0.6f;

        [Tooltip("Варианты врагов в волне и вероятность каждого. Пусто — один враг по умолчанию: " +
                 "ProfessionId.Warrior с характеристиками ConfigRoot.enemyProfession.")]
        public List<EnemyVariant> enemyVariants = new List<EnemyVariant>();

        /// <summary>Сумма вероятностей (весов) вариантов врагов; 0 — вариантов нет.</summary>
        public float EnemyWeightTotal()
        {
            if (enemyVariants == null) return 0f;

            float sum = 0f;
            for (int i = 0; i < enemyVariants.Count; i++)
            {
                var v = enemyVariants[i];
                if (v != null && v.probability > 0f) sum += v.probability;
            }

            return sum;
        }

        /// <summary>
        /// Номер варианта врага по жребию roll в [0, 1) (например, Random.value).
        /// Список пуст или все вероятности 0 — -1: враг по умолчанию (ProfessionId.Warrior,
        /// ConfigRoot.enemyProfession).
        /// </summary>
        public int PickEnemyVariant(float roll)
        {
            float total = EnemyWeightTotal();
            if (total <= 0f) return -1;

            float target = Mathf.Clamp01(roll) * total;
            float sum = 0f;

            for (int i = 0; i < enemyVariants.Count; i++)
            {
                var v = enemyVariants[i];
                if (v == null || v.probability <= 0f) continue;

                sum += v.probability;
                if (target < sum) return i;
            }

            // roll на самой границе суммы — берём последний вариант с ненулевой вероятностью.
            for (int i = enemyVariants.Count - 1; i >= 0; i--)
                if (enemyVariants[i] != null && enemyVariants[i].probability > 0f) return i;

            return -1;
        }
    }
}
