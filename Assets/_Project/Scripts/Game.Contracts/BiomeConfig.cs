namespace Game.Contracts
{
    /// <summary>Описание биома для генератора (не ScriptableObject — данные, а не ассет).</summary>
    public sealed class BiomeDef
    {
        public int id;
        public string name;
        public ResourceId? resource;
        public int durability = -1;
        public int resourceWeight = 10;
        public int passability = 10;
        public bool buildable;
        public bool isRuin;
        public bool isClearing;
    }
}
