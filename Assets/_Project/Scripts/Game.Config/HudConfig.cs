using UnityEngine;

namespace Game.Config
{
    /// <summary>
    /// Оформление HUD (GDD §17): фоны, иконки, кнопки, размеры и цвета.
    /// Все поля необязательны: если спрайт не задан, HUD рисует однотонную плашку,
    /// поэтому игра запускается и без ассета.
    /// </summary>
    [CreateAssetMenu(fileName = "HudConfig", menuName = "GorodTD/HUD Config")]
    public sealed class HudConfig : ScriptableObject
    {
        [Header("Фоны и рамки")]
        [Tooltip("Общий фон панелей. Используется там, где для конкретной панели свой фон не задан.")]
        public Sprite panelBackground;
        [Tooltip("Фон верхней панели: ресурсы и прогресс-бар победы.")]
        public Sprite topBarBackground;
        [Tooltip("Фон панели информации: всплывающее окно с названием выделенного объекта, сообщения, экран победы и поражения.")]
        public Sprite infoPanelBackground;
        [Tooltip("Фон полосы заголовка в панели информации — там, где выводится название выделенного объекта. Пусто — заголовок рисуется прямо на фоне панели.")]
        public Sprite infoTitleBackground;
        [Tooltip("Фон панели строительства: правая колонка квадратных иконок.")]
        public Sprite buildPanelBackground;
        [Tooltip("Фон квадратной иконки в меню строительства и квадрата со значением ресурса.")]
        public Sprite iconBackground;
        [Tooltip("Фон иконки, выбранной для постройки.")]
        public Sprite iconBackgroundActive;
        [Tooltip("Фон кнопок во всплывающем окне.")]
        public Sprite buttonBackground;
        [Tooltip("Фон незаполненной части прогресс-бара.")]
        public Sprite barBackground;
        [Tooltip("Заливка прогресс-бара (без спрайта рисуется цветом barColor).")]
        public Sprite barFill;

        [Header("Иконки ресурсов")]
        [Tooltip("Иконки ресурсов: индекс массива равен (int)ResourceId — Камень, Дерево, Пища, Золото.")]
        public Sprite[] resourceIcons = new Sprite[4];
        [Tooltip("Иконка населения для верхней линейки: все жители (жители + войска).")]
        public Sprite populationIcon;
        [Tooltip("Иконка свободных жителей: не бои, не мобилизованы, не назначены на работу.")]
        public Sprite freeResidentIcon;
        [Tooltip("Иконка войск: воины и дозорные.")]
        public Sprite warriorIcon;

        [Header("Иконки зданий")]
        [Tooltip("Иконки зданий: индекс массива равен id здания из каталога.")]
        public Sprite[] buildingIcons;

        [Header("Размеры")]
        [Tooltip("Сторона квадратной иконки в меню строительства как доля ширины экрана. По умолчанию 1/8.")]
        [Range(0.06f, 0.25f)] public float menuItemFraction = 0.125f;
        [Tooltip("Зазор по горизонтали: отступ панелей от левого и правого краёв экрана, между ресурсами и прогресс-баром.")]
        [Range(0f, 60f)] public float marginX = 8f;
        [Tooltip("Зазор по вертикали: отступ панелей от верхнего и нижнего краёв экрана и между верхней панелью и меню.")]
        [Range(0f, 60f)] public float marginY = 8f;
        [Tooltip("Высота верхней линейки с ресурсами и прогресс-баром, виртуальные пиксели.")]
        public float topBarHeight = 54f;
        [Tooltip("Ред. 50: «Fit text» в линейке ресурсов. Включено — число в ячейке подгоняется под размер ячейки и занимает её целиком (кегль растёт и уменьшается по ячейке). Выключено — число рисуется базовым кеглем HUD с подгонкой вниз до minFontSize.")]
        public bool resourceFitText = true;
        [Tooltip("Ширина всплывающего окна как доля ширины экрана.")]
        [Range(0.2f, 0.9f)] public float popupWidthFraction = 0.42f;
        [Tooltip("Максимальная высота всплывающего окна как доля высоты экрана.")]
        [Range(0.2f, 0.9f)] public float popupMaxHeightFraction = 0.5f;

