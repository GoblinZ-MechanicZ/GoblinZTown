using System;
using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    /// <summary>
    /// Один звук (ред. 36): список клипов-вариантов (при каждом воспроизведении берётся
    /// случайный) и параметры. Клипов нет — играет заглушка-тон (SoundPlaceholders).
    /// </summary>
    [Serializable]
    public sealed class SoundCue
    {
        [Tooltip("Подпись для инспектора и имя заглушки-тона.")]
        public string name = "";

        [Tooltip("Клипы-варианты: один выбирается случайно. Пусто — звучит заглушка-тон.")]
        public List<AudioClip> clips = new List<AudioClip>();

        [Range(0f, 1f)]
        [Tooltip("Базовая громкость звука до общей громкости и затухания.")]
        public float volume = 1f;

        [Range(0.5f, 2f)]
        [Tooltip("Высота тона.")]
        public float pitch = 1f;

        [Tooltip("Пауза между повторами этого звука, сек (антиспам). 0 — без паузы.")]
        public float cooldown = 0.15f;

        [Tooltip("Зациклить: музыка GBS и звук работающего здания.")]
        public bool loop;

        [Tooltip("Слышно только когда точка звука в видимой области камеры (бой, паника).")]
        public bool onlyInView;

        public bool HasClips => clips != null && clips.Count > 0;
    }

    /// <summary>Звук биома: клик по тайлу (ред. 36).</summary>
    [Serializable]
    public sealed class TileSound
    {
        [Tooltip("Номер биома = позиция в списке биомов ConfigRoot (0 вода … 5 руины).")]
        public int biome;

        public SoundCue cue = new SoundCue();
    }

    /// <summary>Звук статуса здания: покой, работа (лесопилка/каменоломня), повреждено, разрушено.</summary>
    [Serializable]
    public sealed class BuildingStateSound
    {
        [Tooltip("id здания = порядок в BuildingCatalog; -1 — для всех зданий.")]
        public int buildingId = -1;

        public BuildingState state;

        public SoundCue cue = new SoundCue();
    }

    /// <summary>Звук юнита при выборе: одно состояние — один звук.</summary>
    [Serializable]
    public sealed class UnitStateSound
    {
        public UnitState state;

        public SoundCue cue = new SoundCue();
    }

    /// <summary>
    /// Звук на начало кадра анимации (ред. 36): срабатывает один раз, когда кадр показан.
    /// У юнита направление не важно — только действие и номер кадра.
    /// </summary>
    [Serializable]
    public sealed class FrameSound
    {
        [Tooltip("true — кадр здания, false — кадр юнита.")]
        public bool building;

        [Tooltip("Для здания: id здания; -1 — для всех.")]
        public int buildingId = -1;

        [Tooltip("Для здания: состояние, чьи кадры звучат.")]
        public BuildingState state;

        [Tooltip("Для юнита: профессия.")]
        public ProfessionId profession;

        [Tooltip("Для юнита: звук для всех профессий (профессия не важна).")]
        public bool anyProfession;

        [Tooltip("Для юнита: действие (направление не важно).")]
        public UnitAction action;

        [Tooltip("Номер кадра с нуля.")]
        public int frame;

        public SoundCue cue = new SoundCue();
    }

    /// <summary>
    /// Звуки партии (ред. 36): GBS, клики по тайлам, статусы зданий и юнитов, бой и паника,
    /// кадровые звуки, лут, враг у врат, предупреждения. Громкость позиционных звуков
    /// линейно затухает от точки фокуса камеры (focusFadeRadius).
    /// </summary>
    [CreateAssetMenu(fileName = "SoundConfig", menuName = "GorodTD/Sound Config")]
    public sealed class SoundConfig : ScriptableObject
    {
        [Header("Затухание от точки фокуса камеры")]
        [Tooltip("Расстояние в мировых единицах, на котором громкость линейно падает до нуля. 0 — без затухания.")]
        public float focusFadeRadius = 14f;

        [Header("GBS — фоновая тема (без затухания)")]
        public SoundCue music = new SoundCue { name = "GBS", loop = true, cooldown = 0f };

        [Header("Тайлы: клик по клетке")]
        public List<TileSound> tileSounds = new List<TileSound>();

        [Header("Здания: 4 состояния (Idle, InProgress, Damaged, Destroyed)")]
        public List<BuildingStateSound> buildingSounds = new List<BuildingStateSound>();

        [Header("Башня")]
        public SoundCue towerAttack = new SoundCue { name = "Атака башни" };

        [Header("Юниты: выбор — по одному звуку на состояние")]
        public List<UnitStateSound> unitStateSounds = new List<UnitStateSound>();

        [Header("Кадры анимации: звук на начало кадра")]
        public List<FrameSound> frameSounds = new List<FrameSound>();

        [Header("Бой и паника (только в видимой области камеры)")]
        public SoundCue combat = new SoundCue { name = "Бой", onlyInView = true, cooldown = 0.2f };
        public SoundCue panic = new SoundCue { name = "Паника", onlyInView = true, cooldown = 1.2f };

        [Header("Приказы")]
        public SoundCue patrolOrder = new SoundCue { name = "Патруль" };
        public SoundCue attentionOrder = new SoundCue { name = "Внимание" };

        [Header("Ремонт здания")]
        public SoundCue repair = new SoundCue { name = "Ремонт", cooldown = 0.5f };

        [Header("Лут и враги")]
        [Tooltip("Звук на каждом луте: cooldown 0 — без паузы между соседними.")]
        public SoundCue loot = new SoundCue { name = "Лут", cooldown = 0f };
        [Tooltip("Звук на каждом враге у врат: cooldown 0 — без паузы между соседними.")]
        public SoundCue enemyAtGate = new SoundCue { name = "Враг у врат", cooldown = 0f };

        [Header("Предупреждения (без затухания)")]
        public SoundCue waveWarning = new SoundCue { name = "Волна", cooldown = 0f };
        public SoundCue baseAttack = new SoundCue { name = "База атакована", cooldown = 0f };

        [Header("Заглушки")]
        [Tooltip("Если у звука нет клипов — синтезировать простой тон в памяти.")]
        public bool generatePlaceholders = true;

        // ------------------------------------------------------------ поиск звука

        public SoundCue TileCue(int biome)
        {
            if (tileSounds == null) return null;

            for (int i = 0; i < tileSounds.Count; i++)
                if (tileSounds[i] != null && tileSounds[i].biome == biome) return tileSounds[i].cue;

            return null;
        }

        /// <summary>Звук состояния здания: сначала запись этого здания, потом общая (buildingId = -1).</summary>
        public SoundCue BuildingCue(int buildingId, BuildingState state)
        {
            SoundCue common = null;
            if (buildingSounds == null) return null;

            for (int i = 0; i < buildingSounds.Count; i++)
            {
                var e = buildingSounds[i];
                if (e == null || e.state != state) continue;
                if (e.buildingId == buildingId) return e.cue;
                if (e.buildingId < 0 && common == null) common = e.cue;
            }

            return common;
        }

        public SoundCue UnitCue(UnitState state)
        {
            var cue = FindUnitCue(state);

            // «Назначен» своего звука не имеет (ред. 36): это тот же работник на пути к месту —
            // берём звук «в работе», а нет его — звук свободного жителя.
            if (cue == null && state == UnitState.Assigned) cue = FindUnitCue(UnitState.Working);
            if (cue == null && state == UnitState.Assigned) cue = FindUnitCue(UnitState.Free);

            return cue;
        }

        private SoundCue FindUnitCue(UnitState state)
        {
            if (unitStateSounds == null) return null;

            for (int i = 0; i < unitStateSounds.Count; i++)
                if (unitStateSounds[i] != null && unitStateSounds[i].state == state) return unitStateSounds[i].cue;

            return null;
        }

        /// <summary>
        /// Звук кадра анимации. Для юнита направление не важно: ищем по действию и номеру кадра
        /// (точная профессия, иначе «любая профессия»). Для здания — по id и состоянию.
        /// </summary>
        public SoundCue FrameCue(bool building, int buildingId, ProfessionId profession, UnitAction action,
            BuildingState state, int frame)
        {
            if (frameSounds == null) return null;

            SoundCue common = null;

            for (int i = 0; i < frameSounds.Count; i++)
            {
                var f = frameSounds[i];
                if (f == null || f.building != building || f.frame != frame) continue;

                if (building)
                {
                    if (f.state != state) continue;
                    if (f.buildingId == buildingId) return f.cue;
                    if (f.buildingId < 0) common = f.cue;
                    continue;
                }

                if (f.action != action) continue;
                if (f.anyProfession) { common = f.cue; continue; }
                if (f.profession == profession) return f.cue;
            }

            return common;
        }

        /// <summary>
        /// Новый ассет создаётся с готовыми списками: 6 биомов, 4 состояния здания,
        /// 7 состояний юнита. Клипов нет — звучат заглушки-тоны, их можно подменить.
        /// </summary>
        private void Reset()
        {
            if (tileSounds == null) tileSounds = new List<TileSound>();
            if (tileSounds.Count == 0)
                for (int b = 0; b < 6; b++) tileSounds.Add(new TileSound { biome = b, cue = new SoundCue { name = "Биом " + b } });

            if (buildingSounds == null) buildingSounds = new List<BuildingStateSound>();
            if (buildingSounds.Count == 0)
            {
                buildingSounds.Add(new BuildingStateSound { buildingId = -1, state = BuildingState.Idle, cue = new SoundCue { name = "Здание: покой" } });
                buildingSounds.Add(new BuildingStateSound { buildingId = -1, state = BuildingState.InProgress, cue = new SoundCue { name = "Здание: работа", loop = true, cooldown = 0f } });
                buildingSounds.Add(new BuildingStateSound { buildingId = -1, state = BuildingState.Damaged, cue = new SoundCue { name = "Здание: повреждено" } });
                buildingSounds.Add(new BuildingStateSound { buildingId = -1, state = BuildingState.Destroyed, cue = new SoundCue { name = "Здание: разрушено", cooldown = 0f } });
            }

            if (unitStateSounds == null) unitStateSounds = new List<UnitStateSound>();
            if (unitStateSounds.Count == 0)
            {
                AddUnitState(UnitState.Free);
                AddUnitState(UnitState.Working);
                AddUnitState(UnitState.Hauling);
                AddUnitState(UnitState.Repairing);
                AddUnitState(UnitState.Fighting);
                AddUnitState(UnitState.Dead);
                AddUnitState(UnitState.Patrolling);
            }
        }

        private void AddUnitState(UnitState state)
        {
            unitStateSounds.Add(new UnitStateSound { state = state, cue = new SoundCue { name = "Юнит: " + state } });
        }
    }
}
