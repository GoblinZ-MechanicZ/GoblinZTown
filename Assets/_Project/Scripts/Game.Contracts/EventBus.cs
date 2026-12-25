using System;
using System.Collections.Generic;

namespace Game.Contracts
{
    public interface IMapGenerated { void OnMapGenerated(BiomeMap map); }
    public interface IRoadsBuilt { void OnRoadsBuilt(RoadMap roads); }
    public interface IMapReady { void OnMapReady(MapState map); }
    public interface IBuildingPlaced { void OnBuildingPlaced(int id, GridPos cell); }
    public interface IBuildingStatusChanged { void OnBuildingStatusChanged(int id, BuildingState from, BuildingState to); }
    public interface IBuildingDestroyed { void OnBuildingDestroyed(int id, GridPos cell); }
    public interface IBuildingDamaged { void OnBuildingDamaged(int id, int hp); }
    public interface IUnitSpawned { void OnUnitSpawned(int id, GridPos cell, ProfessionId profession); }
    public interface IUnitStateChanged { void OnUnitStateChanged(int id, UnitState from, UnitState to); }
    public interface IUnitDied { void OnUnitDied(int id, GridPos cell); }
    public interface IResourceChanged { void OnResourceChanged(ResourceId resource, int total); }
    public interface ITileChanged { void OnTileChanged(int x, int y); }
    public interface IGameOver { void OnGameOver(GameOverInfo info); }
    /// <summary>Волна просит создать врага у врат. variantIndex — номер варианта из RuleConfig.enemyVariants, -1 — враг по умолчанию (ред. 38).</summary>
    public interface IUnitSpawnCommand { void OnSpawnEnemy(GridPos cell, int variantIndex); }
    public interface IWaveStarted { void OnWaveStarted(int waveIndex); }

    /// <summary>Выстрел башни: от клетки к клетке — для стрелы-визуала (Game.MapView).</summary>
    public interface ITowerShot { void OnTowerShot(GridPos from, GridPos to); }

    /// <summary>Удар в бою (ред. 36): юнит атаковал — для звука боя.</summary>
    public interface IUnitAttack { void OnUnitAttack(int id, GridPos cell); }

    /// <summary>Начало кадра анимации юнита (ред. 36): действие и номер кадра, направление не важно.</summary>
    public interface IUnitAnimationFrame { void OnUnitAnimationFrame(ProfessionId profession, UnitAction action, int frame, GridPos cell); }

    /// <summary>Начало кадра анимации здания (ред. 36): id, состояние и номер кадра.</summary>
    public interface IBuildingAnimationFrame { void OnBuildingAnimationFrame(int buildingId, BuildingState state, int frame, GridPos cell); }

    public interface IEventBus
    {
        void Subscribe(object listener);
        void Unsubscribe(object listener);

        void PublishMapGenerated(BiomeMap map);
        void PublishRoadsBuilt(RoadMap roads);
        void PublishMapReady(MapState map);
        void PublishBuildingPlaced(int id, GridPos cell);
        void PublishBuildingStatusChanged(int id, BuildingState from, BuildingState to);
        void PublishBuildingDestroyed(int id, GridPos cell);
        void PublishBuildingDamaged(int id, int hp);
        void PublishUnitSpawned(int id, GridPos cell, ProfessionId profession);
        void PublishUnitStateChanged(int id, UnitState from, UnitState to);
        void PublishUnitDied(int id, GridPos cell);
        void PublishResourceChanged(ResourceId resource, int total);
        void PublishTileChanged(int x, int y);
        void PublishGameOver(GameOverInfo info);
        void PublishSpawnEnemy(GridPos cell, int variantIndex);
        void PublishWaveStarted(int waveIndex);
        void PublishTowerShot(GridPos from, GridPos to);
        void PublishUnitAttack(int id, GridPos cell);
        void PublishUnitAnimationFrame(ProfessionId profession, UnitAction action, int frame, GridPos cell);
        void PublishBuildingAnimationFrame(int buildingId, BuildingState state, int frame, GridPos cell);
    }

    /// <summary>
    /// Шина событий. Единственная связь между модулями помимо Game.Contracts.
    /// Подписка идемпотентна и безопасна для null.
    /// </summary>
    public sealed class EventBus : IEventBus
    {
        private readonly List<object> _listeners = new List<object>(64);

        public void Subscribe(object listener)
        {
            if (listener == null) return;
            if (_listeners.Contains(listener)) return;
            _listeners.Add(listener);
        }

        public void Unsubscribe(object listener)
        {
            if (listener == null) return;
            _listeners.Remove(listener);
        }

        public void PublishMapGenerated(BiomeMap m)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IMapGenerated h) h.OnMapGenerated(m);
        }

        public void PublishRoadsBuilt(RoadMap r)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IRoadsBuilt h) h.OnRoadsBuilt(r);
        }

        public void PublishMapReady(MapState m)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IMapReady h) h.OnMapReady(m);
        }

        public void PublishBuildingPlaced(int id, GridPos c)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IBuildingPlaced h) h.OnBuildingPlaced(id, c);
        }

        public void PublishBuildingStatusChanged(int id, BuildingState f, BuildingState t)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IBuildingStatusChanged h) h.OnBuildingStatusChanged(id, f, t);
        }

        public void PublishBuildingDestroyed(int id, GridPos c)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IBuildingDestroyed h) h.OnBuildingDestroyed(id, c);
        }

        public void PublishBuildingDamaged(int id, int hp)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IBuildingDamaged h) h.OnBuildingDamaged(id, hp);
        }

        public void PublishUnitSpawned(int id, GridPos c, ProfessionId p)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IUnitSpawned h) h.OnUnitSpawned(id, c, p);
        }

        public void PublishUnitStateChanged(int id, UnitState f, UnitState t)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IUnitStateChanged h) h.OnUnitStateChanged(id, f, t);
        }

        public void PublishUnitDied(int id, GridPos c)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IUnitDied h) h.OnUnitDied(id, c);
        }

        public void PublishResourceChanged(ResourceId r, int total)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IResourceChanged h) h.OnResourceChanged(r, total);
        }

        public void PublishTileChanged(int x, int y)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is ITileChanged h) h.OnTileChanged(x, y);
        }

        public void PublishGameOver(GameOverInfo i)
        {
            for (int k = 0; k < _listeners.Count; k++)
                if (_listeners[k] is IGameOver h) h.OnGameOver(i);
        }

        public void PublishSpawnEnemy(GridPos c, int variantIndex)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IUnitSpawnCommand h) h.OnSpawnEnemy(c, variantIndex);
        }

        public void PublishWaveStarted(int index)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IWaveStarted h) h.OnWaveStarted(index);
        }

        public void PublishTowerShot(GridPos from, GridPos to)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is ITowerShot h) h.OnTowerShot(from, to);
        }

        public void PublishUnitAttack(int id, GridPos cell)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IUnitAttack h) h.OnUnitAttack(id, cell);
        }

        public void PublishUnitAnimationFrame(ProfessionId profession, UnitAction action, int frame, GridPos cell)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IUnitAnimationFrame h) h.OnUnitAnimationFrame(profession, action, frame, cell);
        }

        public void PublishBuildingAnimationFrame(int buildingId, BuildingState state, int frame, GridPos cell)
        {
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] is IBuildingAnimationFrame h) h.OnBuildingAnimationFrame(buildingId, state, frame, cell);
        }
    }
}
