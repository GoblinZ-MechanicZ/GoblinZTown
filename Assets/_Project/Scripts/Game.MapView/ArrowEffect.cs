using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Полёт стрелы башни. Стрела летит навесом: поднимается над картой по параболе
    /// и опускается точно на клетку цели. Высота «горба» — доля длины полёта,
    /// поэтому короткий и дальний выстрел выглядят одинаково естественно.
    /// </summary>
    public sealed class ArrowEffect : MonoBehaviour
    {
        [Tooltip("Высота подъёма над прямой, доля длины полёта: 0.35 — заметная дуга.")]
        public float arcHeightFraction = 0.35f;

        [Tooltip("Минимальный подъём в мировых единицах, чтобы короткий выстрел тоже был дугой.")]
        public float minArcHeight = 0.25f;

        [Tooltip("Скорость полёта, клеток в секунду.")]
        public float speed = 7f;

        [Tooltip("Поворачивать спрайт по касательной к дуге (остриё вперёд).")]
        public bool rotateAlongArc = true;

        private Vector3 _from;
        private Vector3 _to;
        private float _arc;
        private float _distance;
        private float _t;
        private bool _initialized;

        /// <summary>
        /// Запустить полёт. arcHeight меньше нуля — высота считается от длины полёта.
        /// </summary>
        public void Init(Vector3 from, Vector3 to, float arcHeight = -1f)
        {
            _from = from;
            _to = to;
            _distance = Vector3.Distance(from, to);
            _arc = arcHeight > 0f
                ? arcHeight
                : Mathf.Max(minArcHeight, _distance * arcHeightFraction);
            _t = 0f;
            _initialized = true;

            transform.position = from;
            ApplyRotation(0f);
        }

        /// <summary>Точка на дуге: 4·h·t·(1−t) даёт ровно h в середине и ноль на концах.</summary>
        private Vector3 PointAt(float t)
        {
            Vector3 p = Vector3.Lerp(_from, _to, t);
            p.y += 4f * _arc * t * (1f - t);
            return p;
        }

        private void ApplyRotation(float t)
        {
            if (!rotateAlongArc) return;

            Vector3 dir = PointAt(Mathf.Min(1f, t + 0.01f)) - PointAt(Mathf.Max(0f, t - 0.01f));
            if (dir.sqrMagnitude < 1e-6f) return;

            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void Update()
        {
            if (!_initialized) return;

            float duration = Mathf.Max(0.01f, _distance / Mathf.Max(0.1f, speed));
            _t += Time.deltaTime / duration;

            float k = Mathf.Clamp01(_t);
            transform.position = PointAt(k);
            ApplyRotation(k);

            if (_t >= 1f) Destroy(gameObject);
        }
    }
}
