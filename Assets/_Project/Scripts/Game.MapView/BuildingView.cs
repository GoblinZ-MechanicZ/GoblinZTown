using UnityEngine;

namespace Game.MapView
{
    public sealed class BuildingView : MonoBehaviour
    {
                public new SpriteRenderer renderer;

        public int buildingId;
        public int configId;
        public Vector3 basePosition;

        // Кадры состояния (ред. 26): пусто — в объекте статичный спрайт, как до ред. 26.
        public Sprite[] frames;
        public float fps = 4f;
        public float timer;
        public int frame;

        /// <summary>Кадр, о начале которого уже сообщили звуку (ред. 36); -1 — ещё не сообщали.</summary>
        public int soundFrame = -1;

        /// <summary>Массив кадров сменился — начинаем с первого. true, если кадры новые.</summary>
        public bool Play(Sprite[] src, float rate)
        {
            if (frames == src && Mathf.Approximately(fps, rate)) return false;

            frames = src;
            fps = rate <= 0f ? 4f : rate;
            timer = 0f;
            frame = 0;
            soundFrame = -1;
            return true;
        }

        /// <summary>Кадров нет — объект возвращается к статичному спрайту.</summary>
        public void Stop()
        {
            frames = null;
            timer = 0f;
            frame = 0;
            soundFrame = -1;
        }

        /// <summary>Двигает кадр по таймеру; true — кадр сменился.</summary>
        public bool Tick(float dt)
        {
            if (frames == null || frames.Length <= 1) return false;

            timer += dt;
            float frameTime = 1f / fps;

            bool changed = false;
            while (timer >= frameTime)
            {
                timer -= frameTime;
                frame = (frame + 1) % frames.Length;
                changed = true;
            }

            return changed;
        }

        /// <summary>Текущий спрайт: кадр анимации или тот, что уже стоит в рендерере.</summary>
        public Sprite Current
        {
            get
            {
                if (frames == null || frames.Length == 0) return renderer != null ? renderer.sprite : null;

                int i = Mathf.Clamp(frame, 0, frames.Length - 1);
                return frames[i] != null ? frames[i] : renderer.sprite;
            }
        }
    }
}
