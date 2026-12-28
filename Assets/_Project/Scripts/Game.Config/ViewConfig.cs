using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    [CreateAssetMenu(fileName = "ViewConfig", menuName = "GorodTD/View Config")]
    public sealed class ViewConfig : ScriptableObject
    {
        [Tooltip("Ширина тайла в мировых единицах. Рекомендовано: 1.")]
        public float tileWidth = 1f;

        [Tooltip("Высота ромба при ширине 1. 0.5 — классическая изометрия 2:1. Рекомендовано: 0.5.")]
        public float tileHeight = 0.5f;

        [Tooltip("Сдвиг по Z между слоями. В текущей версии не используется: порядок задаётся sortingOrder. Рекомендовано: 0.01.")]
        public float zOffsetPerLayer = 0.01f;

        [Tooltip("Период анимации вида. В текущей версии не используется: кадры в секунду задаются в сетах анимации. Рекомендовано: 0.2.")]
        public float animFrameTime = 0.2f;

        [Tooltip("Синхронизация фазы анимации у всех объектов. В текущей версии не используется. Рекомендовано: true.")]
        public bool animSync = true;

        [Tooltip("Порядок отрисовки. В текущей версии не используется: сортировка считается по (x + y). Рекомендовано: SumXY.")]
        public SortMode sortMode = SortMode.SumXY;

        [Tooltip("Ред. 48: правило выбора варианта тайла из набора биома (MapViewSystem.biomeTileVariants). " +
                 "Hash — у клетки всегда один вариант, Random — случайный при каждом обновлении тайла, " +
                 "AllFirst — всегда первый вариант. У биома один спрайт — правило ни на что не влияет. Рекомендовано: Hash.")]
        public TileVariantRule tileVariantRule = TileVariantRule.Hash;

        [Tooltip("Свободные жители бродят по карте, пока нет приказа. Рекомендовано: true.")]
        public bool freeWander = true;

        [Tooltip("Метка набора дорожных спрайтов. В текущей версии не используется. Рекомендовано: Default.")]
        public string roadSpriteSetId = "Default";

        [Tooltip("Размер чанка сетки. В текущей версии не используется. Рекомендовано: 16.")]
        public int chunkSize = 16;

        [Header("Здания")]
        [Tooltip("Умножать спрайт здания на цвет категории (MapViewSystem.TintFor). Выключено — " +
                 "спрайты рисуются в исходных цветах. Рекомендовано: false.")]
        public bool tintBuildingsByCategory = false;

        [Tooltip("Проигрывать кадры зданий из BuildingAnimationLibrary (покой/работа/повреждение). " +
                 "Нет библиотеки или кадров — работает статичный спрайт. Рекомендовано: true.")]
        public bool animateBuildings = true;

        [Header("Флаги на карте (ред. 28)")]
        [Tooltip("Спрайт флага «Внимание» на клетке. Пусто — рисуется жёлтый ромб-заглушка.")]
        public Sprite attentionFlagSprite;

        [Tooltip("Спрайт флага патруля на клетке центра патруля. Пусто — рисуется синий ромб-заглушка.")]
        public Sprite patrolFlagSprite;

        [Range(0.1f, 1f)]
        [Tooltip("Размер флага относительно ширины тайла. Рекомендовано: 0.45.")]
        public float flagScale = 0.45f;
    }
}
