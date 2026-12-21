using UnityEngine;

namespace Game.Contracts
{
    /// <summary>
    /// Обёртка над старым Input Manager. Если в проекте включён только новый Input System,
    /// UnityEngine.Input бросает исключение — перехватываем один раз и тихо отключаем ввод,
    /// чтобы игра не падала. Инструкция: Player Settings → Active Input Handling → Both.
    /// </summary>
    public static class InputCompat
    {
        private static bool _checked;
        private static bool _ok = true;

        public static bool Available
        {
            get
            {
                Check();
                return _ok;
            }
        }

        private static void Check()
        {
            if (_checked) return;
            _checked = true;
            try
            {
                var probe = UnityEngine.Input.mousePosition;
                _ = probe;
            }
            catch (System.Exception)
            {
                _ok = false;
            }
        }

        public static float GetAxisRaw(string axis)
        {
            if (!Available) return 0f;
            try { return UnityEngine.Input.GetAxisRaw(axis); }
            catch (System.Exception) { _ok = false; return 0f; }
        }

        public static bool GetMouseButton(int button)
        {
            if (!Available) return false;
            try { return UnityEngine.Input.GetMouseButton(button); }
            catch (System.Exception) { _ok = false; return false; }
        }

        public static bool GetMouseButtonDown(int button)
        {
            if (!Available) return false;
            try { return UnityEngine.Input.GetMouseButtonDown(button); }
            catch (System.Exception) { _ok = false; return false; }
        }

        public static bool GetMouseButtonUp(int button)
        {
            if (!Available) return false;
            try { return UnityEngine.Input.GetMouseButtonUp(button); }
            catch (System.Exception) { _ok = false; return false; }
        }

        public static Vector3 MousePosition
        {
            get
            {
                if (!Available) return Vector3.zero;
                try { return UnityEngine.Input.mousePosition; }
                catch (System.Exception) { _ok = false; return Vector3.zero; }
            }
        }

        public static float ScrollDelta
        {
            get
            {
                if (!Available) return 0f;
                try { return UnityEngine.Input.mouseScrollDelta.y; }
                catch (System.Exception) { _ok = false; return 0f; }
            }
        }

        /// <summary>Касания: на ПК обычно 0, на телефоне — 1..5.</summary>
        public static int TouchCount
        {
            get
            {
                if (!Available) return 0;
                try { return UnityEngine.Input.touchCount; }
                catch (System.Exception) { _ok = false; return 0; }
            }
        }

        /// <summary>Касание по индексу; если индекса нет — пустое касание с нулевой позицией.</summary>
        public static Touch TouchAt(int index)
        {
            if (!Available) return new Touch();
            try
            {
                var touches = UnityEngine.Input.touches;
                if (index >= 0 && index < touches.Length) return touches[index];
            }
            catch (System.Exception) { _ok = false; }

            return new Touch();
        }

        public static bool TouchSupported
        {
            get
            {
                if (!Available) return false;
                try { return UnityEngine.Input.touchSupported; }
                catch (System.Exception) { _ok = false; return false; }
            }
        }

        public static bool GetKeyDown(KeyCode key)
        {
            if (!Available) return false;
            try { return UnityEngine.Input.GetKeyDown(key); }
            catch (System.Exception) { _ok = false; return false; }
        }
    }

    /// <summary>
    /// Единый указатель: мышь на ПК, касания на телефоне (GDD §17).
    /// Опрашивается один раз в кадр, поэтому Poll() можно звать из любого Update —
    /// повторный вызов в том же кадре ничего не пересчитывает.
    /// </summary>
    public static class Pointer
    {
        private const float TapSeconds = 0.45f;

        /// <summary>Номер кадра последнего опроса.</summary>
        public static int Frame { get; private set; } = -1;

        /// <summary>Сколько пальцев на экране (для мыши — 1, пока нажата кнопка).</summary>
        public static int Count { get; private set; }

        /// <summary>Ввод идёт касаниями, а не мышью.</summary>
        public static bool IsTouch { get; private set; }

        public static bool Held { get; private set; }
        public static bool Pressed { get; private set; }
        public static bool Released { get; private set; }

        /// <summary>Отпущено без сдвига — это «клик»: выбор, постановка, приказ.</summary>
        public static bool TapReleased { get; private set; }