        [Header("Меню строительства")]
        [Tooltip("Отступ кнопки от бокового края панели меню. Такой же отступ получается слева и справа.")]
        [Range(0f, 40f)] public float menuPaddingX = 6f;
        [Tooltip("Отступ кнопки от верхнего и нижнего края панели меню.")]
        [Range(0f, 40f)] public float menuPaddingY = 6f;

        [Header("Информационная панель")]
        [Tooltip("Выравнивание текста в информационной панели: по левому/правому краю, по центру, по верху/низу.")]
        public TextAnchor infoTextAnchor = TextAnchor.UpperLeft;
        [Tooltip("Выравнивание заголовка с названием выделенного объекта. По умолчанию по центру.")]
        public TextAnchor infoTitleAnchor = TextAnchor.MiddleCenter;
        [Tooltip("Высота полосы заголовка с названием объекта, виртуальные пиксели.")]
        [Range(16f, 80f)] public float infoTitleHeight = 26f;
        [Tooltip("Ширина области текста как доля внутренней ширины панели: 1 — во всю ширину панели, 0.5 — половина.")]
        [Range(0.2f, 1f)] public float infoTextWidth = 1f;
        [Tooltip("Высота области текста как доля доступной высоты панели: 1 — занять всё место до кнопок.")]
        [Range(0.2f, 1f)] public float infoTextHeight = 1f;
        [Tooltip("Вписывать текст в размеры панели: если строки не помещаются по высоте, шрифт уменьшается до минимального.")]
        public bool infoFitToPanel = false;
        [Tooltip("Минимальный размер шрифта при вписывании текста в панель.")]
        [Range(6, 24)] public int infoMinFontSize = 9;
        [Tooltip("Отступ текста от краёв информационной панели.")]
        [Range(0f, 40f)] public float infoPadding = 10f;
        [Tooltip("Отступ кнопок от краёв информационной панели.")]
        [Range(0f, 40f)] public float infoButtonPadding = 8f;
        [Tooltip("Ред. 50: во сколько раз крупнее текст инфо-панели (заголовок, статус, строки, кнопки) относительно fontSize. 1 — как было, 1.3 — на 30% крупнее. Кегль всё равно не опускается ниже minFontSize.")]
        [Range(1f, 2f)] public float infoFontScale = 1.3f;

        [Header("Подсветка ключевых строк инфо-панели (ред. 29)")]
        [Tooltip("Фон плашки подсветки стоимости постройки или статуса здания в инфо-панели. Пусто — заливка цветом.")]
        public Sprite popupHighlightBackground;
        [Tooltip("Цвет подсветки строки стоимости постройки.")]
        public Color popupCostColor = new Color(0.36f, 0.29f, 0.12f, 0.95f);
        [Tooltip("Цвет подсветки строки статуса здания.")]
        public Color popupStatusColor = new Color(0.14f, 0.25f, 0.36f, 0.95f);

        [Header("Верхняя панель: прогресс-бар")]
        [Tooltip("Отступ прогресс-бара от левого края верхней панели.")]
        [Range(0f, 120f)] public float progressPaddingLeft = 4f;
        [Tooltip("Отступ прогресс-бара от верхнего края верхней панели.")]
        [Range(0f, 40f)] public float progressPaddingTop = 4f;
        [Tooltip("Отступ прогресс-бара от нижнего края верхней панели.")]
        [Range(0f, 40f)] public float progressPaddingBottom = 4f;

