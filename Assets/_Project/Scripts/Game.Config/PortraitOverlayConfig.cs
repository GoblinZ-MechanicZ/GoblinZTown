using UnityEngine;

namespace Game.Config
{
    /// <summary>
    /// Оформление плашки «поверните телефон». Плашка показывается на первом плане, пока
    /// экран портретный (высота больше ширины), и сама исчезает в ландшафте.
    /// Ассет лежит в Resources/PortraitOverlayConfig — оттуда его читает
    /// PortraitOverlayCanvas и в APK, и в WebGL.
    /// </summary>
    [CreateAssetMenu(fileName = "PortraitOverlayConfig", menuName = "GorodTD/Portrait Overlay")]
    public sealed class PortraitOverlayConfig : ScriptableObject
    {
        [Tooltip("Спрайт плашки: рисуется на весь экран в портретной ориентации. " +
                 "Пусто — только подложка и текст-подсказка.")]
        public Sprite sprite;

        [Tooltip("Цвет подложки под спрайтом. Альфа 0 — подложки нет. Рекомендовано: тёмный фон карты.")]
        public Color backgroundColor = new Color(0.08f, 0.09f, 0.11f, 1f);

        [Tooltip("true — спрайт заполняет весь экран с обрезкой по краям; " +
                 "false — вписывается целиком с полями marginFraction.")]
        public bool coverScreen = true;

        [Tooltip("Поля при coverScreen = false, доля меньшей стороны экрана. Рекомендовано: 0.04.")]
        [Range(0f, 0.4f)]
        public float marginFraction = 0.04f;

        [Tooltip("Текст-подсказка, если спрайт не назначен. Пусто — без текста.")]
        public string hintText = "Поверните телефон горизонтально";
    }
}
