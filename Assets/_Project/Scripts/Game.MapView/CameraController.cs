using Game.Contracts;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Панорамирование и зум (GDD §6). ПК: WASD, ПКМ/СКМ — тащить, колесо — зум.
    /// Телефон: один палец — тащить карту, два пальца — щипок. Жесты над панелями HUD
    /// игнорируются, иначе карта уезжает под нажатой кнопкой.
    /// </summary>
    public sealed class CameraController : MonoBehaviour
    {
        public Camera cam;
        public float panSpeed = 12f;
        public float minZoom = 4f;
        public float maxZoom = 20f;
        public float zoomSpeed = 10f;

        /// <summary>Чувствительность щипка: 1 — размер меняется ровно на сдвиг пальцев.</summary>
        public float pinchScale = 1f;

        /// <summary>Размер карты в тайлах для ограничения панорамы; 0 — ограничения нет.</summary>
        [HideInInspector] public int mapSizeX;
        [HideInInspector] public int mapSizeY;

        private bool _dragging;

        private void Awake()
        {
            if (cam == null) cam = Camera.main;
        }

        private void Update()
        {
            if (cam == null) return;
            if (!InputCompat.Available) return;

            Pointer.Poll();

            if (Pointer.IsTouch)
            {
                UpdateTouch();
                return;
            }

            UpdateDesktop();
        }

        /// <summary>
        /// Зум отдельным шагом кадра: к этому моменту HUD уже выставил Pointer.OverUI,
        /// и колесо над списком зданий листает список, а не меняет масштаб карты.
        /// Здесь же камера зажимается в границы карты — после панорамы и зума.
        /// </summary>
        private void LateUpdate()
        {
            if (cam == null) return;
            if (!InputCompat.Available) return;

            if (!Pointer.IsTouch && !Pointer.OverUI)
            {
                float scroll = InputCompat.ScrollDelta;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    cam.orthographicSize = Mathf.Clamp(
                        cam.orthographicSize - scroll * zoomSpeed, minZoom, maxZoom);
                }
            }

            ClampToMap();
        }

        /// <summary>
        /// Размер карты в тайлах: по нему камера не уезжает за край карты.
        /// Вызывается из GameBootstrap сразу после сборки карты.
        /// </summary>
        public void SetMapSize(int sizeX, int sizeY)
        {
            mapSizeX = Mathf.Max(0, sizeX);
            mapSizeY = Mathf.Max(0, sizeY);
            if (cam == null) cam = Camera.main;
            ClampToMap();
        }

        /// <summary>
        /// Не даёт камере уйти в тёмную зону за край карты: крайний тайл остаётся
        /// на экране целиком, дальше по этой оси камера не двигается.
        /// Полуразмеры видимой области берутся из orthographicSize и aspect,
        /// поэтому ограничение верно при любом зуме и любой пропорции окна.
        /// </summary>
        private void ClampToMap()
        {
            if (cam == null) return;
            if (mapSizeX <= 0 || mapSizeY <= 0) return;

            // Границы карты в мировых координатах: ромбы крайних тайлов с их половинками.
            float halfTileW = Isometry.TileW * 0.5f;
            float halfTileH = Isometry.TileH * 0.5f;
            float rowStep = Isometry.TileH * Isometry.VerticalScale;

            // Самый левый угол — у тайла (0, mapSizeY-1), самый правый — у (mapSizeX-1, 0).
            float minX = -(mapSizeY - 1) * Isometry.TileW * 0.5f - halfTileW;
            float maxX = (mapSizeX - 1) * Isometry.TileW * 0.5f + halfTileW;
            // Верхняя точка — верхний угол тайла (0, 0), нижняя — низ тайла (mapSizeX-1, mapSizeY-1).
            float maxY = halfTileH;
            float minY = -(mapSizeX + mapSizeY - 2) * rowStep - halfTileH;

            float halfH = Mathf.Max(0.01f, cam.orthographicSize);
            float halfW = halfH * Mathf.Max(0.01f, cam.aspect);

            var p = cam.transform.position;
            p.x = ClampAxis(p.x, minX, maxX, halfW);
            p.y = ClampAxis(p.y, minY, maxY, halfH);
            cam.transform.position = p;
        }

        /// <summary>Центр камеры по одной оси: край карты не заходит за край экрана.</summary>
        private static float ClampAxis(float value, float min, float max, float half)
        {
            float lo = min + half;
            float hi = max - half;
            // Карта по этой оси уже экрана — держим её по центру, двигать некуда.
            if (lo >= hi) return (min + max) * 0.5f;
            return Mathf.Clamp(value, lo, hi);
        }

        /// <summary>Один палец — панорама, два пальца — щипок.</summary>
        private void UpdateTouch()
        {
            // Пиксель экрана в мировых единицах: при зуме 8 и высоте 1080 это ~0.015.
            float worldPerPixel = cam.orthographicSize * 2f / Mathf.Max(1f, Screen.height);

            if (Pointer.Count >= 2)
            {
                if (Mathf.Abs(Pointer.Pinch) > 0.01f)
                {
                    cam.orthographicSize = Mathf.Clamp(
                        cam.orthographicSize - Pointer.Pinch * worldPerPixel * pinchScale, minZoom, maxZoom);
                }

                return;
            }

            if (!Pointer.Held || Pointer.OverUI) return;
            if (Pointer.Delta.sqrMagnitude < 0.0001f) return;

            // Карта идёт за пальцем: сдвиг пальца равен сдвигу камеры в мире.
            cam.transform.position -= new Vector3(Pointer.Delta.x, Pointer.Delta.y, 0f) * worldPerPixel;
        }

        private void UpdateDesktop()
        {
            float h = InputCompat.GetAxisRaw("Horizontal");
            float v = InputCompat.GetAxisRaw("Vertical");
            if (Mathf.Abs(h) > 0.01f || Mathf.Abs(v) > 0.01f)
            {
                // WASD двигает по экранным осям с учётом изометрии.
                var move = new Vector3(h, v, 0f) * (panSpeed * Time.deltaTime);
                cam.transform.position += move;
            }

            if (InputCompat.GetMouseButtonDown(2) || InputCompat.GetMouseButtonDown(1)) _dragging = true;
            if (InputCompat.GetMouseButtonUp(2) || InputCompat.GetMouseButtonUp(1)) _dragging = false;

            if (_dragging)
            {
                // Тянем камеру за собой: сдвиг мыши за кадр, а не от накопленной точки захвата
                // (иначе камера «уезжает» и не останавливается).
                float mx = InputCompat.GetAxisRaw("Mouse X");
                float my = InputCompat.GetAxisRaw("Mouse Y");
                if (Mathf.Abs(mx) > 0.001f || Mathf.Abs(my) > 0.001f)
                {
                    float scale = panSpeed * 0.1f / Mathf.Max(0.01f, cam.orthographicSize * 0.1f);
                    cam.transform.position -= new Vector3(mx, my, 0f) * scale;
                }
            }
        }
    }
}