        /// <summary>Отмена: ПКМ, СКМ, Esc или тап двумя пальцами.</summary>
        public static bool CancelPressed { get; private set; }

        /// <summary>Указатель над панелью интерфейса — камера и постановка его игнорируют.</summary>
        public static bool OverUI { get; private set; }

        /// <summary>Экранные координаты (снизу-слева), как Input.mousePosition.</summary>
        public static Vector2 Position { get; private set; }

        /// <summary>Сдвиг указателя за кадр в пикселях (для касаний; у мыши — ноль).</summary>
        public static Vector2 Delta { get; private set; }

        /// <summary>Изменение расстояния между двумя пальцами, пиксели. Плюс — раздвигают.</summary>
        public static float Pinch { get; private set; }

        private static System.Func<Vector2, bool> _uiGuard;
        private static Vector2 _pressPos;
        private static float _pressTime;
        private static float _lastPinch;
        private static bool _dragged;

        /// <summary>HUD регистрирует здесь свою проверку «точка над панелью».</summary>
        public static void SetUiGuard(System.Func<Vector2, bool> guard) => _uiGuard = guard;

        public static void Poll()
        {
            if (Frame == Time.frameCount) return;
            Frame = Time.frameCount;

            Pressed = false;
            Released = false;
            TapReleased = false;
            CancelPressed = false;
            Delta = Vector2.zero;
            Pinch = 0f;
            OverUI = false;
            Count = 0;
            Held = false;

            if (!InputCompat.Available) { IsTouch = false; return; }

            // Порог «это ещё тап, а не перетаскивание» зависит от плотности экрана.
            float slop = 24f * Mathf.Max(1f, Screen.dpi / 160f);

            CancelPressed = InputCompat.GetMouseButtonDown(1)
                            || InputCompat.GetMouseButtonDown(2)
                            || InputCompat.GetKeyDown(KeyCode.Escape);

            int touchCount = InputCompat.TouchCount;
            IsTouch = touchCount > 0;

            if (IsTouch)
            {
                Count = touchCount;
                var first = InputCompat.TouchAt(0);
                Position = first.position;

                switch (first.phase)
                {
                    case TouchPhase.Began:
                        Pressed = true;
                        _pressPos = first.position;
                        _pressTime = Time.unscaledTime;
                        _dragged = false;
                        break;

                    case TouchPhase.Moved:
                    case TouchPhase.Stationary:
                        Delta = first.deltaPosition;
                        if ((first.position - _pressPos).sqrMagnitude > slop * slop) _dragged = true;
                        break;

                    case TouchPhase.Ended:
                        Released = true;
                        TapReleased = !_dragged && (Time.unscaledTime - _pressTime) <= TapSeconds;
                        break;

                    case TouchPhase.Canceled:
                        Released = true;
                        break;
                }

                Held = first.phase != TouchPhase.Ended && first.phase != TouchPhase.Canceled;

                if (touchCount >= 2)
                {
                    var second = InputCompat.TouchAt(1);
                    float distance = (second.position - first.position).magnitude;

                    if (_lastPinch > 0f) Pinch = distance - _lastPinch;
                    _lastPinch = distance;

                    // Два пальца — это жест, а не тап: постановку и выбор не запускаем.
                    Held = true;
                    TapReleased = false;

                    // Тап двумя пальцами (без сдвига) — отмена, как ПКМ.
                    if (Released && !_dragged) CancelPressed = true;
                }
                else
                {
                    _lastPinch = 0f;
                }
            }
            else
            {
                Position = InputCompat.MousePosition;
                Held = InputCompat.GetMouseButton(0);
                Pressed = InputCompat.GetMouseButtonDown(0);
                Released = InputCompat.GetMouseButtonUp(0);
                Count = Held || Pressed ? 1 : 0;

                if (Pressed)
                {
                    _pressPos = Position;
                    _pressTime = Time.unscaledTime;
                    _dragged = false;
                }

                if (Held && (Position - _pressPos).sqrMagnitude > slop * slop) _dragged = true;

                if (Released) TapReleased = !_dragged && (Time.unscaledTime - _pressTime) <= TapSeconds;
            }

            OverUI = _uiGuard != null && _uiGuard(Position);
        }
    }
}
