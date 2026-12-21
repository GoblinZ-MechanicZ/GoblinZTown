using System;

namespace Game.MapGen
{
    /// <summary>Классический 2D Perlin с фиксированной таблицей перестановок. Возвращает [-1, 1].</summary>
    public static class Perlin2D
    {
        private static readonly int[] Perm = BuildPermutation();

        private static int[] BuildPermutation()
        {
            var p = new int[512];
            var source = new int[256];

            for (int i = 0; i < 256; i++) source[i] = i;

            // Детерминированная перестановка: одинаковый шум на всех платформах.
            var rng = new Random(1337);
            for (int i = 255; i > 0; i--)
            {
                int j = rng.Next(0, i + 1);
                int tmp = source[i];
                source[i] = source[j];
                source[j] = tmp;
            }

            for (int i = 0; i < 512; i++) p[i] = source[i & 255];
            return p;
        }

        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        private static float Grad(int hash, float x, float y)
        {
            switch (hash & 7)
            {
                case 0: return x + y;
                case 1: return -x + y;
                case 2: return x - y;
                case 3: return -x - y;
                case 4: return x;
                case 5: return -x;
                case 6: return y;
                default: return -y;
            }
        }

        public static float Noise(float x, float y)
        {
            int xi = (int)Math.Floor(x) & 255;
            int yi = (int)Math.Floor(y) & 255;

            float xf = x - (float)Math.Floor(x);
            float yf = y - (float)Math.Floor(y);

            float u = Fade(xf);
            float v = Fade(yf);

            int aa = Perm[Perm[xi] + yi];
            int ab = Perm[Perm[xi] + yi + 1];
            int ba = Perm[Perm[xi + 1] + yi];
            int bb = Perm[Perm[xi + 1] + yi + 1];

            float x1 = Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1f, yf), u);
            float x2 = Lerp(Grad(ab, xf, yf - 1f), Grad(bb, xf - 1f, yf - 1f), u);

            return Lerp(x1, x2, v);
        }

        /// <summary>Фрактальный шум (2 октавы) — карта выглядит живее.</summary>
        public static float Octaves(float x, float y, int octaves = 2, float persistence = 0.5f)
        {
            float total = 0f;
            float amplitude = 1f;
            float frequency = 1f;
            float norm = 0f;

            for (int i = 0; i < octaves; i++)
            {
                total += Noise(x * frequency, y * frequency) * amplitude;
                norm += amplitude;
                amplitude *= persistence;
                frequency *= 2f;
            }

            return norm > 0f ? total / norm : 0f;
        }
    }
}
