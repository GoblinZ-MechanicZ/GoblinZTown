using System;
using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Один спрайтсет: тип юнита + костюм + направление, шесть действий по ТЗ.
    /// Пустые массивы означают «взять запасной вариант» — заглушку или другой сет.
    /// </summary>
    [Serializable]
    public sealed class UnitAnimationSet
    {
        public ProfessionId profession = ProfessionId.Resident;
        public UnitCostume costume = UnitCostume.Free;
        public UnitFacing facing = UnitFacing.RightDown;

        [Tooltip("Враг: в симуляции это ProfessionId.Warrior с флагом IsEnemy, в графике — отдельный тип")]
        public bool enemy;

        [Header("Действия (кадры)")]
        public Sprite[] idle;
        public Sprite[] walk;
        public Sprite[] work;
        public Sprite[] carry;
        public Sprite[] fight;
        public Sprite[] death;

        [Tooltip("Кадров в секунду для всех действий этого сета")]
        public float fps = 6f;

        /// <summary>Кадры действия без подмены: смерть не имеет права подхватить idle.</summary>
        public Sprite[] RawFrames(UnitAction action)
        {
            switch (action)
            {
                case UnitAction.Walk: return walk;
                case UnitAction.Work: return work;
                case UnitAction.Carry: return carry;
                case UnitAction.Fight: return fight;
                case UnitAction.Death: return death;
                default: return idle;
            }
        }

        /// <summary>
        /// Кадры для проигрывания. Если нужного действия нет, берётся ближайшее
        /// (idle → walk → work → carry → fight). Для смерти подмены нет: пусто — значит пусто.
        /// </summary>
        public Sprite[] FramesFor(UnitAction action)
        {
            var direct = RawFrames(action);
            if (NonEmpty(direct)) return direct;
            if (action == UnitAction.Death) return null;

            if (NonEmpty(idle)) return idle;
            if (NonEmpty(walk)) return walk;
            if (NonEmpty(work)) return work;
            if (NonEmpty(carry)) return carry;
            if (NonEmpty(fight)) return fight;
            return null;
        }

        public int FrameCount
        {
            get
            {
                int n = 0;
                n += idle != null ? idle.Length : 0;
                n += walk != null ? walk.Length : 0;
                n += work != null ? work.Length : 0;
                n += carry != null ? carry.Length : 0;
                n += fight != null ? fight.Length : 0;
                n += death != null ? death.Length : 0;
                return n;
            }
        }

        public bool HasAnyFrames
        {
            get
            {
                return NonEmpty(idle) || NonEmpty(walk) || NonEmpty(work)
                       || NonEmpty(carry) || NonEmpty(fight) || NonEmpty(death);
            }
        }

        private static bool NonEmpty(Sprite[] a) => a != null && a.Length > 0;
    }

    /// <summary>
    /// Библиотека анимаций юнитов: 7 типов × 4 направления = 28 сетов,
    /// в каждом до шести действий (спокойствие, движение, работа, переноска, сражение, смерть).
    /// Заполняется вручную в инспекторе; при отсутствии сета вид берёт статичный спрайт.
    /// </summary>
    [CreateAssetMenu(fileName = "UnitAnimations", menuName = "GorodTD/Unit Animations")]
    public sealed class UnitAnimationLibrary : ScriptableObject
    {
        /// <summary>Сколько сетов покрывает матрицу ТЗ: житель (4 костюма) + воин + дозорный + враг, по 4 направления.</summary>
        public const int ExpectedSetCount = 32;

        public List<UnitAnimationSet> sets = new List<UnitAnimationSet>();

        /// <summary>
        /// Точное совпадение → та же профессия и костюм в другом направлении → та же профессия.
        /// Вражеские и мирные сеты не смешиваются: у врага свои спрайты.
        /// </summary>
        public UnitAnimationSet Find(ProfessionId profession, UnitCostume costume, UnitFacing facing, bool enemy)
        {
            if (sets == null || sets.Count == 0) return null;

            UnitAnimationSet sameCostume = null;
            UnitAnimationSet sameProfession = null;

            for (int i = 0; i < sets.Count; i++)
            {
                var s = sets[i];
                if (s == null || !s.HasAnyFrames || s.enemy != enemy) continue;
                if (s.profession != profession) continue;

                if (s.costume == costume && s.facing == facing) return s;
                if (s.costume == costume && sameCostume == null) sameCostume = s;
                if (sameProfession == null) sameProfession = s;
            }

            return sameCostume != null ? sameCostume : sameProfession;
        }

        /// <summary>
        /// Поиск с запасным вариантом для врага. Пока листы unit_enemy_* не нарисованы,
        /// враг (в симуляции это Warrior) берёт мирный сет той же профессии — иначе он
        /// останется статичной заглушкой при наличии готовой анимации воина.
        /// </summary>
        public UnitAnimationSet Find(ProfessionId profession, UnitCostume costume, UnitFacing facing,
                                     bool enemy, bool allowPeacefulAsEnemyFallback)
        {
            var exact = Find(profession, costume, facing, enemy);
            if (exact != null) return exact;
            if (!enemy || !allowPeacefulAsEnemyFallback) return null;

            return Find(profession, costume, facing, false);
        }

        /// <summary>Есть ли в библиотеке хотя бы один вражеский сет с кадрами.</summary>
        public bool HasEnemySets
        {
            get
            {
                if (sets == null) return false;
                for (int i = 0; i < sets.Count; i++)
                    if (sets[i] != null && sets[i].enemy && sets[i].HasAnyFrames) return true;
                return false;
            }
        }

        /// <summary>Есть ли в библиотеке хотя бы один мирный сет с кадрами.</summary>
        public bool HasPeacefulSets
        {
            get
            {
                if (sets == null) return false;
                for (int i = 0; i < sets.Count; i++)
                    if (sets[i] != null && !sets[i].enemy && sets[i].HasAnyFrames) return true;
                return false;
            }
        }

        /// <summary>Сколько сетов заполнено — для отчёта в Console.</summary>
        public int CountFilled()
        {
            if (sets == null) return 0;

            int n = 0;
            for (int i = 0; i < sets.Count; i++)
                if (sets[i] != null && sets[i].HasAnyFrames) n++;

            return n;
        }
    }
}
