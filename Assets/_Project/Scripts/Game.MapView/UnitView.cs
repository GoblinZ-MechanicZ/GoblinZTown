using Game.Contracts;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>Вид юнита: статичный спрайт или покадровая анимация по действию.</summary>
    public sealed class UnitView : MonoBehaviour
    {
                public new SpriteRenderer renderer;

        public int unitId;
        public Vector3 basePosition;
        public Vector3 targetPosition;
        public float moveSpeed = 4f;

        // Ред. 30: плавное перемещение между тайлами за время одного шага симуляции.
        public GridPos visualCell;
        public bool hasVisualCell;
        public Vector3 moveFrom;
        public Vector3 moveTo;
        public float moveElapsed;
        public float moveDuration;

        /// <summary>Текущее направление взгляда — последнее ненулевое смещение.</summary>
        public UnitFacing facing = UnitFacing.RightDown;

        /// <summary>Сет, из которого сейчас играет анимация (нужен для кадров смерти).</summary>
        public UnitAnimationSet set;

        public bool dying;
        public bool deathDone;

        private Sprite[] _frames;
        private float _fps = 6f;
        private float _timer;
        private int _index;

        /// <summary>Кадр, о начале которого уже сообщили звуку (ред. 36); -1 — ещё не сообщали.</summary>
        public int soundFrame = -1;

        public int FrameIndex => _index;

        public bool HasFrames => _frames != null && _frames.Length > 0;

        /// <summary>Проигрывать массив кадров. Тот же массив повторно не перезапускает анимацию.</summary>
        public void Play(Sprite[] frames, float fps)
        {
            if (_frames == frames && Mathf.Approximately(_fps, fps)) return;

            _frames = frames;
            _fps = fps <= 0f ? 6f : fps;
            _timer = 0f;
            _index = 0;
            soundFrame = -1;
            Apply();
        }

        /// <summary>Статичный спрайт (нет ни сета, ни кадров).</summary>
        public void PlayStatic(Sprite sprite)
        {
            _frames = null;
            soundFrame = -1;
            dying = false;
            deathDone = false;
            if (renderer != null) renderer.sprite = sprite;
        }

        public void PlayDeath(Sprite[] frames, float fps)
        {
            dying = true;
            deathDone = false;

            // Смерть всегда с первого кадра, даже если этот массив уже стоял в проигрывателе.
            _frames = null;
            Play(frames, fps);
        }

        public void Tick(float dt)
        {
            if (_frames == null || _frames.Length == 0) return;

            if (_frames.Length == 1)
            {
                Apply();
                if (dying) deathDone = true;
                return;
            }

            _timer += dt;
            float frameTime = 1f / _fps;

            while (_timer >= frameTime)
            {
                _timer -= frameTime;
                _index++;

                if (_index >= _frames.Length)
                {
                    if (dying)
                    {
                        _index = _frames.Length - 1;
                        deathDone = true;
                        Apply();
                        return;
                    }

                    _index = 0;   // обычные действия зациклены
                }
            }

            Apply();
        }

        private void Apply()
        {
            if (renderer == null || _frames == null || _frames.Length == 0) return;

            int i = Mathf.Clamp(_index, 0, _frames.Length - 1);
            if (_frames[i] != null) renderer.sprite = _frames[i];
        }
    }
}