        [Header("Панель состояния (сообщения)")]
        [Tooltip("Фон панели состояния — на ней появляются сообщения вида «Лесопилка построено». Пусто — рисуется цветом statusPanelColor.")]
        public Sprite statusPanelBackground;
        [Tooltip("Ширина панели состояния как доля ширины экрана.")]
        [Range(0.1f, 1f)] public float statusWidthFraction = 0.3f;
        [Tooltip("Высота панели состояния, виртуальные пиксели.")]
        [Range(16f, 90f)] public float statusHeight = 30f;
        [Tooltip("Отступ текста от краёв панели состояния.")]
        [Range(0f, 40f)] public float statusPadding = 6f;
        [Tooltip("Смещение панели состояния вниз от верхней панели, виртуальные пиксели.")]
        [Range(0f, 300f)] public float statusOffsetY = 0f;
        [Tooltip("Выравнивание текста сообщения в панели состояния.")]
        public TextAnchor statusTextAnchor = TextAnchor.MiddleCenter;

        [Header("Общее")]
        [Tooltip("Шрифт HUD. Пусто — встроенный шрифт Unity (Arial/Liberation Sans).")]
        public Font font;

        [Header("Цвета")]
        [Tooltip("Цвет подложки панелей, если не задан спрайт фона.")]
        public Color panelColor = new Color(0.09f, 0.10f, 0.13f, 0.92f);
        [Tooltip("Цвет подложки верхней панели, если не задан её спрайт.")]
        public Color topBarColor = new Color(0.09f, 0.10f, 0.13f, 0.92f);
        [Tooltip("Цвет подложки панели информации, если не задан её спрайт.")]
        public Color infoPanelColor = new Color(0.09f, 0.10f, 0.13f, 0.92f);
        [Tooltip("Цвет полосы заголовка в панели информации, если не задан её спрайт.")]
        public Color infoTitleColor = new Color(0.16f, 0.18f, 0.22f, 0.95f);
        [Tooltip("Цвет подложки панели строительства, если не задан её спрайт.")]
        public Color buildPanelColor = new Color(0.09f, 0.10f, 0.13f, 0.92f);
        [Tooltip("Цвет подложки панели состояния, если не задан её спрайт.")]
        public Color statusPanelColor = new Color(0.09f, 0.10f, 0.13f, 0.92f);
        [Tooltip("Цвет подложки иконки в меню строительства.")]
        public Color iconColor = new Color(0.16f, 0.18f, 0.22f, 0.95f);
        [Tooltip("Цвет подложки выбранной иконки.")]
        public Color iconColorActive = new Color(0.55f, 0.42f, 0.12f, 0.95f);
        [Tooltip("Заливка прогресс-бара.")]
        public Color barColor = new Color(0.95f, 0.78f, 0.25f, 1f);
        [Tooltip("Фон прогресс-бара.")]
        public Color barBackgroundColor = new Color(0.15f, 0.16f, 0.20f, 0.9f);
        [Tooltip("Цвет текста HUD.")]
        public Color textColor = Color.white;
        [Tooltip("Размер шрифта HUD в виртуальных пикселях.")]
        [Range(8, 32)] public int fontSize = 14;

        [Tooltip("Ред. 49: нижний предел кегля подписей HUD. Подгонка DrawFittedLabel не уменьшает текст меньше этого значения — иначе на телефоне подпись становится нечитаемой. Рекомендовано: 10.")]
        [Range(6, 24)] public int minFontSize = 10;

        [Tooltip("Ред. 49: множитель кегля на телефоне (APK и мобильный браузер). 1 — как настроено, 1.15 — на 15% крупнее. На десктопе не применяется. Рекомендовано: 1.15.")]
        [Range(1f, 2f)] public float mobileFontScale = 1.15f;

