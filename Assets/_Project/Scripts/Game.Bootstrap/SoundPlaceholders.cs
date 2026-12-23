using UnityEngine;

namespace Game.Bootstrap
{
    /// <summary>
    /// Заглушки звуков (ред. 36): пока аудиофайлов нет, каждый звук — простой тон,
    /// синтезированный в памяти. Высота тона берётся из имени звука, поэтому разные
    /// события звучат по-разному. GBS — мягкий двухголосый фон: частоты кратны
    /// длительности петли, поэтому она стыкуется без щелчка.
    /// </summary>
    public static class SoundPlaceholders
    {
        private const int SampleRate = 22050;
        private const float LoopSeconds = 2f;
        private const float BlipSeconds = 0.18f;

        public static AudioClip Create(string key, bool loop)
        {
            int h = Hash(key);
            return loop ? CreateLoop(key, h) : CreateBlip(key, h);
        }

        private static AudioClip CreateLoop(string key, int hash)
        {
            int n = Mathf.RoundToInt(SampleRate * LoopSeconds);
            float f1 = 2f + (hash % 4) * 2f;          // 2..8 циклов за петлю: 100..400 Гц
            float f2 = f1 * 1.5f;
            var data = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float w = 2f * Mathf.PI * t;
                float tremolo = 0.8f + 0.2f * Mathf.Sin(w * 0.5f);
                data[i] = (Mathf.Sin(w * f1) * 0.18f + Mathf.Sin(w * f2) * 0.10f) * tremolo;
            }

            return Build(key, data);
        }

        private static AudioClip CreateBlip(string key, int hash)
        {
            int n = Mathf.RoundToInt(SampleRate * BlipSeconds);
            float freq = 220f + (hash % 44) * 12f;     // 220..736 Гц
            float step = 2f * Mathf.PI * freq / SampleRate;
            var data = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float env = Mathf.Min(1f, t * 30f) * (1f - t) * (1f - t);
                data[i] = Mathf.Sin(step * i) * env * 0.35f;
            }

            return Build(key, data);
        }

        private static AudioClip Build(string key, float[] data)
        {
            var clip = AudioClip.Create("placeholder_" + key, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static int Hash(string key)
        {
            unchecked
            {
                int h = (int)2166136261u;              // FNV-1a: переполнение здесь — часть хеша
                if (key != null)
                    for (int i = 0; i < key.Length; i++) { h ^= key[i]; h *= 16777619; }
                return h & 0x7fffffff;
            }
        }
    }
}
