using Game.Contracts;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Изометрия 2:1. Ромб тайла: ширина вдвое больше высоты (600 × 300 px в канвасе 600 × 600).
    /// Мир = ((x − y) * W/2, −(x + y) * H * VerticalScale).
    /// VerticalScale = 0.5 — шаг ряда равен половине высоты ромба, тайлы стыкуются без нахлёста.
    /// Обе функции обязаны использовать один коэффициент, иначе клик мышью попадает в соседнюю клетку.
    /// </summary>
    public static class Isometry
    {
        public static float TileW = 1f;

        /// <summary>Высота ромба при ширине 1. 0.5 — классическая изометрия 2:1.</summary>
        public static float TileH = 0.5f;

        /// <summary>0.5 — шаг ряда = половина высоты ромба.</summary>
        public const float VerticalScale = 0.5f;

        /// <summary>Ширина/высота ромба в исходном канвасе: 2:1.</summary>
        public const float ArtTileAspect = 2f;

        public static Vector3 ToWorld(int x, int y, float layerOffset = 0f)
        {
            float wx = (x - y) * TileW * 0.5f;
            float wy = -(x + y) * TileH * VerticalScale;
            return new Vector3(wx, wy, layerOffset);
        }

        public static Vector3 GridToWorld(GridPos p, float layerOffset = 0f)
            => ToWorld(p.x, p.y, layerOffset);

        public static GridPos WorldToGrid(Vector3 world)
        {
            float d = TileW * 0.5f;
            float h = TileH * VerticalScale;

            float a = world.x / d;   // x - y
            float b = -world.y / h;  // x + y

            int x = Mathf.RoundToInt((a + b) * 0.5f);
            int y = Mathf.RoundToInt((b - a) * 0.5f);
            return new GridPos(x, y);
        }

        /// <summary>
        /// Масштаб спрайта под тайл. Канвас квадратный (600 × 600), внутри нарисован ромб 2:1,
        /// поэтому масштаб равномерный: ширина канваса = ширина тайла, ромб сам получает 1 × 0.5.
        /// Pixels Per Unit на итоговый размер не влияет — только на «родной» размер ассета.
        /// </summary>
        public static Vector3 ScaleToTile(Sprite sprite) => ScaleByWidth(sprite, TileW);

        /// <summary>
        /// Равномерный масштаб по ширине: пропорции канваса сохраняются (здания, юниты, тайлы).
        /// Ширина задаётся в мировых единицах, 1 = ширина тайла.
        /// </summary>
        public static Vector3 ScaleByWidth(Sprite sprite, float width)
        {
            if (sprite == null) return Vector3.one;

            float w = sprite.bounds.size.x;
            if (w < 0.0001f) return Vector3.one;

            float k = width / w;
            return new Vector3(k, k, 1f);
        }

        /// <summary>Высота спрайта в мире после применения масштаба.</summary>
        public static float ScaledHeight(Sprite sprite, Vector3 scale)
            => sprite == null ? 0f : sprite.bounds.size.y * scale.y;

        public static int DepthKey(int x, int y) => (x + y) * 100000 + x;

        public static int DepthKeyRowMajor(int x, int y, int sizeX) => y * sizeX + x;
    }
}
