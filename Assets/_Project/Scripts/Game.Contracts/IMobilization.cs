namespace Game.Contracts
{
    /// <summary>
    /// Тревога и «Мобилизация» (GDD: тревога и мобилизация; HUD §17).
    /// Реализация живёт в Game.AI, а HUD видит только этот контракт:
    /// Game.UI не получает ссылку на Game.AI и не нарушает §20.
    /// </summary>
    public interface IMobilization
    {
        /// <summary>«База атакована»: враг в радиусе тревоги вокруг ратуши или удержание после него.</summary>
        bool AlarmActive { get; }

        /// <summary>Сколько врагов сейчас в радиусе тревоги (для текста баннера).</summary>
        int AlarmEnemyCount { get; }

        /// <summary>Приказ действует: жители бросили работу и держат оборону у ратуши.</summary>
        bool Active { get; }

        /// <summary>Сколько жителей поднято по тревоге.</summary>
        int MobilizedCount { get; }

        /// <summary>Остаток перезарядки кнопки, секунды.</summary>
        float CooldownLeft { get; }

        /// <summary>Полная перезарядка кнопки, секунды (для полоски/подписи).</summary>
        float CooldownTotal { get; }

        /// <summary>Кнопка готова: приказ не активен и перезарядка прошла.</summary>
        bool Ready { get; }

        /// <summary>Номер последнего системного сообщения (автоотбой, гибель ополчения).</summary>
        int MessageSerial { get; }

        /// <summary>Текст последнего системного сообщения.</summary>
        string LastMessage { get; }

        /// <summary>
        /// Нажатие кнопки: поднять жителей или дать отбой.
        /// true — действие выполнено; текст для HUD возвращается в message.
        /// </summary>
        bool RequestToggle(out string message);
    }
}
