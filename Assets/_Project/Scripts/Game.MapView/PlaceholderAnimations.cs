using Game.Contracts;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// Заглушки анимаций: собирает UnitAnimationLibrary в рантайме, чтобы 4 направления,
    /// 4 костюма и 6 действий были видны без единого PNG-файла.
    /// 7 типов (житель × 4 костюма, воин, дозорный, враг) × 4 направления = 28 сетов.
    /// Кадры общие для всех направлений: круг симметричен, направление видно только на настоящих спрайтах.
    /// </summary>
    public static class PlaceholderAnimations
    {
        public const int FrameSize = 20;
        public const float Fps = 8f;

        /// <summary>Создаёт библиотеку с 28 сетами. Вызывать один раз при старте, если не назначен .asset.</summary>
        public static UnitAnimationLibrary CreateLibrary()
        {
            var lib = ScriptableObject.CreateInstance<UnitAnimationLibrary>();
            lib.name = "PlaceholderUnitAnimations";

            Add(lib, ProfessionId.Resident, UnitCostume.Free, false, new Color(0.90f, 0.87f, 0.72f));
            Add(lib, ProfessionId.Resident, UnitCostume.Farmer, false, new Color(0.55f, 0.78f, 0.32f));
            Add(lib, ProfessionId.Resident, UnitCostume.Forester, false, new Color(0.62f, 0.42f, 0.22f));
            Add(lib, ProfessionId.Resident, UnitCostume.Miner, false, new Color(0.58f, 0.60f, 0.66f));

            Add(lib, ProfessionId.Warrior, UnitCostume.Free, false, new Color(0.82f, 0.28f, 0.28f));
            Add(lib, ProfessionId.Watchman, UnitCostume.Free, false, new Color(0.32f, 0.58f, 0.88f));
            Add(lib, ProfessionId.Archer, UnitCostume.Free, false, new Color(0.75f, 0.55f, 0.25f));
            Add(lib, ProfessionId.Warrior, UnitCostume.Free, true, new Color(0.42f, 0.08f, 0.10f));

            return lib;
        }

        private static void Add(UnitAnimationLibrary lib, ProfessionId profession, UnitCostume costume,
            bool enemy, Color color)
        {
            // Смерть — четыре кадра: 4 / 8 fps = 0.5 с, как требует §8.5 для разрушения зданий.
            var idle = new[] { Face(color, 1f, 0, 0), Face(color, 1f, 0, 1) };
            var walk = new[] { Face(color, 1f, 0, 0), Face(color, 1f, 1, 1), Face(color, 1f, 0, 0), Face(color, 1f, -1, 1) };
            var work = new[] { Face(color, 1f, 0, 0), Face(color, 1f, 1, -1), Face(color, 1f, 0, 0), Face(color, 1f, -1, -1) };
            var carry = new[] { Face(color, 1f, 0, 0), Face(color, 1f, 0, 1), Face(color, 1f, 0, 0) };
            var fight = new[] { Face(color, 1f, 0, 0), Face(color, 1f, 1, 0), Face(color, 1f, -1, 0) };
            var death = new[]
            {
                Face(color, 1f, 0, 0), Face(color, 0.85f, 0, 0),
                Face(color, 0.65f, 0, -1), Face(color, 0.45f, 0, -1)
            };

            for (int f = 0; f < 4; f++)
            {
                lib.sets.Add(new UnitAnimationSet
                {
                    profession = profession,
                    costume = costume,
                    enemy = enemy,
                    facing = (UnitFacing)f,
                    idle = idle,
                    walk = walk,
                    work = work,
                    carry = carry,
                    fight = fight,
                    death = death,
                    fps = Fps
                });
            }
        }

        private static Sprite Face(Color color, float scale, int dx, int dy)
        {
            return FallbackSprites.CreateCircle(FrameSize, color, scale, dx, dy);
        }
    }
}
