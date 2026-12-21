namespace Game.Contracts
{
    [System.Serializable]
    public struct ResourceAmount
    {
        public ResourceId resource;
        public int amount;

        public ResourceAmount(ResourceId r, int a)
        {
            resource = r;
            amount = a;
        }
    }

    public readonly struct AttackProfile
    {
        public readonly int damage;
        public readonly float range;
        public readonly float cooldown;

        public AttackProfile(int dmg, float range, float cooldown)
        {
            damage = dmg;
            this.range = range;
            this.cooldown = cooldown;
        }

        public bool CanAttack => damage > 0;
    }

    public readonly struct UpkeepProfile
    {
        public readonly int food;
        public readonly int gold;

        public UpkeepProfile(int food, int gold)
        {
            this.food = food;
            this.gold = gold;
        }
    }

    public readonly struct LootItem
    {
        public readonly ResourceId resource;
        public readonly int amount;
        public readonly GridPos cell;

        public LootItem(ResourceId r, int a, GridPos c)
        {
            resource = r;
            amount = a;
            cell = c;
        }
    }

    public readonly struct GameOverInfo
    {
        public readonly bool win;

        public GameOverInfo(bool w)
        {
            win = w;
        }
    }
}
