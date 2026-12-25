using Game.Contracts;

namespace Game.Entities
{
    /// <summary>
    /// Состояние коровы (ред. 45): «гуляет» или «ждёт». Других нет — у коровы две
    /// анимации, и состояние задаёт, какая из них играет.
    /// </summary>
    public enum CowState
    {
        Waiting = 0,
        Walking = 1
    }

    /// <summary>
    /// Направление коровы (ред. 46): двух достаточно. «Вправо» — это и право-верх, и
    /// право-низ; «влево» — лево-верх и лево-низ (как у UnitFacing: вправо, когда
    /// мировая координата x растёт, то есть клеточная разница dx − dy не отрицательна).
    /// </summary>
    public enum CowFacing
    {
        Right = 0,
        Left = 1
    }

    /// <summary>
    /// Корова (ред. 45). Это объект карты, а не юнит и не лут: она не считается в населении,
    /// не входит в голод, тревогу и мобилизацию, не выбирается тапом, не имеет здоровья и
    /// не атакует. Живёт отдельным списком в реестре.
    /// </summary>
    public sealed class CowEntity
    {
        public int id;
        public GridPos cell;

        /// <summary>«Гуляет» (идёт на соседнюю клетку) или «ждёт» (стоит).</summary>
        public CowState state = CowState.Waiting;

        /// <summary>Куда смотрит: вправо или влево. Меняется на шаге, на паузе остаётся.</summary>
        public CowFacing facing = CowFacing.Right;

        /// <summary>Ферма, вокруг которой корова гуляет; id ратуши, если ферм нет.</summary>
        public int farmId = -1;

        /// <summary>Центр прогулки: клетка фермы (или ратуши).</summary>
        public GridPos homeCell;

        /// <summary>Отсчёт до конца текущего ожидания или шага, секунды.</summary>
        public float timer;
    }
}
