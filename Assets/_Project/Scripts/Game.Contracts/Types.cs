using System;

namespace Game.Contracts
{
    public enum ResourceId { Stone = 0, Wood = 1, Food = 2, Gold = 3 }

    public enum ProfessionId { Resident = 0, Warrior = 1, Watchman = 2, Archer = 3 }

    /// <summary>Костюм жителя: зависит от того, что он добывает. Воин и дозорный всегда Free.</summary>
    public enum UnitCostume { Free = 0, Farmer = 1, Forester = 2, Miner = 3 }

    /// <summary>
    /// Четыре изометрических направления взгляда: вверх-вправо, вниз-вправо, вниз-влево,
    /// вверх-влево. Ред. 35: имена бывшие NE/SE/SW/NW, значения (0..3) те же — сохранённые
    /// ассеты и сцены (facing в них число) читаются без пересборки.
    /// </summary>
    public enum UnitFacing { RightUp = 0, RightDown = 1, LeftDown = 2, LeftUp = 3 }

    /// <summary>Действие для анимации: 6 штук по ТЗ.</summary>
    public enum UnitAction { Idle = 0, Walk = 1, Work = 2, Carry = 3, Fight = 4, Death = 5 }

    public enum BuildingCategory { Production, Housing, Military, Defense, Storage, Utility }

    public enum ProductionMode { Timer, Gather, None }

    public enum BuildingState { Idle, InProgress, Damaged, Destroyed }

    public enum UnitState { Free, Assigned, Working, Hauling, Repairing, Fighting, Dead, Patrolling }

    /// <summary>15 вариантов сегмента дороги: 4 конца, 4 угла, 2 прямых, 4 Т-образных, перекрёсток.</summary>
    public enum SegmentType
    {
        None = 0,
        EndN, EndE, EndS, EndW,
        CornerNE, CornerES, CornerSW, CornerWN,
        StraightNS, StraightEW,
        TeeNE, TeeES, TeeSW, TeeWN,
        Cross
    }

    public enum SortMode { SumXY, RowMajor }

    public enum TileVariantRule { Hash, Random, AllFirst }

    public enum UnitCategory { FreeResident, Worker, Warrior, Watchman }

    /// <summary>Координата на сетке. Сериализуется, сравнивается по значению.</summary>
    [Serializable]
    public struct GridPos : IEquatable<GridPos>
    {
        public int x;
        public int y;

        public GridPos(int x, int y)
        {
            this.x = x;
            this.y = y;
        }

        public bool Equals(GridPos other) => x == other.x && y == other.y;

        public override bool Equals(object obj) => obj is GridPos other && Equals(other);

        public override int GetHashCode() => (x * 397) ^ y;

        public static bool operator ==(GridPos a, GridPos b) => a.x == b.x && a.y == b.y;

        public static bool operator !=(GridPos a, GridPos b) => !(a == b);

        public override string ToString() => $"({x},{y})";
    }

    /// <summary>Утилиты сетки. Индексация row-major: index = y * sizeX + x.</summary>
    public static class Grid
    {
        public static readonly GridPos[] Neighbours4 =
        {
            new GridPos(0, 1), new GridPos(1, 0), new GridPos(0, -1), new GridPos(-1, 0)
        };

        public static int Index(int x, int y, int sizeX) => y * sizeX + x;

        public static int ToX(int index, int sizeX) => index % sizeX;

        public static int ToY(int index, int sizeX) => index / sizeX;

        public static bool InBounds(int x, int y, int sx, int sy)
            => x >= 0 && y >= 0 && x < sx && y < sy;

        public static bool IsPerimeter(int x, int y, int sx, int sy)
            => x == 0 || y == 0 || x == sx - 1 || y == sy - 1;
    }
}