        [Header("Кнопка «Мобилизация»")]
        [Tooltip("Спрайт кнопки. Пусто — заливка цветом состояния.")]
        public Sprite mobilizeButtonSprite;
        [Tooltip("Цвет кнопки, когда приказ готов.")]
        public Color mobilizeReadyColor = new Color(0.55f, 0.42f, 0.12f, 0.95f);
        [Tooltip("Цвет кнопки, когда приказ действует: на ней «Отбой».")]
        public Color mobilizeActiveColor = new Color(0.55f, 0.12f, 0.10f, 0.95f);
        [Tooltip("Цвет кнопки на перезарядке.")]
        public Color mobilizeCooldownColor = new Color(0.18f, 0.20f, 0.24f, 0.95f);
        [Tooltip("Ширина кнопки как доля ширины экрана.")]
        [Range(0.10f, 0.30f)] public float mobilizeWidthFraction = 0.17f;
        [Tooltip("Высота кнопки, пиксели.")]
        [Range(24f, 60f)] public float mobilizeHeight = 30f;

        [Header("Кнопка «Разрушить»")]
        [Tooltip("Спрайт кнопки. Пусто — заливка цветом.")]
        public Sprite demolishButtonSprite;
        [Tooltip("Цвет кнопки сноса.")]
        public Color demolishColor = new Color(0.30f, 0.13f, 0.13f, 0.95f);
        [Tooltip("Цвет кнопки после первого нажатия: «Точно?».")]
        public Color demolishConfirmColor = new Color(0.62f, 0.10f, 0.08f, 0.95f);
        [Tooltip("Доля ширины попапа под кнопку сноса; остальное — основное действие.")]
        [Range(0.25f, 0.60f)] public float demolishWidthFraction = 0.38f;

        [Header("Состояния кнопок: не нажата / нажата")]
        [Tooltip("Фон нажатой кнопки во всплывающем окне. Пусто — кнопка темнеет на pressedDarken.")]
        public Sprite buttonPressedBackground;
        [Tooltip("Фон нажатой иконки в меню строительства. Пусто — иконка темнеет на pressedDarken.")]
        public Sprite iconBackgroundPressed;
        [Tooltip("Спрайт нажатой кнопки «Мобилизация». Пусто — кнопка темнеет на pressedDarken.")]
        public Sprite mobilizeButtonPressedSprite;
        [Tooltip("Спрайт нажатой кнопки «Разрушить». Пусто — кнопка темнеет на pressedDarken.")]
        public Sprite demolishButtonPressedSprite;
        [Tooltip("Затемнение нажатой кнопки, если отдельный спрайт нажатия не задан. 0.82 — на 18% темнее.")]
        [Range(0.4f, 1f)] public float pressedDarken = 0.82f;

        [Header("Меню строительства: порядок кнопок")]
        [Tooltip("Порядок кнопок — id зданий из BuildingCatalog. Пусто — порядок каталога. " +
                 "Здания, не перечисленные здесь, добавляются в конец, поэтому новое здание не потеряется.")]
        public int[] buildMenuOrder;

        [Header("Оповещения о волне и атаке базы (ред. 30)")]
        [Tooltip("Спрайт фона баннера «Волна». Пусто — заливка цветом waveBannerColor.")]
        public Sprite waveBannerSprite;
        [Tooltip("Спрайт фона баннера тревоги «База атакована». Пусто — заливка цветом alarmBannerColor.")]
        public Sprite alarmBannerSprite;
        [Tooltip("Формат текста баннера волны. {0} — номер волны (с единицы).")]
        public string waveBannerFormat = "ВОЛНА {0}";
        [Tooltip("Формат текста баннера атаки базы. {0} — количество врагов поблизости.")]
        public string alarmAttackFormat = "БАЗА АТАКОВАНА · врагов: {0}";
        [Tooltip("Текст баннера тревоги, когда враг рядом, но счётчик врагов не передан.")]
        public string alarmWarningText = "ТРЕВОГА · враг рядом";
        [Tooltip("Цвет фона баннера волны, если спрайт не задан.")]
        public Color waveBannerColor = new Color(0.55f, 0.15f, 0.12f, 0.92f);
        [Tooltip("Цвет фона баннера атаки базы, если спрайт не задан.")]
        public Color alarmBannerColor = new Color(0.62f, 0.10f, 0.08f, 0.92f);

