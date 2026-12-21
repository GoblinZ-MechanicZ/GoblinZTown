namespace Game.Contracts
{
    public enum SoundId
    {
        None = 0,
        UnitDied, BuildingDestroyed, BuildingDamaged, BuildingStatusChanged,
        WaveStarted, GameOver, ArrowShot
    }

    public interface IAudioService
    {
        void Play(SoundId id);
        void StopAll();
    }

    /// <summary>Заглушка звука: звук в текущей версии не реализован (GDD §33).</summary>
    public sealed class NullAudioService : IAudioService
    {
        public void Play(SoundId id) { }

        public void StopAll() { }
    }
}
