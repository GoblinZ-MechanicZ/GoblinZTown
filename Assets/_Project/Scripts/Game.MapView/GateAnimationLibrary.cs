using System.Collections.Generic;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Анимации врат: по набору на сторону периметра. Имя ассета — GateAnimations.asset,
    /// как UnitAnimations.asset у юнитов.
    /// </summary>
    [CreateAssetMenu(fileName = "GateAnimations", menuName = "GorodTD/Gate Animations")]
    public sealed class GateAnimationLibrary : ScriptableObject
    {
        [Tooltip("Кадров в секунду для всех врат")]
        public float fps = 6f;

        public List<GateAnimationSet> sets = new List<GateAnimationSet>();

        public GateAnimationSet Find(int side)
        {
            if (sets == null) return null;

            for (int i = 0; i < sets.Count; i++)
            {
                var s = sets[i];
                if (s != null && s.side == side && s.Usable) return s;
            }

            return null;
        }

        public int CountUsable()
        {
            if (sets == null) return 0;

            int n = 0;
            for (int i = 0; i < sets.Count; i++)
                if (sets[i] != null && sets[i].Usable) n++;

            return n;
        }
    }
}
