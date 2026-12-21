using System;
using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    [CreateAssetMenu(fileName = "RoadSpriteConfig", menuName = "GorodTD/Road Sprites")]
    public sealed class RoadSpriteConfig : ScriptableObject
    {
        // 16 ячеек: индекс = (int)SegmentType. Ячейка 0 (None) не используется.
        [Tooltip("16 ячеек: индекс = значение SegmentType. Ячейка 0 (None) не используется, ячейки 1–15 — сегменты дороги. Рекомендовано: заполнить все 15 сегментов, иначе дороги рисуются коричневыми ромбами.")]
        public Sprite[] segmentSprites = new Sprite[16];

        public Sprite Get(SegmentType t)
        {
            int i = (int)t;
            if (segmentSprites == null || i < 0 || i >= segmentSprites.Length) return null;
            return segmentSprites[i];
        }
    }
}
