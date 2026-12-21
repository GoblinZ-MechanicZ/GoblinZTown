using System;
using System.Collections.Generic;
using Game.Config;
using Game.Contracts;
using Game.Entities;

namespace Game.AI
{
    /// <summary>
    /// Тревога и «Мобилизация» (GDD: тревога и мобилизация; HUD §17). Поля RuleConfig до этого были
    /// «заделом»: alarmRadius, alarmCooldown, mobilizeRadius, mobilizeCooldown,
    /// mobilizeReturnToWork. Здесь они наконец работают.
    ///
    /// Тревога — только сигнал. Враг внутри alarmRadius от ратуши включает
    /// «База атакована»; после последнего врага тревога держится alarmCooldown
    /// секунд, чтобы баннер не мигал на каждой волне.
    ///
    /// Мобилизация — приказ игрока (кнопка в HUD):
    ///   • жители бросают работу и груз (груз падает лутом, §10.5);
    ///   • их здания останавливаются через BuildingSystem.TryStop, прогресс
    ///     сохраняется (§8.3), башни с дозорными не трогаем;
    ///   • поднятые держатся у ратуши и ищут цели в mobilizeRadius, не гоняясь
    ///     за врагом через всю карту;
    ///   • бонусов к характеристикам нет — только поведение;
    ///   • кнопка перезаряжается mobilizeCooldown секунд с момента приказа.
    ///
    /// Автоотбой: если тревога была и стихла, приказ снимается сам — иначе игрок
    /// забудет «Отбой» и экономика встанет навсегда. Приказ, отданный до волны,
    /// сам не снимается: врагов ещё не видели, отбой только вручную.
    /// </summary>
    public sealed class MobilizationSystem : IMobilization
    {
        /// <summary>Шаг подхода к ратуше, секунды: на тике 10 Гц жители не должны бежать.</summary>
        private const float RallyStep = 0.35f;

        private readonly EntityRegistry _reg;
        private readonly BuildingSystem _buildings;
        private readonly UnitSystem _units;
        private readonly RuleConfig _rules;

        /// <summary>Здания, остановленные приказом: нужны для mobilizeReturnToWork.</summary>
        private readonly List<int> _stopped = new List<int>(8);

        /// <summary>Поднятые жители: счётчик для HUD, отбой идёт по списку.</summary>
        private readonly List<int> _mobilized = new List<int>(16);

        private float _alarmHold;
        private float _cooldown;
        private float _rallyTimer;
        private bool _active;
        private bool _sawEnemy;
        private int _messageSerial;
        private string _lastMessage = "";

        public bool AlarmActive { get; private set; }
        public int AlarmEnemyCount { get; private set; }
        public bool Active => _active;
        public int MobilizedCount => _mobilized.Count;
        public float CooldownLeft => _cooldown;
        public float CooldownTotal => Math.Max(0f, _rules != null ? _rules.mobilizeCooldown : 0f);
        public bool Ready => !_active && _cooldown <= 0f;
        public int MessageSerial => _messageSerial;
        public string LastMessage => _lastMessage;

        public MobilizationSystem(EntityRegistry reg, BuildingSystem buildings, UnitSystem units, RuleConfig rules)
        {
            _reg = reg;
            _buildings = buildings;
            _units = units;
            _rules = rules;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f || _reg == null || _rules == null) return;

            UpdateAlarm(dt);

            if (_cooldown > 0f)
                _cooldown = Math.Max(0f, _cooldown - dt);

            if (!_active) return;

            PruneMobilized();
            if (!_active) return;

            RallyTick(dt);

            if (_sawEnemy && !AlarmActive)
                Demobilize("Тревога снята: жители вернулись к работе");
        }

        // ------------------------------------------------------------ тревога

        private void UpdateAlarm(float dt)
        {
            AlarmEnemyCount = CountEnemiesNearHall(_rules.alarmRadius);

            if (AlarmEnemyCount > 0)
            {
                _alarmHold = Math.Max(0f, _rules.alarmCooldown);
                _sawEnemy = true;
            }
            else if (_alarmHold > 0f)
            {
                _alarmHold = Math.Max(0f, _alarmHold - dt);
            }

            AlarmActive = AlarmEnemyCount > 0 || _alarmHold > 0f;
        }

        private int CountEnemiesNearHall(int radius)
        {
            var hall = _reg.TownHall;
            if (hall == null || !hall.IsAlive) return 0;

            int r = Math.Max(1, radius);
            int n = 0;

            foreach (var u in _reg.AliveUnits())
            {
                if (u == null || u.IsDead || !u.IsEnemy) continue;
                if (MapRules.Distance(u.cell, hall.cell) <= r) n++;
            }

            return n;
        }

        // ------------------------------------------------------------ приказ

        public bool RequestToggle(out string message)
        {
            if (_active)
            {
                int was = _mobilized.Count;
                Demobilize(null);
                message = was > 0 ? $"Отбой. Работа возобновлена (было поднято: {was})" : "Отбой";
                return true;
            }

            if (_cooldown > 0f)
            {
                message = "Мобилизация перезаряжается: " + Ceil(_cooldown) + " с";
                return false;
            }

            int raised = Mobilize();
            if (raised <= 0)
            {
                message = "Некого мобилизовать: свободных жителей нет";
                return false;
            }

            message = $"Мобилизация: {raised} жителей держат оборону у ратуши";
            return true;
        }

