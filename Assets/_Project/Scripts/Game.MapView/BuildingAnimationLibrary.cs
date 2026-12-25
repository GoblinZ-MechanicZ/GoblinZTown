using System;
using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Кадры одного здания по состояниям (ред. 26): покой, работа, повреждение.
    /// Пустой массив — для этого состояния берётся статичный спрайт (BuildingSpriteBinding).
    /// Ред. 44: ещё и кадры разрушения — проигрываются один раз перед исчезновением здания.
    /// </summary>
    [Serializable]
    public sealed class BuildingAnimationSet
    {
        [Tooltip("id здания = порядок в BuildingCatalog")]
        public int buildingId;

        [Header("Кадры (пусто — статичный спрайт состояния)")]
        public Sprite[] idle;
        public Sprite[] work;
        public Sprite[] damaged;
        [Tooltip("Ред. 44: кадры разрушения — проигрываются один раз при гибели/сносе здания, " +
                 "после последнего кадра объект исчезает. Пусто — прежние 0,5 с статичного спрайта руин.")]
        public Sprite[] destroyed;

        [Tooltip("Кадров в секунду для всех состояний этого здания")]
        public float fps = 4f;

        /// <summary>Кадры ровно этого состояния, без подмены.</summary>
        public Sprite[] RawFrames(BuildingState state)
        {
            switch (state)
            {
                case BuildingState.InProgress: return work;
                case BuildingState.Damaged: return damaged;
                case BuildingState.Destroyed: return destroyed;
                default: return idle;
            }
        }

        /// <summary>
        /// Кадры для показа. Нет кадров у состояния — берём idle (здание живо), кроме «разрушено»:
        /// у разрушенного берутся только свои кадры (destroyed), иначе — статичный спрайт руин.
        /// </summary>
        public Sprite[] FramesFor(BuildingState state)
        {
            var direct = RawFrames(state);
            if (NonEmpty(direct)) return direct;
            if (state != BuildingState.Destroyed && NonEmpty(idle)) return idle;
            return null;
        }

        public bool HasAnyFrames => NonEmpty(idle) || NonEmpty(work) || NonEmpty(damaged) || NonEmpty(destroyed);

        /// <summary>Есть ли кадры разрушения (ред. 44).</summary>
        public bool HasDestroyedFrames => NonEmpty(destroyed);

        private static bool NonEmpty(Sprite[] a) => a != null && a.Length > 0;
    }

    /// <summary>
    /// Библиотека анимаций зданий: id здания → кадры покоя/работы/повреждения.
    /// Заполняется вручную в инспекторе (Assets/Resources/… .asset); пока сета нет,
    /// MapViewSystem рисует здание статичным спрайтом, как до ред. 26.
    /// </summary>
    [CreateAssetMenu(fileName = "BuildingAnimations", menuName = "GorodTD/Building Animations")]
    public sealed class BuildingAnimationLibrary : ScriptableObject
    {
        public List<BuildingAnimationSet> sets = new List<BuildingAnimationSet>();

        /// <summary>Сет здания с кадрами; null — кадров нет, работает статичный спрайт.</summary>
        public BuildingAnimationSet Find(int buildingId)
        {
            if (sets == null || sets.Count == 0) return null;

            for (int i = 0; i < sets.Count; i++)
            {
                var s = sets[i];
                if (s != null && s.buildingId == buildingId && s.HasAnyFrames) return s;
            }

            return null;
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
