using UnityEngine;

namespace Game.Config
{
    /// <summary>
    /// Оформление главного меню (сцена MainMenu): фон на весь экран, панель, кнопки,
    /// шрифт и спрайты страниц туториала. Все поля необязательны: без спрайта меню
    /// рисует однотонную плашку цвета из этого же конфига, поэтому меню работает
    /// и без ассетов.
    /// </summary>
    [CreateAssetMenu(fileName = "MainMenuConfig", menuName = "GorodTD/Main Menu Config")]
    public sealed class MainMenuConfig : ScriptableObject
    {
        [Header("Общий фон")]
        [Tooltip("Спрайт фона на весь экран. Автоматически масштабируется по высоте экрана, " +
                 "пропорции не меняются: ширина считается из пропорций спрайта, а если её " +
                 "не хватает на экран — фон увеличивается по ширине и обрезается по высоте.")]
        public Sprite background;

        [Header("Панель")]
        [Tooltip("Фон панели меню. Спрайт квадратный, 1:1: панель тоже квадратная, " +
                 "спрайт растягивается по ней без искажения пропорций.")]
        public Sprite panelBackground;

        [Header("Кнопки")]
        [Tooltip("Фон кнопки в обычном состоянии. Пусто — однотонная плашка цвета buttonColor.")]
        public Sprite buttonBackground;
        [Tooltip("Фон кнопки под курсором. Пусто — обычный фон.")]
        public Sprite buttonBackgroundHover;
        [Tooltip("Фон нажатой кнопки. Пусто — обычный фон, затемнённый на pressedDarken.")]
        public Sprite buttonBackgroundPressed;
        [Tooltip("Ред. 53: ширина блока кнопок главного меню, виртуальные пиксели. Блок стоит по центру внизу панели (привязка центр-низ). 0 — авто: по ширине кнопки (как в ред. 52, 420).")]
        [Range(0f, 1200f)] public float buttonBlockWidth = 0f;
        [Tooltip("Ред. 53: высота блока кнопок главного меню, виртуальные пиксели. 0 — авто: сумма высот кнопок и зазоров между ними. Кнопки стоят стопкой по центру блока.")]
        [Range(0f, 900f)] public float buttonBlockHeight = 0f;
        [Tooltip("Ред. 53: ширина одной кнопки главного меню — одна на все четыре кнопки, виртуальные пиксели. 0 — по ширине блока. Шире блока кнопка не бывает.")]
        [Range(0f, 1200f)] public float buttonWidth = 0f;
        [Tooltip("Ред. 53: высота одной кнопки главного меню — одна на все четыре кнопки, виртуальные пиксели. 0 — 64 (как в ред. 52). Если стопка не влезает между подзаголовком и низом панели, высота кнопок и зазоры уменьшаются сами.")]
        [Range(0f, 300f)] public float buttonHeight = 0f;
        [Tooltip("Ред. 54: отступ подписи по высоте от верхнего и нижнего края кнопки главного меню, виртуальные пиксели. Подпись вписывается в кнопку: кегль растёт до её высоты за вычетом этого отступа и уменьшается по ширине. 0 — текст почти вплотную к краям кнопки.")]
        [Range(0f, 80f)] public float buttonTextPaddingY = 4f;
        [Tooltip("Затемнение обычного фона нажатой кнопки, если отдельного спрайта нажатия нет: " +
                 "0.82 — на 18% темнее.")]
        [Range(0.4f, 1f)] public float pressedDarken = 0.82f;

        [Header("Шрифт")]
        [Tooltip("Шрифт всех надписей меню. Пусто — встроенный шрифт Unity (Arial / Liberation Sans).")]
        public Font font;

        [Header("Туториал")]
        [Tooltip("Спрайты страниц туториала: индекс = номер страницы (0 — первая). " +
                 "Спрайт страницы (2:1) растягивается на весь экран с отступом tutorialSpriteMargin; " +
                 "если спрайта нет — показывается текст страницы. Пусто — страницы только с текстом.")]
        public Sprite[] tutorialSprites = new Sprite[0];

        [Header("Туториал: раскладка на весь экран, доли экрана")]
        [Tooltip("Отступ спрайта страницы от каждого края экрана: 0.025 = 2.5 % ширины слева и справа " +
                 "и 2.5 % высоты сверху и снизу.")]
        [Range(0f, 0.3f)] public float tutorialSpriteMargin = 0.025f;

        [Tooltip("Высота кнопок туториала, доля высоты экрана: 0.10 = 10 %. " +
                 "Ширина считается по пропорциям спрайта кнопки.")]
        [Range(0.02f, 0.3f)] public float tutorialButtonHeight = 0.10f;

        [Tooltip("Отступ нижнего края кнопок от низа экрана, доля высоты: 0.05 = 5 %.")]
        [Range(0f, 0.3f)] public float tutorialButtonBottomMargin = 0.05f;

        [Tooltip("Отступ кнопок от левого и правого края экрана, доля ширины: 0.025 = 2.5 %.")]
        [Range(0f, 0.3f)] public float tutorialButtonSideMargin = 0.025f;

        [Tooltip("Спрайт кнопки «Далее» — правый нижний угол. Пусто — плитка buttonColor с подписью.")]
        public Sprite tutorialNextSprite;

        [Tooltip("Спрайт кнопки «Назад» — левый нижний угол. На первой странице кнопки нет. " +
                 "Пусто — плитка buttonColor с подписью.")]
        public Sprite tutorialPrevSprite;

