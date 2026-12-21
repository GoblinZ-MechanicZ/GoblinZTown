using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    [CreateAssetMenu(fileName = "MapGenConfig", menuName = "GorodTD/Map Gen")]
    public sealed class MapGenConfig : ScriptableObject
    {
        [Tooltip("0 — новая случайная карта при каждом запуске; любое число — воспроизводимая карта. Рекомендовано: 0 для игры, фиксированное число (например 12345) для тестов.")]
        public int seed = 0;

        [Range(16, 64)]
        [Tooltip("Ширина карты в тайлах, 16…64; произведение сторон не больше 4096. Рекомендовано: 64.")]
        public int sizeX = 64;

        [Range(16, 64)]
        [Tooltip("Высота карты в тайлах, 16…64. Рекомендовано: 64.")]
        public int sizeY = 64;

        [Tooltip("Справочное поле: генератор берёт число биомов из списка ConfigRoot.biomes и это значение не читает. Рекомендовано: 6.")]
        public int biomeCount = 6;

        [Tooltip("Частота шума: меньше — крупные массивы биомов, больше — мелкая «рябь». Рекомендовано: 0.08.")]
        public float noiseScale = 0.08f;

        [Tooltip("Квантование шума: 0 — без квантования, 0.1 — крупные пятна биомов. Рекомендовано: 0.1.")]
        public float step = 0.1f;

        [Tooltip("Границы биомов: ровно biomeCount − 1 значение, строго возрастают, от 0 до 1. Рекомендовано: 0.26 / 0.36 / 0.45 / 0.55 / 0.64. Пусто — генератор построит равномерные пороги сам.")]
        public float[] thresholds;

        [Tooltip("Сдвиг выборки шума по X, чтобы разные seed давали разные карты. Рекомендовано: 17.")]
        public int seedOffsetX = 17;

        [Tooltip("Сдвиг выборки шума по Y. Рекомендовано: 53.")]
        public int seedOffsetY = 53;
    }
}
