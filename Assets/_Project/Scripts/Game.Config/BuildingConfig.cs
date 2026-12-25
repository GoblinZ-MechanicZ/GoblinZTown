using System;
using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    [CreateAssetMenu(fileName = "BuildingConfig", menuName = "GorodTD/Building")]
    public sealed class BuildingConfig : ScriptableObject
    {
        [Tooltip("Номер здания в каталоге. Вручную не заполняйте: BuildingCatalog проставляет id по порядку списка (ратуша 0 … стена 8).")]
        public int id;

        [Tooltip("Название в интерфейсе. Рекомендовано: Ратуша, Склад, Хижина, Лесопилка, Каменоломня, Ферма, Казарма, Башня, Стена.")]
        public string displayName = "Building";

        [Tooltip("Ратуша. Ровно у одного здания в каталоге, иначе Bootstrap выключится с ошибкой. Рекомендовано: true только у Ратуши.")]
        public bool isTownHall;

        [Header("Категория и прочность")]
        [Tooltip("Категория для интерфейса и фильтров. Рекомендовано: Ратуша и Склад — Storage, Хижина — Housing, Лесопилка, Каменоломня и Ферма — Production, Казарма — Military, Башня и Стена — Defense.")]
        public BuildingCategory category = BuildingCategory.Production;

        [Tooltip("Прочность здания. Рекомендовано: Ратуша 200, Склад 80, Хижина 60, Лесопилка 70, Каменоломня 70, Ферма 60, Казарма 90, Башня 120, Стена 150.")]
        public int maxHp = 100;

        [Tooltip("Сколько секунд показывается кадр разрушения до удаления здания. Рекомендовано: 0.5.")]
        public float destructionTime = 0.5f;

        [Tooltip("Сколько прочности в секунду восстанавливает ремонтник. Рекомендовано: 10.")]
        public int repairSpeed = 10;

        [Header("Производство")]
        [Tooltip("Timer — работник внутри и раз в productionTime выдаёт продукт. Gather — работник ходит к ресурсу на карте. None — здание ничего не производит. Рекомендовано: Хижина, Ферма, Казарма — Timer; Лесопилка и Каменоломня — Gather; Ратуша, Склад, Башня, Стена — None.")]
        public ProductionMode productionMode = ProductionMode.None;

        [Tooltip("Включает поле «что производит». В конфиге нет null, поэтому «ничего» = выключенный флаг. Рекомендовано: true у Ратуши, Склада, Лесопилки, Каменоломни и Фермы.")]
        public bool hasProducedResource;

        [Tooltip("Что производит или хранит здание. Для склада это тип хранения, и он ровно один. Рекомендовано: Ратуша Gold, Склад Wood, Лесопилка Wood, Каменоломня Stone, Ферма Food.")]
        public ResourceId producedResource;

        [Tooltip("Включает поле «кого производит». Рекомендовано: true у Хижины и Казармы.")]
        public bool hasProducedUnit;

        [Tooltip("Какого юнита производит здание. Рекомендовано: Хижина Resident, Казарма Warrior.")]
        public ProfessionId producedUnit;

        [Tooltip("Стоимость постройки: пары ресурс-количество, проверяются целиком. Рекомендовано: Склад Wood 10; Хижина Wood 15; Лесопилка Wood 20; Каменоломня Wood 20 + Stone 5; Ферма Wood 15; Казарма Wood 30 + Stone 20; Башня Stone 25 + Wood 10; Стена Stone 10. У Ратуши пусто — её ставит код.")]
        public List<ResourceAmount> buildCost = new List<ResourceAmount>();

        [Tooltip("Расход за один цикл производства. Рекомендовано: только Казарма — Gold 5; у остальных пусто.")]
        public List<ResourceAmount> productionCost = new List<ResourceAmount>();

        [Tooltip("Работник исчезает по завершении цикла, вместо него появляется юнит. Рекомендовано: true только у Казармы.")]
        public bool consumesWorker;

        [Tooltip("Останавливать здание после выпуска одного юнита: работник остаётся свободным, " +
                 "здание переходит в Idle и требует повторного запуска. Казарме не нужно — там " +
                 "работник расходуется сам. Рекомендовано: true у Хижины.")]
        public bool stopAfterProducedUnit;

        /// <summary>
        /// Тратится ли работник по завершении цикла. Основной флаг — consumesWorker,
        /// но забытая галочка у здания, которое производит воина, превращает его
        /// в бесконечный конвейер: работник остаётся, цикл повторяется.
        /// Поэтому производство любого юнита, кроме жителя, тратит работника.
        /// Хижина (producedUnit = Resident) остаётся исключением по §12.1.
        /// </summary>
        public bool ConsumesWorkerEffective =>
            consumesWorker || (hasProducedUnit && producedUnit != ProfessionId.Resident);

        private void OnValidate()
        {
            if (hasProducedUnit && producedUnit != ProfessionId.Resident && !consumesWorker)
            {
                Debug.LogWarning($"[Конфиг] «{displayName}»: производит юнита, но consumesWorker выключен — " +
                                 "считаем включённым, иначе здание работает без остановки.");
            }
        }


        [Tooltip("Длительность цикла в секундах: для Timer — производство, для Gather — один рейс за ресурсом. Рекомендовано: Хижина 20, Ферма 8, Казарма 15, добывающие 5.")]
        public float productionTime = 5f;

        [Tooltip("Лимит накопления продукции. У Ратуши это фактический лимит казны. Рекомендовано: Ратуша 2000, Склад 300, Лесопилка и Каменоломня 100, Ферма 60, остальные 50.")]
        public int maxStock = 50;

        [Header("Работник")]
        [Tooltip("Нужен ли зданию работник. Без этого флага запуск отвечает «Зданию не нужен работник». Рекомендовано: true у Хижины, Лесопилки, Каменоломни, Фермы, Казармы и Башни.")]
        public bool hasWorkerProfession;

        [Tooltip("Кто именно нужен зданию. Рекомендовано: Resident у Хижины, добывающих, Фермы и Казармы; Watchman у Башни.")]
        public ProfessionId workerProfession;

        [Header("Работник в здании")]
        [Tooltip("Скрывать работника, пока он работает в здании: юнит стоит на клетке здания и работает по его заявке " +
                 "(производство Timer — состояние Working; дозорный в башне — attackRequiresWorker). " +
                 "Ремонт не учитывается — ремонтник остаётся виден. Рекомендовано: true у Хижины, Фермы, Казармы и Башни.")]
        public bool hideWorkerInside;

        [Header("Добыча")]
        [Tooltip("Здание добывает ресурс с карты, а не производит его внутри. Рекомендовано: true у Лесопилки и Каменоломни.")]
        public bool hasGatherResource;

        [Tooltip("Какой ресурс добывает здание. Рекомендовано: Лесопилка Wood, Каменоломня Stone.")]
        public ResourceId gatherResource;

        [Tooltip("Включает радиус добычи. Рекомендовано: true у Лесопилки и Каменоломни.")]
        public bool hasMaxResourceRange;

        [Tooltip("Радиус рейса за ресурсом; он же проверяет, есть ли что добывать рядом, при постановке здания. Рекомендовано: 4 у добывающих, 6 по умолчанию.")]
        public int maxResourceRange = 6;

        [Tooltip("Ограничение по расстоянию до ратуши. Рекомендовано: false; включайте, если нужно запирать застройку у центра.")]
        public bool hasMaxDistanceFromTownHall;

        [Tooltip("Максимальное расстояние от ратуши в тайлах; 0 — без ограничения. Рекомендовано: 0. Не путать с maxResourceRange: это запрет постройки, а не радиус добычи.")]
        public int maxDistanceFromTownHall;

        [Tooltip("Индексы биомов, где разрешена постройка: 0 вода, 1 песок, 2 трава, 3 лес, 4 горы, 5 руины. Пусто — везде, где биом buildable. Рекомендовано: Лесопилка 3, Каменоломня 4, остальные пусто.")]
        public List<int> allowedBiomes = new List<int>();

        [Tooltip("Собирать ресурс клетки при постройке. Если true и здание поставлено на ресурсный тайл (лес, горы), запас этой клетки уходит в хранилище. Если false — ресурс под зданием просто пропадает. Рекомендовано: true у Лесопилки и Каменоломни.")]
        public bool harvestOnBuild;

        [Header("Оборона")]
        [Tooltip("Урон за выстрел; 0 — здание не атакует. Рекомендовано: Башня 3, остальные 0.")]
        public int attackDamage;

        [Tooltip("Дальность атаки в тайлах. Рекомендовано: Башня 4.")]
        public float attackRange = 4f;

        [Tooltip("Пауза между выстрелами, секунды. Рекомендовано: 1.")]
        public float attackCooldown = 1f;

        [Tooltip("Радиус обнаружения цели. Рекомендовано: Башня 5; у неатакующих зданий не используется.")]
        public int visionRange = 4;

        [Tooltip("Стреляет только когда работник стоит на клетке здания. Рекомендовано: true у Башни (дозорный внутри).")]
        public bool attackRequiresWorker;

        [Tooltip("Стена: только прочность, без работника, производства и атаки. Состояние «в работе» для неё невозможно. Рекомендовано: true только у Стены.")]
        public bool isWall;

        [Header("Прокачка")]
        [Tooltip("Задел под прокачку зданий; в текущей версии механика не реализована. Рекомендовано: false.")]
        public bool hasUpgrade;

        [Tooltip("id здания следующего уровня. Рекомендовано: -1 (перехода нет).")]
        public int upgradeTo = -1;

        [Tooltip("Стоимость перехода на следующий уровень. Апгрейд считается заданным только при upgradeTo не меньше 0 и непустом списке. Рекомендовано: пусто.")]
        public List<ResourceAmount> upgradeCost = new List<ResourceAmount>();

        public bool HasUpgrade => hasUpgrade && upgradeTo >= 0 && upgradeCost != null && upgradeCost.Count > 0;
    }
}
