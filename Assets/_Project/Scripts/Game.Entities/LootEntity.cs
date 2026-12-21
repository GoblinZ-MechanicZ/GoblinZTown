using Game.Contracts;

namespace Game.Entities
{
    public sealed class LootEntity
    {
        public int id;
        public ResourceId resource;
        public int amount;
        public GridPos cell;
        public float lifetime;
        public bool picked;
    }
}
