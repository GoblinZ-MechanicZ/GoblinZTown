using Game.Contracts;

namespace Game.Entities
{
    /// <summary>
    /// Флаг «Внимание» (ред. 28): ставится на клетку из окна тайла, ближайший
    /// свободный житель бежит проверять и выполняет ближайшую задачу (лут, ремонт).
    /// </summary>
    public sealed class AttentionFlag
    {
        public int id;
        public GridPos cell;
        public int workerId = -1;
        public float age;
    }
}
