using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    [CreateAssetMenu(fileName = "RoadConfig", menuName = "GorodTD/Road Config")]
    public sealed class RoadConfig : ScriptableObject
    {
        [Range(1, 4)]
        [Tooltip("Сколько входов в долину на периметре карты. Рекомендовано: 2.")]
        public int entranceCount = 2;

        [Tooltip("Стоимость прохода по биому, индекс = номер биома; 0 — дорога не пройдёт. Длина массива = числу биомов, иначе дальние биомы считаются непроходимыми. Рекомендовано: 0 / 1 / 1 / 1.5 / 2.5 / 1 (вода, песок, трава, лес, горы, руины).")]
        public float[] roadCostByBiome;

        [Tooltip("Стоимость клетки входа: делается дешёвой, чтобы поиск пути туда дошёл. Рекомендовано: 1.")]
        public float roadCostOverrideAtEntrance = 1f;

        [Tooltip("Если false, точку схождения дорог выбирает RoadBuilder сам. Рекомендовано: false.")]
        public bool hasConvergencePoint;

        [Tooltip("Точка схождения, если задана вручную. При выключенном hasConvergencePoint не используется. Ассет не мутируется: найденная точка живёт только в памяти партии. Рекомендовано: (0, 0).")]
        public GridPos convergencePoint;
    }
}
