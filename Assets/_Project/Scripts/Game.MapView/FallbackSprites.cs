using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Спрайты-заглушки, если в проекте нет графики.
    /// Компоновка как у настоящих ассетов: квадратный канвас, ромб тайла 2:1 по центру.
    /// </summary>
    public static class FallbackSprites
    {
        /// <summary>
        /// Квадратный канвас size × size с ромбом 2:1 по центру — та же компоновка, что у тайлов 600 × 600:
        /// ширина ромба = size, высота = size/2, поля сверху и снизу прозрачные.
        /// Такой спрайт масштабируется равномерно, без второго сжатия по высоте.
        /// </summary>
        public static Sprite CreateDiamond(int size, Color color)
        {
            if (size < 8) size = 8;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = size * 0.5f;
            float halfH = size * 0.25f;   // 2:1

            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    float dx = Mathf.Abs(x - half + 0.5f) / half;
                    float dy = Mathf.Abs(y - half + 0.5f) / halfH;
                    bool inside = dx + dy <= 1f;
                    tex.SetPixel(x, y, inside ? color : new Color(0f, 0f, 0f, 0f));
                }
            }

            tex.Apply();
            tex.filterMode = FilterMode.Point;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        public static Sprite CreateSquare(int size, Color color)
        {
            if (size < 2) size = 2;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);

            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    tex.SetPixel(x, y, color);

            tex.Apply();
            tex.filterMode = FilterMode.Point;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        /// <summary>
        /// Круг-заглушка. scale/offsetX/offsetY нужны кадрам анимации: тот же круг,
        /// сдвинутый или уменьшенный, читается как шаг, удар или падение.
        /// </summary>
        public static Sprite CreateCircle(int size, Color color, float scale = 1f, int offsetX = 0, int offsetY = 0)
        {
            if (size < 4) size = 4;
            if (scale <= 0f) scale = 1f;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float r = (size * 0.5f - 0.5f) * scale;
            float cx = size * 0.5f - 0.5f + offsetX;
            float cy = size * 0.5f - 0.5f + offsetY;

            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    tex.SetPixel(x, y, d <= r ? color : new Color(0f, 0f, 0f, 0f));
                }
            }

            tex.Apply();
            tex.filterMode = FilterMode.Point;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        /// <summary>
        /// Заглушка врат на входе: две стойки с перекладиной и тёмным проёмом.
        /// Рисунок симметричный, поэтому годится для любой стороны периметра.
        /// </summary>
        public static Sprite CreateGate(int size, Color stone, Color opening)
        {
            if (size < 8) size = 8;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var clear = new Color(0f, 0f, 0f, 0f);

            float post = size * 0.16f;      // ширина стойки
            float lintel = size * 0.14f;    // высота перекладины

            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    bool leftPost = x < post;
                    bool rightPost = x >= size - post;
                    bool top = y >= size - lintel;

                    Color c = clear;
                    if (leftPost || rightPost || top) c = stone;
                    else if (y < size * 0.62f) c = opening;

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            tex.filterMode = FilterMode.Point;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        /// <summary>
        /// Стрела башни: древко и треугольный наконечник, направлена вправо (+X).
        /// Поворот по касательной к дуге делает ArrowEffect.
        /// </summary>
        public static Sprite CreateArrow(int length, Color color)
        {
            if (length < 8) length = 8;

            int w = length;
            int h = Mathf.Max(6, length / 4);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var clear = new Color(0f, 0f, 0f, 0f);

            float cy = (h - 1) * 0.5f;
            float shaft = Mathf.Max(1f, h * 0.16f);   // полутолщина древка
            float head = w * 0.34f;                    // длина наконечника

            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    Color c = clear;
                    float dy = Mathf.Abs(y - cy);

                    if (x < w - head)
                    {
                        if (dy <= shaft) c = color;
                    }
                    else
                    {
                        float t = (x - (w - head) + 1f) / head;   // 0 у основания, 1 у острия
                        float half = (1f - t) * (h * 0.5f);
                        if (dy <= half) c = color;
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            tex.filterMode = FilterMode.Point;
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), Mathf.Max(w, h));
        }
    }
}
