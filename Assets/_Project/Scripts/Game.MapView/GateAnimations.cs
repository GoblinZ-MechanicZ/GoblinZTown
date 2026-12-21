using System;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Анимация врат одной стороны периметра. Врата — визуальный маркер входа (GDD §5.5),
    /// на проходимость и спавн не влияют: это только слой представления.
    /// </summary>
    [Serializable]
    public sealed class GateAnimationSet
    {
        [Tooltip("Сторона периметра: 0 лево, 1 низ, 2 право, 3 верх")]
        public int side;

        [Tooltip("Кадры по порядку: 00, 01, 02 …")]
        public Sprite[] frames;

        public bool Usable => frames != null && frames.Length > 0;
    }
}