        [Tooltip("Спрайт кнопки «В меню» — середина нижнего края. Пусто — плитка buttonColor с подписью.")]
        public Sprite tutorialMenuSprite;

        [Header("Отступы (padding), виртуальные пиксели")]
        [Tooltip("Отступ панели от краёв экрана. 0 — панель вплотную к краям (ред. 24).")]
        [Range(0f, 200f)] public float panelMargin = 0f;
        [Tooltip("Внутренний отступ содержимого от краёв панели: главный экран, туториал, настройки.")]
        [Range(0f, 120f)] public float panelPadding = 28f;
        [Tooltip("Зазор между заголовком и подзаголовком.")]
        [Range(0f, 80f)] public float titleSpacing = 4f;
        [Tooltip("Зазор между подзаголовком и блоком кнопок.")]
        [Range(0f, 120f)] public float buttonsTopSpacing = 24f;
        [Tooltip("Зазор между кнопками.")]
        [Range(0f, 80f)] public float buttonSpacing = 16f;
        [Tooltip("Внутренний отступ подписи в кнопке по горизонтали.")]
        [Range(0f, 100f)] public float buttonPaddingX = 10f;
        [Tooltip("Не используется с ред. 54: отступ подписи по высоте от края кнопки задаёт buttonTextPaddingY.")]
        [Range(0f, 60f)] public float buttonPaddingY = 4f;
        [Tooltip("Внутренний отступ страницы туториала: текст и картинка отступают от краёв области.")]
        [Range(0f, 80f)] public float tutorialPadding = 10f;
        [Tooltip("Не используется с ред. 24: спрайт страницы туториала теперь на весь экран " +
                 "(tutorialSpriteMargin). Поле оставлено, чтобы не ломать старые ассеты.")]
        [Range(0f, 80f)] public float tutorialSpriteSpacing = 8f;
        [Tooltip("Внутренний отступ текста настроек от краёв области.")]
        [Range(0f, 80f)] public float settingsPadding = 10f;

        [Header("Настройки: три ползунка громкости (ред. 56)")]
        [Tooltip("Ред. 56: ширина горизонтального ползунка, виртуальные пиксели. 0 — авто: ползунок занимает всю ширину панели минус процент справа. Если задано — блок «ползунок + процент» стоит по центру панели.")]
        [Range(0f, 1200f)] public float settingsSliderWidth = 0f;
        [Tooltip("Ред. 56: высота горизонтального ползунка, виртуальные пиксели. 0 — авто: 16…28 в зависимости от высоты строки.")]
        [Range(0f, 200f)] public float settingsSliderHeight = 0f;
        [Tooltip("Ред. 56: кегль подписей и процентов у трёх ползунков настроек. 0 — авто: текст вписывается в строку (FitLabel). Больше 0 — фиксированный кегль.")]
        [Range(0f, 80f)] public float settingsFontSize = 0f;

        [Tooltip("Ред. 57: толщина полосы ползунка настроек, виртуальные пиксели. 0 — авто: 8.")]
        [Range(0f, 80f)] public float settingsSliderThickness = 0f;
        [Tooltip("Ред. 57: размер бегунка ползунка настроек (сторона квадрата), виртуальные пиксели. 0 — авто: высота ползунка. Полоса укорачивается на полбегунка с каждой стороны, чтобы бегунок не вылезал за край.")]
        [Range(0f, 120f)] public float settingsSliderHandleSize = 0f;
        [Tooltip("Ред. 57: красная надпись поперёк страницы настроек «ПОКА НЕ РАБОТАЕТ». Снимите галочку, когда настройки начнут работать.")]
        public bool settingsWipCaption = true;
        [Tooltip("Ред. 57: текст красной надписи поперёк страницы настроек.")]
        public string settingsWipCaptionText = "ПОКА НЕ РАБОТАЕТ";

        [Header("Цвета, если спрайт не задан")]
        [Tooltip("Цвет фона экрана, когда background не задан.")]
        public Color backgroundColor = new Color(0.08f, 0.09f, 0.11f, 1f);
        [Tooltip("Цвет подложки панели, когда panelBackground не задан.")]
        public Color panelColor = new Color(0.13f, 0.14f, 0.17f, 0.98f);
        [Tooltip("Цвет кнопки, когда buttonBackground не задан.")]
        public Color buttonColor = new Color(0.86f, 0.86f, 0.88f, 1f);
        [Tooltip("Цвет подписи на кнопках — один для всех кнопок меню.")]
        public Color buttonTextColor = new Color(0.10f, 0.10f, 0.12f, 1f);

        [Header("Цвета текста")]
        [Tooltip("Цвет заголовка: название в главном меню и заголовки панелей «Туториал», «Настройки».")]
        public Color titleTextColor = new Color(0.96f, 0.86f, 0.55f, 1f);
        [Tooltip("Цвет подзаголовка под названием.")]
        public Color subtitleTextColor = new Color(0.75f, 0.78f, 0.82f, 1f);
        [Tooltip("Цвет обычного текста: страницы туториала и окно настроек.")]
        public Color bodyTextColor = new Color(0.90f, 0.91f, 0.93f, 1f);
        [Tooltip("Цвет сообщения об ошибке внизу панели (сцена игры не найдена в Build Settings).")]
        public Color errorTextColor = new Color(0.95f, 0.45f, 0.40f, 1f);
    }
}