        [Tooltip("Ред. 59: ширина плашки баннера «ВОЛНА», виртуальные пиксели. 0 — как было: 40% ширины экрана, но не больше 420. Шире экрана плашка не бывает.")]
        [Range(0f, 2000f)] public float waveBannerWidth = 0f;
        [Tooltip("Ред. 59: высота плашки баннера «ВОЛНА», виртуальные пиксели. 0 — как было: 1.6 × высоты панели состояния.")]
        [Range(0f, 400f)] public float waveBannerHeight = 0f;
        [Tooltip("Ред. 59: кегль текста баннера «ВОЛНА», виртуальные пиксели. 0 — как было: кегль заголовка + 8. Текст всё равно вписывается в плашку.")]
        [Range(0f, 200f)] public float waveBannerFontSize = 0f;
        [Tooltip("Ред. 59: ширина плашки баннера «БАЗА АТАКОВАНА», виртуальные пиксели. 0 — как было: 50% ширины экрана, но не больше 460. Шире экрана плашка не бывает.")]
        [Range(0f, 2000f)] public float alarmBannerWidth = 0f;
        [Tooltip("Ред. 59: высота плашки баннера «БАЗА АТАКОВАНА», виртуальные пиксели. 0 — как было: 1.6 × высоты панели состояния.")]
        [Range(0f, 400f)] public float alarmBannerHeight = 0f;
        [Tooltip("Ред. 59: кегль текста баннера «БАЗА АТАКОВАНА», виртуальные пиксели. 0 — как было: кегль заголовка + 6. Текст всё равно вписывается в плашку.")]
        [Range(0f, 200f)] public float alarmBannerFontSize = 0f;

        [Header("Кнопка «Выход» (ред. 28)")]
        [Tooltip("Показывать кнопку выхода под панелью ресурсов над меню строительства.")]
        public bool exitButtonEnabled = true;
        [Tooltip("Надпись кнопки до подтверждения.")]
        public string exitButtonLabel = "ВЫХОД";
        [Tooltip("Надпись кнопки после первого нажатия: выход подтверждается повторным нажатием.")]
        public string exitConfirmLabel = "ВЫЙТИ?";
        [Tooltip("Ширина кнопки в виртуальных пикселях. 0 — взять exitButtonWidthFraction от ширины экрана.")]
        public float exitButtonWidth = 0f;
        [Tooltip("Ширина кнопки как доля ширины экрана, если exitButtonWidth = 0.")]
        [Range(0.06f, 0.40f)] public float exitButtonWidthFraction = 0.16f;
        [Tooltip("Высота кнопки, виртуальные пиксели.")]
        [Range(20f, 70f)] public float exitButtonHeight = 34f;
        [Tooltip("Зазор между кнопкой и меню строительства, виртуальные пиксели.")]
        [Range(0f, 40f)] public float exitButtonGap = 6f;
        [Tooltip("Дополнительный отступ кнопки от правого края экрана, виртуальные пиксели.")]
        [Range(0f, 80f)] public float exitButtonRightMargin = 0f;
        [Tooltip("Сколько секунд после первого нажатия второе нажатие подтверждает выход.")]
        [Range(0.5f, 10f)] public float exitConfirmTime = 3f;
        [Tooltip("Спрайт кнопки выхода. Пусто — заливка цветом.")]
        public Sprite exitButtonSprite;
        [Tooltip("Спрайт нажатой кнопки выхода. Пусто — кнопка темнеет на pressedDarken.")]
        public Sprite exitButtonPressedSprite;
        [Tooltip("Цвет кнопки выхода.")]
        public Color exitButtonColor = new Color(0.30f, 0.13f, 0.13f, 0.95f);
        [Tooltip("Цвет кнопки после первого нажатия: «Выйти?».")]
        public Color exitConfirmColor = new Color(0.62f, 0.10f, 0.08f, 0.95f);
    }
}
