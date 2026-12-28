using System.Collections.Generic;
using Game.Config;
using Game.Contracts;
using Game.Entities;
using Game.MapView;
using UnityEngine;

namespace Game.Bootstrap
{
    /// <summary>
    /// Звук партии (ред. 36). Слушает шину событий и опрашивает реестр, звуки берёт из
    /// SoundConfig: у каждого — список клипов-вариантов либо заглушка-тон.
    /// Позиционные звуки (тайл, здания, юниты, бой, лут, враг) линейно затухают от точки
    /// фокуса камеры (SoundConfig.focusFadeRadius); бой и паника слышны только в видимой
    /// области камеры (флаг onlyInView у звука). Общая громкость — SoundSettings (меню «Настройки»).
    /// </summary>
    public sealed class SoundRuntime : MonoBehaviour, ISoundService, IUnitSpawned, IUnitStateChanged,
        IUnitAttack, IUnitAnimationFrame, IBuildingAnimationFrame, IBuildingStatusChanged,
        IWaveStarted, ITowerShot
    {
        private const int MaxVoices = 16;

        private SoundConfig _cfg;
        private EntityRegistry _reg;
        private IMobilization _mob;
        private Camera _cam;

        private readonly List<AudioSource> _voices = new List<AudioSource>();
        private readonly Dictionary<SoundCue, float> _lastPlayed = new Dictionary<SoundCue, float>();
        private readonly Dictionary<SoundCue, AudioClip> _placeholderClips = new Dictionary<SoundCue, AudioClip>();

        private sealed class LoopVoice
        {
            public SoundCue cue;
            public Vector3 world;
            public bool positional;
            public AudioSource source;
        }

        private readonly Dictionary<string, LoopVoice> _loops = new Dictionary<string, LoopVoice>();

        private readonly HashSet<int> _seenLoot = new HashSet<int>();
        private readonly HashSet<int> _fleeing = new HashSet<int>();
        private readonly HashSet<int> _fleeingNow = new HashSet<int>();
        private bool _alarmWasActive;

        // ------------------------------------------------------------ включение

        public void Init(SoundConfig cfg, EntityRegistry reg, IEventBus bus, IMobilization mob, Camera cam)
        {
            _cfg = cfg;
            _reg = reg;
            _mob = mob;
            _cam = cam != null ? cam : Camera.main;

            EnsureListener();

            if (bus != null) bus.Subscribe(this);
            if (_cfg == null) return;

            if (_cfg.music != null)
            {
                if (_cfg.music.loop) StartLoop("music", _cfg.music, Vector3.zero, false);
                else PlayCue(_cfg.music, Vector3.zero, false);
            }
        }

        /// <summary>Без AudioListener в сцене Unity не играет звук: ставим на главную камеру, если его нет.</summary>
        private void EnsureListener()
        {
            if (_cam == null) return;
            if (_cam.GetComponent<AudioListener>() != null) return;
            if (FindAnyListener() != null) return;

            _cam.gameObject.AddComponent<AudioListener>();
        }

        private static AudioListener FindAnyListener()
        {
#if UNITY_2022_2_OR_NEWER
            return Object.FindFirstObjectByType<AudioListener>();
#else
            return Object.FindObjectOfType<AudioListener>();
#endif
        }

        private void OnDestroy()
        {
            var keys = new List<string>(_loops.Keys);
            for (int i = 0; i < keys.Count; i++) StopLoop(keys[i]);
        }

        // ------------------------------------------------------------ опрос реестра

        private void Update()
        {
            if (_cfg == null) return;

            PollLoot();
            PollFleeing();
            PollAlarm();
            UpdateLoops();
        }

        /// <summary>Новый лут (клип или карманные деньги врага) — звук на его клетке.</summary>
        private void PollLoot()
        {
            if (_reg == null) return;

            for (int i = 0; i < _reg.loots.Count; i++)
            {
                var loot = _reg.loots[i];
                if (loot == null || loot.picked) continue;
                if (_seenLoot.Add(loot.id)) PlayCue(_cfg.loot, World(loot.cell), true);
            }

            if (_seenLoot.Count > 1024)
            {
                _seenLoot.Clear();
                for (int i = 0; i < _reg.loots.Count; i++)
                    if (_reg.loots[i] != null) _seenLoot.Add(_reg.loots[i].id);
            }
        }

        /// <summary>Паника: мирный житель только что побежал от врага.</summary>
        private void PollFleeing()
        {
            if (_reg == null) return;

            _fleeingNow.Clear();

            foreach (var u in _reg.AliveUnits())
            {
                if (!u.fleeing) continue;

                _fleeingNow.Add(u.id);
                if (!_fleeing.Contains(u.id)) PlayCue(_cfg.panic, World(u.cell), true);
            }

            _fleeing.Clear();
            _fleeing.UnionWith(_fleeingNow);
        }

        /// <summary>Тревога «база атакована» — один раз на переход из тишины в тревогу.</summary>
        private void PollAlarm()
        {
            bool alarm = _mob != null && _mob.AlarmActive;
            if (alarm && !_alarmWasActive) PlayCue(_cfg.baseAttack, Vector3.zero, false);
            _alarmWasActive = alarm;
        }

        // ------------------------------------------------------------ ISoundService

        public void PlayTile(int biome, GridPos cell)
        {
            if (_cfg == null) return;
            PlayCue(_cfg.TileCue(biome), World(cell), true);
        }

        public void PlayUnitState(UnitState state, GridPos cell)
        {
            if (_cfg == null) return;
            PlayCue(_cfg.UnitCue(state), World(cell), true);
        }

        public void PlayPatrolOrder(GridPos cell)
        {
            if (_cfg == null) return;
            PlayCue(_cfg.patrolOrder, World(cell), true);
        }

        public void PlayAttentionOrder(GridPos cell)
        {
            if (_cfg == null) return;
            PlayCue(_cfg.attentionOrder, World(cell), true);
        }

        // ------------------------------------------------------------ события шины

        public void OnUnitSpawned(int id, GridPos cell, ProfessionId profession)
        {
            if (_cfg == null || _reg == null) return;

            // Врага волна ставит у врат входа — звук «враг у врат» на каждого.
            if (_reg.units.TryGetValue(id, out var u) && u.IsEnemy)
                PlayCue(_cfg.enemyAtGate, World(cell), true);
        }

        public void OnUnitStateChanged(int id, UnitState from, UnitState to)
        {
            if (_cfg == null || to != UnitState.Repairing) return;

            GridPos cell = default;
            if (_reg != null && _reg.units.TryGetValue(id, out var u)) cell = u.cell;

            PlayCue(_cfg.repair, World(cell), true);
        }

        public void OnUnitAttack(int id, GridPos cell)
        {
            if (_cfg == null) return;

            // Дозорный в башне стреляет — этот выстрел озвучит звук башни (OnTowerShot).
            if (IsTowerShotFromCell(id, cell)) return;

            PlayCue(_cfg.combat, World(cell), true);
        }

        public void OnTowerShot(GridPos from, GridPos to)
        {
            if (_cfg == null || _reg == null || _reg.map == null) return;
            if (!_reg.map.InBounds(from.x, from.y)) return;

            // Выстрел башни — от клетки со зданием. Выстрел лучника — от клетки юнита,
            // его озвучивает звук боя.
            if (_reg.map.Get(from).buildingId < 0) return;

            PlayCue(_cfg.towerAttack, World(from), true);
        }

        public void OnUnitAnimationFrame(ProfessionId profession, UnitAction action, int frame, GridPos cell)
        {
            if (_cfg == null) return;

            var cue = _cfg.FrameCue(false, -1, profession, action, default, frame);
            PlayCue(cue, World(cell), true);
        }

        public void OnBuildingAnimationFrame(int buildingId, BuildingState state, int frame, GridPos cell)
        {
            if (_cfg == null) return;

            var cue = _cfg.FrameCue(true, buildingId, default, default, state, frame);
            PlayCue(cue, World(cell), true);
        }

        public void OnBuildingStatusChanged(int id, BuildingState from, BuildingState to)
        {
            if (_cfg == null) return;

            GridPos cell = default;
            if (_reg != null && _reg.buildings.TryGetValue(id, out var b) && b != null) cell = b.cell;

            string key = "building:" + id;
            SoundCue cue = _cfg.BuildingCue(id, to);

            // «В работе» (лесопилка, каменоломня) — петля, пока здание в этом состоянии.
            if (cue != null && cue.loop)
            {
                StartLoop(key, cue, World(cell), true);
                return;
            }

            StopLoop(key);
            PlayCue(cue, World(cell), true);
        }

        public void OnWaveStarted(int waveIndex)
        {
            if (_cfg == null) return;
            PlayCue(_cfg.waveWarning, Vector3.zero, false);
        }

        private bool IsTowerShotFromCell(int unitId, GridPos cell)
        {
            if (_reg == null || _reg.map == null) return false;
            if (!_reg.map.InBounds(cell.x, cell.y)) return false;
            if (_reg.map.Get(cell).buildingId < 0) return false;

            return _reg.units.TryGetValue(unitId, out var u) && u.profession == ProfessionId.Watchman;
        }

        // ------------------------------------------------------------ воспроизведение

        private void PlayCue(SoundCue cue, Vector3 world, bool positional)
        {
            if (cue == null) return;

            // Ред. 55: общая громкость × канал (музыка или звуки).
            float master = SoundSettings.Volume * ChannelVolume(cue);
            if (master <= 0.001f) return;

            if (cue.onlyInView && !IsVisible(world)) return;

            float att = positional ? Attenuation(world) : 1f;
            float vol = cue.volume * att * master;
            if (vol <= 0.001f) return;

            float now = Time.unscaledTime;
            if (cue.cooldown > 0f && _lastPlayed.TryGetValue(cue, out float last) && now - last < cue.cooldown) return;
            _lastPlayed[cue] = now;

            AudioClip clip = PickClip(cue);
            if (clip == null) return;

            AudioSource src = GetVoice();
            if (src == null) return;

            src.clip = clip;
            src.loop = false;
            src.pitch = Mathf.Max(0.1f, cue.pitch);
            src.volume = Mathf.Clamp01(vol);
            src.Play();
        }

        private void StartLoop(string key, SoundCue cue, Vector3 world, bool positional)
        {
            if (cue == null || string.IsNullOrEmpty(key)) return;

            if (_loops.TryGetValue(key, out var playing) && playing != null)
            {
                if (playing.cue == cue) { playing.world = world; return; }
                StopLoop(key);
            }

            AudioClip clip = PickClip(cue);
            if (clip == null) return;

            var go = new GameObject("Loop_" + key);
            go.transform.SetParent(transform, false);

            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.reverbZoneMix = 0f;
            src.loop = true;
            src.clip = clip;
            src.pitch = Mathf.Max(0.1f, cue.pitch);
            src.volume = LoopVolume(cue, world, positional);
            src.Play();

            _loops[key] = new LoopVoice { cue = cue, world = world, positional = positional, source = src };
        }

        private void StopLoop(string key)
        {
            if (!_loops.TryGetValue(key, out var v)) return;

            _loops.Remove(key);
            if (v != null && v.source != null) Destroy(v.source.gameObject);
        }

        private void UpdateLoops()
        {
            foreach (var pair in _loops)
            {
                var v = pair.Value;
                if (v == null || v.source == null) continue;
                v.source.volume = LoopVolume(v.cue, v.world, v.positional);
            }
        }

        private float LoopVolume(SoundCue cue, Vector3 world, bool positional)
        {
            if (cue == null) return 0f;

            // Ред. 55: общая громкость × канал (музыка или звуки).
            float master = SoundSettings.Volume * ChannelVolume(cue);
            if (master <= 0.001f) return 0f;
            if (cue.onlyInView && !IsVisible(world)) return 0f;

            float att = positional ? Attenuation(world) : 1f;
            return Mathf.Clamp01(cue.volume * att * master);
        }

        /// <summary>
        /// Ред. 55: громкость канала. Музыка (GBS, поле music в SoundConfig) идёт по
        /// SoundSettings.MusicVolume, все остальные звуки — по SoundSettings.SfxVolume.
        /// </summary>
        private float ChannelVolume(SoundCue cue)
        {
            bool isMusic = _cfg != null && ReferenceEquals(cue, _cfg.music);
            return isMusic ? SoundSettings.MusicVolume : SoundSettings.SfxVolume;
        }

        // ------------------------------------------------------------ голоса, клипы, затухание

        private AudioSource GetVoice()
        {
            for (int i = 0; i < _voices.Count; i++)
                if (_voices[i] != null && !_voices[i].isPlaying) return _voices[i];

            if (_voices.Count >= MaxVoices) return null;

            var go = new GameObject("Voice_" + _voices.Count);
            go.transform.SetParent(transform, false);

            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.reverbZoneMix = 0f;
            _voices.Add(src);
            return src;
        }

        /// <summary>Случайный клип из списка вариантов; нет клипов — заглушка-тон (один на звук).</summary>
        private AudioClip PickClip(SoundCue cue)
        {
            if (cue.clips != null && cue.clips.Count > 0)
            {
                int n = cue.clips.Count;
                int start = UnityEngine.Random.Range(0, n);

                for (int k = 0; k < n; k++)
                {
                    var c = cue.clips[(start + k) % n];
                    if (c != null) return c;
                }
            }

            if (_cfg == null || !_cfg.generatePlaceholders) return null;

            if (_placeholderClips.TryGetValue(cue, out var ph) && ph != null) return ph;

            string key = string.IsNullOrEmpty(cue.name) ? "cue" : cue.name;
            ph = SoundPlaceholders.Create(key, cue.loop);
            _placeholderClips[cue] = ph;
            return ph;
        }

        /// <summary>Линейное затухание от точки фокуса камеры: 1 в фокусе, 0 на focusFadeRadius.</summary>
        private float Attenuation(Vector3 world)
        {
            if (_cfg == null) return 1f;

            float radius = _cfg.focusFadeRadius;
            if (radius <= 0.01f || _cam == null) return 1f;

            Vector3 focus = _cam.transform.position;
            float dx = focus.x - world.x;
            float dy = focus.y - world.y;
            float d = Mathf.Sqrt(dx * dx + dy * dy);

            return Mathf.Clamp01(1f - d / radius);
        }

        private bool IsVisible(Vector3 world)
        {
            if (_cam == null) return true;

            Vector3 vp = _cam.WorldToViewportPoint(new Vector3(world.x, world.y, 0f));
            return vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
        }

        private static Vector3 World(GridPos cell) => Isometry.ToWorld(cell.x, cell.y, 0f);
    }
}