        private int Mobilize()
        {
            var hall = _reg.TownHall;
            if (hall == null || !hall.IsAlive) return 0;

            _stopped.Clear();
            _mobilized.Clear();
            _rallyTimer = 0f;
            _sawEnemy = AlarmActive;

            // 1. Снимаем жителей со зданий ДО флага mobilized: TryStop сам освобождает
            //    работника, груз падает лутом, прогресс здания сохраняется (§8.3, §10.5).
            //    Башни не трогаем — там дозорные, они и так на посту.
            var buildings = new List<RuntimeBuilding>(_reg.AliveBuildings());
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null || !b.IsAlive || b.workerId < 0) continue;
                if (!_reg.units.TryGetValue(b.workerId, out var w) || w == null || w.IsDead) continue;
                if (!CanRaise(w)) continue;

                if (_buildings.TryStop(b.id, out _))
                    _stopped.Add(b.id);
            }

            // 2. Поднимаем самих жителей.
            var units = new List<RuntimeUnit>(_reg.AliveUnits());
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (!CanRaise(u)) continue;
                if (!_units.TryMobilize(u)) continue;
                _mobilized.Add(u.id);
            }

            if (_mobilized.Count == 0)
            {
                _stopped.Clear();
                return 0;
            }

            _active = true;
            _cooldown = Math.Max(0f, _rules.mobilizeCooldown);
            return _mobilized.Count;
        }

        private static bool CanRaise(RuntimeUnit u)
        {
            if (u == null || u.IsDead || u.IsEnemy) return false;
            if (u.mobilized) return false;
            if (u.IsCombat) return false;                          // воины воюют и без приказа
            if (u.profession == ProfessionId.Watchman) return false;
            return true;
        }

        // ------------------------------------------------------------ оборона у ратуши

        private void PruneMobilized()
        {
            for (int i = _mobilized.Count - 1; i >= 0; i--)
            {
                if (_reg.units.TryGetValue(_mobilized[i], out var u) && u != null && !u.IsDead) continue;
                _mobilized.RemoveAt(i);
            }

            if (_mobilized.Count == 0)
                Demobilize("Ополчение погибло: мобилизация снята");
        }

        private void RallyTick(float dt)
        {
            _rallyTimer += dt;
            if (_rallyTimer < RallyStep) return;
            _rallyTimer = 0f;

            var hall = _reg.TownHall;
            if (hall == null || !hall.IsAlive) return;

            for (int i = 0; i < _mobilized.Count; i++)
            {
                if (!_reg.units.TryGetValue(_mobilized[i], out var u) || u == null || u.IsDead) continue;
                if (u.state != UnitState.Free) continue;           // бой/переноску не прерываем
                // Держимся в двух шагах от ратуши: одна клетка на всех не годится —
                // остальные ополченцы стояли в очереди и выглядели залипшими.
                if (MapRules.Distance(u.cell, hall.cell) <= 2) continue;

                _units.MoveTowards(u, RallyCell(hall.cell, u));
            }
        }

        /// <summary>
        /// Клетка сбора: сосед ратуши, проходимый для этого жителя и ближайший к нему.
        /// Раньше брался первый подходящий сосед — все ополченцы шли в одну клетку,
        /// остальные вставали за ней и не двигались.
        /// </summary>
        private GridPos RallyCell(GridPos hall, RuntimeUnit u)
        {
            if (_reg.map != null)
            {
                bool found = false;
                GridPos best = hall;
                int bestD = int.MaxValue;

                for (int i = 0; i < Grid.Neighbours4.Length; i++)
                {
                    var n = Grid.Neighbours4[i];
                    int x = hall.x + n.x;
                    int y = hall.y + n.y;

                    if (!_reg.map.InBounds(x, y)) continue;
                    if (!Pathfinder.CanEnter(_reg, x, y, u)) continue;

                    int d = MapRules.Distance(new GridPos(x, y), u.cell);
                    if (d >= bestD) continue;

                    bestD = d;
                    best = new GridPos(x, y);
                    found = true;
                }

                if (found) return best;
            }

            return hall;
        }

        // ------------------------------------------------------------ отбой

        private void Demobilize(string message)
        {
            if (!_active)
            {
                _mobilized.Clear();
                _stopped.Clear();
                return;
            }

            for (int i = 0; i < _mobilized.Count; i++)
            {
                if (!_reg.units.TryGetValue(_mobilized[i], out var u) || u == null || u.IsDead) continue;
                _units.Demobilize(u);
            }

            _mobilized.Clear();
            _active = false;
            _sawEnemy = false;
            _rallyTimer = 0f;

            if (_rules.mobilizeReturnToWork) RestartStopped();

            _stopped.Clear();

            if (!string.IsNullOrEmpty(message))
            {
                _lastMessage = message;
                _messageSerial++;
            }
        }

        /// <summary>
        /// mobilizeReturnToWork = true: пробуем вернуть остановленные здания в работу.
        /// Работника назначает BuildingSystem.TryStart (может быть уже другой житель),
        /// поэтому «прежнее место» — это здание, а не конкретный юнит.
        /// </summary>
        private void RestartStopped()
        {
            for (int i = 0; i < _stopped.Count; i++)
            {
                if (!_reg.buildings.TryGetValue(_stopped[i], out var b) || b == null || !b.IsAlive) continue;
                if (b.state != BuildingState.Idle || b.workerId >= 0) continue;

                _buildings.TryStart(b.id, out _);
            }
        }

        private static int Ceil(float v) => (int)Math.Ceiling(v);
    }
}
