namespace Game.Contracts
{
    /// <summary>
    /// Звук игры (ред. 36): единая точка воспроизведения для интерфейса и видов.
    /// Реализация — SoundRuntime в Game.Bootstrap. Поле может быть пустым: тогда
    /// вызовы просто пропускаются, звука нет.
    /// </summary>
    public interface ISoundService
    {
        /// <summary>Клик по тайлу: звук биома (вода, лес, горы, руины…).</summary>
        void PlayTile(int biome, GridPos cell);

        /// <summary>Выбор юнита: звук по состоянию (Free, Working, …, Dead).</summary>
        void PlayUnitState(UnitState state, GridPos cell);

        /// <summary>Приказ патруля назначен.</summary>
        void PlayPatrolOrder(GridPos cell);

        /// <summary>Флаг «Внимание» поставлен.</summary>
        void PlayAttentionOrder(GridPos cell);
    }
}
