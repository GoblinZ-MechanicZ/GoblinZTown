using System;
using Game.AI;
using Game.Combat;
using Game.Config;
using Game.Contracts;
using Game.Economy;
using Game.Entities;
using UnityEngine;

namespace Game.Bootstrap
{
    /// <summary>Фиксированный тик (GDD: 10 Гц) + порядок обновления систем.</summary>
    public sealed class GameLoop : MonoBehaviour, IUnitSpawnCommand, IWaveStarted
    {
        public EntityRegistry Registry;
        public BuildingSystem Buildings;
        public UnitSystem Units;
        public CombatSystem Combat;
        public EconomySystem Economy;
        public CowSystem Cows;
        public AiSystem Ai;
        public MobilizationSystem Mobilization;
        public MapState Map;
        public RuleConfig Rules;
        public IEventBus Bus;

        public Action<bool> OnGameEnded;

        private float _accumulator;
        private float _tickDt;
        private bool _ended;

        public void Initialize()
        {
            _tickDt = 1f / Mathf.Max(1, Rules != null ? Rules.tickRate : 10);
            _accumulator = 0f;
            _ended = false;
        }

        public void OnSpawnEnemy(GridPos cell, int variantIndex)
        {
            if (Units == null || Registry == null) return;

            var spawn = cell;

            if (!Pathfinder.TryFindFreeCell(Registry, cell, 3, out var free))
            {
                Debug.LogWarning($"[Waves] Нет свободной клетки рядом с входом {cell}");
                return;
            }

            spawn = free;

            // Ред. 38: вариант врага из RuleConfig.enemyVariants — профессия и свои характеристики.
            // Номера нет (-1) — враг по умолчанию: воин с профилем ConfigRoot.enemyProfession.
            ProfessionId profession = ProfessionId.Warrior;
            ProfessionConfig stats = null;

            if (Rules != null && Rules.enemyVariants != null
                && variantIndex >= 0 && variantIndex < Rules.enemyVariants.Count)
            {
                var v = Rules.enemyVariants[variantIndex];
                if (v != null)
                {
                    profession = v.profession;
                    stats = v.stats;
                }
            }

            Units.Spawn(profession, spawn, true, -1, stats);
        }

        public void OnWaveStarted(int waveIndex) { }

        private void Update()
        {
            if (_ended || Registry == null || Rules == null) return;

            _accumulator += Time.deltaTime;

            int guard = 0;
            while (_accumulator >= _tickDt && guard++ < 10)
            {
                _accumulator -= _tickDt;
                Tick(_tickDt);
                if (_ended) return;
            }
        }

        private void Tick(float dt)
        {
            Buildings.Tick(dt);
            Units.Tick(dt);

            // Тревога и приказ обновляются до боя: иначе ополчение получит
            // цели на тик позже и пропустит первый удар.
            if (Mobilization != null) Mobilization.Tick(dt);

            Ai.Tick(dt);
            Combat.Tick(dt);
            Economy.Tick(dt);
            // Ред. 45: коровы — после экономики: пища уже списана за содержание,
            // и стадо догоняет её количество в этом же тике.
            if (Cows != null) Cows.Tick(dt);
            DrainDamageQueue();

            if (Economy.CheckVictory())
            {
                End(true);
                return;
            }

            var th = Registry.TownHall;
            if (Rules.loseOnTownHallDestroyed && (th == null || !th.IsAlive)) End(false);
        }

        private void DrainDamageQueue()
        {
            var q = Registry.buildingDamageQueue;
            if (q.Count == 0) return;

            for (int i = 0; i < q.Count; i++)
            {
                var ticket = q[i];
                if (!Registry.buildings.TryGetValue(ticket.buildingId, out var b)) continue;
                if (b == null || !b.IsAlive) continue;
                if (ticket.amount <= 0) continue;

                Buildings.ApplyDamage(b, ticket.amount);
            }

            q.Clear();
        }

        private void End(bool win)
        {
            if (_ended) return;
            _ended = true;

            Bus.PublishGameOver(new GameOverInfo(win));
            OnGameEnded?.Invoke(win);

            if (win)
            {
                int gold = Registry.TownHall != null ? Registry.TownHall.gatheredBuffer : 0;
                RunContext.LifetimeGoldEarned += gold;
                RunContext.GamesWon++;
            }

            RunContext.GamesPlayed++;
        }
    }
}
