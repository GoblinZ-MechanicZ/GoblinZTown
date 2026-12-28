using Game.Config;
using Game.Contracts;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.UI
{
    /// <summary>
    /// Главное меню GorodTD. Ставится в сцену MainMenu, которая в Build Settings идёт
    /// первой (сцена game — следующей). Рисуется на IMGUI, как GameHud: без Canvas
    /// и EventSystem. Оформление берётся из ассета MainMenuConfig (поле config):
    /// фон на весь экран, панель 1:1, кнопки, шрифт и спрайты страниц туториала.
    /// Все поля конфига необязательны — без них рисуются однотонные плашки.
    /// Кнопки: «Начать игру» — загрузка сцены game; «Туториал» — страницы с текстом
    /// и спрайтами; «Настройки» — общая громкость звука (ред. 36); «Выход» — закрытие приложения.
    /// </summary>
    public sealed class MainMenuController : MonoBehaviour
    {
        private enum MainMenuPage { Main, Tutorial, Settings }

        private static readonly Color DefaultBackground = new Color(0.08f, 0.09f, 0.11f, 1f);
        private static readonly Color DefaultPanel = new Color(0.13f, 0.14f, 0.17f, 0.98f);
        private static readonly Color DefaultButton = new Color(0.86f, 0.86f, 0.88f, 1f);
        private static readonly Color DefaultButtonText = new Color(0.10f, 0.10f, 0.12f, 1f);
        private static readonly Color DefaultTitleText = new Color(0.96f, 0.86f, 0.55f, 1f);
        private static readonly Color DefaultSubtitleText = new Color(0.75f, 0.78f, 0.82f, 1f);
        private static readonly Color DefaultBodyText = new Color(0.90f, 0.91f, 0.93f, 1f);
        private static readonly Color DefaultErrorText = new Color(0.95f, 0.45f, 0.40f, 1f);

        // Ред. 57: цвета собственного ползунка настроек.
        private static readonly Color SliderTrackColor = new Color(1f, 1f, 1f, 0.22f);
        private static readonly Color SliderFillColor = new Color(0.96f, 0.86f, 0.55f, 1f);
        private static readonly Color SliderHandleColor = new Color(0.90f, 0.90f, 0.93f, 1f);

        [Header("Оформление")]
        [Tooltip("Ассет MainMenuConfig: фон, панель, кнопки, шрифт, спрайты туториала. " +
                 "Пусто — однотонные плашки и встроенный шрифт.")]
        public MainMenuConfig config;

        [Header("Сцена игры")]
        [Tooltip("Имя сцены игры в Build Settings (без .unity)")]
        public string gameSceneName = "game";

        [Header("Тексты меню")]
        public string title = "GorodTD";
        public string subtitle = "1.0.0 — изометрическая стратегия";

        [Tooltip("Страницы туториала. Пусто — встроенные страницы (если не заданы спрайты страниц).")]
        public string[] tutorialPages = new string[0];

        [Header("Настройки: звук (ред. 36)")]
        [Tooltip("Подпись регулятора общей громкости звука")]
        public string soundVolumeLabel = "Громкость звука";
        [Tooltip("Ред. 55: подпись регулятора громкости музыки (GBS)")]
        public string musicVolumeLabel = "Музыка";
        [Tooltip("Ред. 55: подпись регулятора громкости звуков (всё, кроме музыки)")]
        public string sfxVolumeLabel = "Звуки";
        [Tooltip("Ред. 55: подпись кнопки «Принять» на странице настроек: запоминает громкость и возвращает в меню")]
        public string applyButtonLabel = "Принять";

        private MainMenuPage _page = MainMenuPage.Main;
        private int _tutorialIndex;
        private Vector2 _scroll;
        private string _error = "";

        private int _pressFrame = -1;
        private Vector2 _pressPos;

        // Ред. 55: «черновик» ползунков настроек — в SoundSettings пишется по «Принять».
        private float _pendingMaster = SoundSettings.DefaultVolume;
        private float _pendingMusic = SoundSettings.DefaultMusicVolume;
        private float _pendingSfx = SoundSettings.DefaultSfxVolume;
        private bool _settingsReady;

        private GUIStyle _titleStyle;
        private GUIStyle _subtitleStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _smallButtonStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _settingsStyle;
        private GUIStyle _errorStyle;
        private GUIStyle _wipStyle;

        private static readonly string[] DefaultTutorialPages =
        {
            "Цель партии\n\n" +
            "Защищайте ратушу и копите золото. Победа — когда в запасе 1000 золота; " +
            "поражение — если ратуша разрушена.",

            "Камера\n\n" +
            "ПК: WASD — сдвиг камеры, зажать ПКМ или СКМ — тащить карту, колесо — зум.\n" +
            "Телефон: один палец — панорама, два пальца — щипок.",

            "Постройки\n\n" +
            "Справа — меню зданий. Выберите здание, затем кликните по свободной клетке карты. " +
            "Ратуша уже стоит на карте.",

            "Жители и ресурсы\n\n" +
            "Ресурсы: камень, дерево, еда и золото. Жители добывают ресурсы, " +
            "а еда и золото уходят на содержание юнитов — держите запас.",

            "Волны и оборона\n\n" +
            "Враги входят через проходы на краях карты и идут к ратуше. Стройте оборону, " +
            "держите воинов у казармы и используйте мобилизацию, чтобы поднять жителей на защиту."
        };

        // ------------------------------------------------------------ цвета-заглушки

        private Color BackgroundColor => config != null ? config.backgroundColor : DefaultBackground;
        private Color PanelColor => config != null ? config.panelColor : DefaultPanel;
        private Color ButtonColor => config != null ? config.buttonColor : DefaultButton;

        // ------------------------------------------------------------ цвета текста из конфига

        private Color TitleColor => config != null ? config.titleTextColor : DefaultTitleText;
        private Color SubtitleColor => config != null ? config.subtitleTextColor : DefaultSubtitleText;
        private Color BodyColor => config != null ? config.bodyTextColor : DefaultBodyText;
        private Color ErrorColor => config != null ? config.errorTextColor : DefaultErrorText;
        private Color ButtonTextColor => config != null ? config.buttonTextColor : DefaultButtonText;

        // ------------------------------------------------------------ отступы из конфига

        private float PanelMargin => config != null
            ? Mathf.Min(Mathf.Max(0f, config.panelMargin), Mathf.Min(VW, VH) * 0.25f)
            : 0f;
        private float PanelPadding => config != null ? Mathf.Max(0f, config.panelPadding) : 18f;
        private float TitleSpacing => config != null ? Mathf.Max(0f, config.titleSpacing) : 4f;
        private float ButtonsTopSpacing => config != null ? Mathf.Max(0f, config.buttonsTopSpacing) : 24f;
        private float ButtonSpacing => config != null ? Mathf.Max(0f, config.buttonSpacing) : 16f;
        private float ButtonPaddingX => config != null ? Mathf.Max(0f, config.buttonPaddingX) : 10f;
        private float ButtonTextPaddingY => config != null ? Mathf.Max(0f, config.buttonTextPaddingY) : 4f;
        private float TutorialPadding => config != null ? Mathf.Max(0f, config.tutorialPadding) : 10f;
        private float TutorialSpriteSpacing => config != null ? Mathf.Max(0f, config.tutorialSpriteSpacing) : 8f;
        private float SettingsPadding => config != null ? Mathf.Max(0f, config.settingsPadding) : 10f;

        // ------------------------------------------------------------ туториал: доли экрана (ред. 24)

        private float TutorialSpriteMargin => config != null
            ? Mathf.Clamp(config.tutorialSpriteMargin, 0f, 0.3f)
            : 0.025f;
        private float TutorialButtonHeight => config != null
            ? Mathf.Clamp(config.tutorialButtonHeight, 0.02f, 0.3f)
            : 0.10f;
        private float TutorialButtonBottomMargin => config != null
            ? Mathf.Clamp(config.tutorialButtonBottomMargin, 0f, 0.3f)
            : 0.05f;
        private float TutorialButtonSideMargin => config != null
            ? Mathf.Clamp(config.tutorialButtonSideMargin, 0f, 0.3f)
            : 0.025f;

        // ------------------------------------------------------------ масштаб UI

        /// <summary>
        /// Логическая высота меню всегда около 900: при любом разрешении и на телефоне
        /// кнопки и панели целиком помещаются на экране и не наезжают друг на друга.
        /// </summary>
        private float UiScale => Mathf.Clamp(Screen.height / 900f, 0.5f, 2.5f);

        private float VW => Screen.width / UiScale;
        private float VH => Screen.height / UiScale;

        private void Awake()
        {
            // После партии время могло остаться на паузе — в меню оно идёт как обычно.
            Time.timeScale = 1f;

            if (config == null) config = FindConfigInEditor();

            if (config == null)
            {
                Debug.LogWarning("[MainMenu] Поле config пустое: меню рисует однотонные плашки. " +
                                 "Назначьте ассет MainMenuConfig в инспекторе объекта MainMenu.");
            }
            else if (config.buttonBackground == null)
            {
                Debug.LogWarning("[MainMenu] В MainMenuConfig не задан buttonBackground — " +
                                 "у кнопок нет фона-спрайта, рисуется плашка buttonColor.");
            }
        }

        /// <summary>
        /// В редакторе, если поле config не заполнено, берём первый MainMenuConfig проекта:
        /// так меню видит настройки и в старой сцене, созданной до появления конфига.
        /// В билде конфиг обязан лежать в поле config — иначе ассет не попадёт в сборку.
        /// </summary>
        private static MainMenuConfig FindConfigInEditor()
        {
#if UNITY_EDITOR
            string[] guids = UnityEditor.AssetDatabase.FindAssets("t:MainMenuConfig");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;

                var found = UnityEditor.AssetDatabase.LoadAssetAtPath<MainMenuConfig>(path);
                if (found != null)
                {
                    Debug.Log("[MainMenu] config не назначен в инспекторе — взят ассет " + path);
                    return found;
                }
            }
#endif
            return null;
        }

        private void Update()
        {
            if (_page == MainMenuPage.Main) return;

            // Esc из туториала и настроек возвращает в меню.
            if (InputCompat.GetKeyDown(KeyCode.Escape))
            {
                _settingsReady = false;
                _page = MainMenuPage.Main;
                _scroll = Vector2.zero;
            }
        }

        // ------------------------------------------------------------ отрисовка

        private void OnGUI()
        {
            float s = UiScale;
            var savedMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));

            EnsureStyles();
            DrawBackground();

            switch (_page)
            {
                case MainMenuPage.Tutorial: DrawTutorial(); break;
                case MainMenuPage.Settings: DrawSettings(); break;
                default: DrawMain(); break;
            }

            GUI.matrix = savedMatrix;
        }

        private static void Fill(Rect rect, Color color)
        {
            var saved = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = saved;
        }

        /// <summary>
        /// Общий фон: спрайт растягивается по высоте экрана, пропорции не меняются.
        /// Если ширины спрайта не хватает на экран — он увеличивается до ширины экрана
        /// (тоже без искажения) и обрезается сверху и снизу.
        /// </summary>
        private void DrawBackground()
        {
            Sprite bg = config != null ? config.background : null;

            if (bg == null)
            {
                Fill(new Rect(0f, 0f, VW, VH), BackgroundColor);
                return;
            }

            float aspect = SpriteAspect(bg);
            float h = VH;
            float w = h * aspect;

            if (w < VW)
            {
                w = VW;
                h = w / aspect;
            }

            var rect = new Rect((VW - w) * 0.5f, (VH - h) * 0.5f, w, h);
            DrawSprite(rect, bg, Color.white);
        }

        /// <summary>Панель меню: однотонная подложка, поверх — квадратный спрайт 1:1 без искажения.</summary>
        private void DrawPanel(Rect panel)
        {
            Fill(panel, PanelColor);

            Sprite sprite = config != null ? config.panelBackground : null;
            if (sprite != null) DrawSpriteContain(panel, sprite, Color.white);
        }

        private void EnsureStyles()
        {
            if (_titleStyle != null) return;

            Font font = config != null ? config.font : null;
            Color buttonText = ButtonTextColor;

            _titleStyle = MakeLabel(120, FontStyle.Bold, TextAnchor.MiddleCenter, false, TitleColor); //72
            _subtitleStyle = MakeLabel(45, FontStyle.Normal, TextAnchor.MiddleCenter, false, SubtitleColor); //20
            _bodyStyle = MakeLabel(20, FontStyle.Normal, TextAnchor.UpperLeft, true, BodyColor);
            _settingsStyle = MakeLabel(20, FontStyle.Normal, TextAnchor.MiddleLeft, false, BodyColor);
            _errorStyle = MakeLabel(16, FontStyle.Normal, TextAnchor.MiddleCenter, true, ErrorColor);
            _wipStyle = MakeLabel(80, FontStyle.Bold, TextAnchor.MiddleCenter, false, ErrorColor);
            _buttonStyle = MakeLabel(26, FontStyle.Bold, TextAnchor.MiddleCenter, false, buttonText);
            _smallButtonStyle = MakeLabel(18, FontStyle.Normal, TextAnchor.MiddleCenter, false, buttonText);

            if (font == null) return;

            _titleStyle.font = font;
            _subtitleStyle.font = font;
            _bodyStyle.font = font;
            _settingsStyle.font = font;
            _errorStyle.font = font;
            _wipStyle.font = font;
            _buttonStyle.font = font;
            _smallButtonStyle.font = font;
        }

        private static GUIStyle MakeLabel(int size, FontStyle style, TextAnchor anchor, bool wrap, Color color)
        {
            var s = new GUIStyle(GUI.skin.label)
            {
                fontSize = size,
                fontStyle = style,
                alignment = anchor,
                wordWrap = wrap
            };
            s.normal.textColor = color;
            return s;
        }

        private void DrawMain()
        {
            // Ред. 24: панель — прямоугольник во весь экран минус panelMargin. Отступ от края
            // экрана может быть 0 (panelMargin по умолчанию 0), потолка стороны 760 больше нет.
            float margin = PanelMargin;
            var panel = new Rect(margin, margin,
                Mathf.Max(0f, VW - 2f * margin), Mathf.Max(0f, VH - 2f * margin));

            DrawPanel(panel);

            float pad = Mathf.Min(PanelPadding, Mathf.Min(panel.width, panel.height) * 0.25f);
            float contentW = Mathf.Max(0f, panel.width - 2f * pad);

            // Длинный заголовок уменьшаем, чтобы не вылез за панель.
            int baseTitleSize = _titleStyle.fontSize;
            float titleWidth = _titleStyle.CalcSize(new GUIContent(title)).x;
            if (titleWidth > contentW && titleWidth > 0f)
            {
                _titleStyle.fontSize = Mathf.Max(28,
                    Mathf.FloorToInt(baseTitleSize * contentW / titleWidth));
            }

            float titleH = 120f;
            float subtitleH = 40f;
            float gap = ButtonSpacing;

            // Ред. 53: заголовок привязан к верху по центру панели, подзаголовок —
            // к нижнему краю заголовка, блок кнопок — к низу по центру панели.
            var titleRect = new Rect(panel.x + pad, panel.y + pad, contentW, titleH);
            GUI.Label(titleRect, title, _titleStyle);
            _titleStyle.fontSize = baseTitleSize;

            var subtitleRect = new Rect(panel.x + pad, titleRect.yMax + TitleSpacing, contentW, subtitleH);
            GUI.Label(subtitleRect, subtitle, _subtitleStyle);

            // Ред. 53: размеры блока кнопок и кнопок — из MainMenuConfig.
            // 0 в поле — авто, как в ред. 52 (ширина 420, высота 64, блок по стопке).
            const int buttonCount = 4;
            float bw = config != null && config.buttonWidth > 0f ? config.buttonWidth : 420f;
            float bh = config != null && config.buttonHeight > 0f ? config.buttonHeight : 64f;
            float blockW = config != null && config.buttonBlockWidth > 0f ? config.buttonBlockWidth : bw;
            float blockH = config != null && config.buttonBlockHeight > 0f ? config.buttonBlockHeight : 0f;

            // Кнопка и блок не шире содержимого панели.
            blockW = Mathf.Min(Mathf.Max(blockW, bw), contentW);
            bw = Mathf.Min(bw, blockW);

            // Место под блок: от низа подзаголовка до низа панели с отступом panelPadding.
            float roomH = Mathf.Max(0f, panel.yMax - pad - subtitleRect.yMax - ButtonsTopSpacing);
            float stackH = buttonCount * bh + (buttonCount - 1) * gap;
            if (stackH > roomH)
            {
                // Не влезает — сначала сжимаем зазоры, затем высоту кнопок.
                gap = Mathf.Clamp((roomH - buttonCount * bh) / (buttonCount - 1), 0f, gap);
                stackH = buttonCount * bh + (buttonCount - 1) * gap;
                if (stackH > roomH)
                {
                    bh = Mathf.Max(8f, (roomH - (buttonCount - 1) * gap) / buttonCount);
                    stackH = buttonCount * bh + (buttonCount - 1) * gap;
                }
            }

            blockH = Mathf.Min(Mathf.Max(blockH, stackH), roomH);

            // Блок — центр-низ панели; кнопки — стопкой по центру блока.
            var block = new Rect(panel.x + pad + (contentW - blockW) * 0.5f,
                panel.yMax - pad - blockH, blockW, blockH);

            float x = block.x + (blockW - bw) * 0.5f;
            float y = block.y + Mathf.Max(0f, (blockH - stackH) * 0.5f);

            if (MenuButton(new Rect(x, y, bw, bh), "Начать игру", _buttonStyle)) StartGame();
            y += bh + gap;

            if (MenuButton(new Rect(x, y, bw, bh), "Туториал", _buttonStyle))
            {
                _page = MainMenuPage.Tutorial;
                _tutorialIndex = 0;
                _scroll = Vector2.zero;
            }
            y += bh + gap;

            if (MenuButton(new Rect(x, y, bw, bh), "Настройки", _buttonStyle))
            {
                _settingsReady = false;
                _page = MainMenuPage.Settings;
                _scroll = Vector2.zero;
            }
            y += bh + gap;

            if (MenuButton(new Rect(x, y, bw, bh), "Выход", _buttonStyle)) QuitGame();

            // Ред. 53: сообщение об ошибке — над блоком кнопок, чтобы не наезжало на него.
            if (!string.IsNullOrEmpty(_error))
                GUI.Label(new Rect(panel.x + pad, Mathf.Max(panel.y + pad, block.y - 68f), contentW, 68f), _error, _errorStyle);
        }

        /// <summary>
        /// Туториал (ред. 24): страница — спрайт 2:1 на весь экран с отступом
        /// tutorialSpriteMargin от краёв; кнопки-спрайты у нижнего края:
        /// «Назад» — левый нижний угол, «Далее» — правый нижний угол,
        /// «В меню» — середина нижнего края. Нижний край кнопок — на
        /// tutorialButtonBottomMargin высоты экрана от низа. Если спрайта страницы нет —
        /// показывается текст страницы (запасной вариант, без картинки).
        /// </summary>
        private void DrawTutorial()
        {
            int pageCount = TutorialPageCount();
            if (pageCount <= 0)
            {
                _page = MainMenuPage.Main;
                return;
            }

            _tutorialIndex = Mathf.Clamp(_tutorialIndex, 0, pageCount - 1);

            // Страница: экран минус отступ со всех сторон; спрайт 2:1 вписан по центру.
            float sm = TutorialSpriteMargin;
            var area = new Rect(VW * sm, VH * sm,
                Mathf.Max(0f, VW * (1f - 2f * sm)),
                Mathf.Max(0f, VH * (1f - 2f * sm)));

            Sprite pageSprite = TutorialSprite(_tutorialIndex);

            if (pageSprite != null)
            {
                DrawSpriteContain(area, pageSprite, Color.white);
            }
            else
            {
                DrawTutorialText(area);
            }

            // Кнопки: высота — доля высоты экрана; низ кнопки — на 5 % выше нижнего края экрана.
            float bh = Mathf.Max(8f, VH * TutorialButtonHeight);
            float side = VW * TutorialButtonSideMargin;
            float by = VH * (1f - TutorialButtonBottomMargin) - bh;

            // «Назад» — левый нижний угол; на первой странице кнопки нет.
            if (_tutorialIndex > 0)
            {
                Sprite prev = config != null ? config.tutorialPrevSprite : null;
                float bw = TutorialButtonWidth(prev, bh);

                if (TutorialButton(new Rect(side, by, bw, bh), prev, "Назад"))
                {
                    _tutorialIndex--;
                    _scroll = Vector2.zero;
                }
            }

            // «В меню» — середина нижнего края.
            {
                Sprite menu = config != null ? config.tutorialMenuSprite : null;
                float bw = TutorialButtonWidth(menu, bh);

                if (TutorialButton(new Rect((VW - bw) * 0.5f, by, bw, bh), menu, "В меню"))
                {
                    _page = MainMenuPage.Main;
                    _scroll = Vector2.zero;
                }
            }

            // «Далее» — правый нижний угол; на последней странице закрывает туториал.
            {
                Sprite next = config != null ? config.tutorialNextSprite : null;
                float bw = TutorialButtonWidth(next, bh);

                if (TutorialButton(new Rect(VW - side - bw, by, bw, bh), next, "Далее"))
                {
                    if (_tutorialIndex < pageCount - 1)
                    {
                        _tutorialIndex++;
                        _scroll = Vector2.zero;
                    }
                    else
                    {
                        _page = MainMenuPage.Main;
                        _scroll = Vector2.zero;
                    }
                }
            }
        }

        /// <summary>Текстовая страница туториала — запасной вариант, когда спрайта страницы нет.</summary>
        private void DrawTutorialText(Rect area)
        {
            string pageText = TutorialText(_tutorialIndex);
            if (string.IsNullOrEmpty(pageText)) return;

            float pad = Mathf.Min(TutorialPadding, Mathf.Min(area.width, area.height) * 0.1f);
            var inner = new Rect(area.x + pad, area.y + pad,
                Mathf.Max(0f, area.width - 2f * pad), Mathf.Max(0f, area.height - 2f * pad));

            float contentWidth = Mathf.Max(10f, inner.width - 20f);
            float contentHeight = _bodyStyle.CalcHeight(new GUIContent(pageText), contentWidth);
            var content = new Rect(0f, 0f, contentWidth, contentHeight);

            _scroll = GUI.BeginScrollView(inner, _scroll, content);
            GUI.Label(new Rect(0f, 0f, contentWidth, contentHeight), pageText, _bodyStyle);
            GUI.EndScrollView();
        }

        private void DrawSettings()
        {
            // Ред. 55: «Настройки» — отдельная страница с раскладкой как у главного меню:
            // заголовок сверху по центру, три горизонтальных ползунка с подписями,
            // кнопка «Принять» — центр-низ панели. Всё вписано в панель.
            float margin = PanelMargin;
            var panel = new Rect(margin, margin,
                Mathf.Max(0f, VW - 2f * margin), Mathf.Max(0f, VH - 2f * margin));

            DrawPanel(panel);

            float pad = Mathf.Min(PanelPadding, Mathf.Min(panel.width, panel.height) * 0.25f);
            float contentW = Mathf.Max(0f, panel.width - 2f * pad);

            // Пока страница открыта, ползунки меняют только «черновик»; в SoundSettings
            // (и PlayerPrefs) значения попадают по кнопке «Принять».
            if (!_settingsReady)
            {
                _pendingMaster = SoundSettings.Volume;
                _pendingMusic = SoundSettings.MusicVolume;
                _pendingSfx = SoundSettings.SfxVolume;
                _settingsReady = true;
            }

            // Заголовок — верх-центр, как название игры в главном меню.
            float titleH = 120f;
            const string headerText = "Настройки";
            int baseTitleSize = _titleStyle.fontSize;
            float titleWidth = _titleStyle.CalcSize(new GUIContent(headerText)).x;
            if (titleWidth > contentW && titleWidth > 0f)
            {
                _titleStyle.fontSize = Mathf.Max(28,
                    Mathf.FloorToInt(baseTitleSize * contentW / titleWidth));
            }

            var titleRect = new Rect(panel.x + pad, panel.y + pad, contentW, titleH);
            GUI.Label(titleRect, headerText, _titleStyle);
            _titleStyle.fontSize = baseTitleSize;

            // Кнопка «Принять» — центр-низ панели, размеры из MainMenuConfig.
            float bw = config != null && config.buttonWidth > 0f ? config.buttonWidth : 420f;
            float bh = config != null && config.buttonHeight > 0f ? config.buttonHeight : 64f;
            bw = Mathf.Min(bw, contentW);
            var applyRect = new Rect(panel.x + pad + (contentW - bw) * 0.5f,
                panel.yMax - pad - bh, bw, bh);

            if (MenuButton(applyRect, applyButtonLabel, _buttonStyle))
            {
                SoundSettings.Volume = _pendingMaster;
                SoundSettings.MusicVolume = _pendingMusic;
                SoundSettings.SfxVolume = _pendingSfx;
                _settingsReady = false;
                _page = MainMenuPage.Main;
                _scroll = Vector2.zero;
            }

            // Три ползунка делят остаток панели между заголовком и кнопкой.
            float sp = SettingsPadding;
            float rowX = panel.x + pad + sp;
            float rowW = Mathf.Max(0f, contentW - 2f * sp);
            float top = titleRect.yMax + sp * 0.5f;
            float bottom = applyRect.y - sp;
            float rowH = Mathf.Max(0f, bottom - top) / 3f;

            // Ред. 56: размеры трёх ползунков и кегль подписей — из MainMenuConfig.
            // 0 в поле — авто (как в ред. 55).
            int fixedFont = config != null && config.settingsFontSize > 0f
                ? Mathf.Clamp(Mathf.RoundToInt(config.settingsFontSize), 6, 80) : 0;
            float labelH = fixedFont > 0
                ? Mathf.Clamp(fixedFont * 1.3f, 18f, Mathf.Max(18f, rowH * 0.6f))
                : Mathf.Clamp(rowH * 0.42f, 18f, 44f);
            float sliderH = config != null && config.settingsSliderHeight > 0f
                ? Mathf.Clamp(config.settingsSliderHeight, 8f, Mathf.Max(8f, rowH * 0.7f))
                : Mathf.Max(16f, Mathf.Min(28f, rowH * 0.3f));
            float valueW = fixedFont > 0 ? Mathf.Max(72f, fixedFont * 2.4f) : 72f;

            float maxSliderW = Mathf.Max(80f, rowW - valueW - 12f);
            float sliderW = config != null && config.settingsSliderWidth > 0f
                ? Mathf.Clamp(config.settingsSliderWidth, 40f, maxSliderW)
                : maxSliderW;
            float blockW = sliderW + 12f + valueW;
            float blockX = rowX + Mathf.Max(0f, (rowW - blockW) * 0.5f);

            DrawSliderRow(blockX, top, rowH, blockW, labelH, sliderH, valueW, soundVolumeLabel, ref _pendingMaster, fixedFont);
            DrawSliderRow(blockX, top + rowH, rowH, blockW, labelH, sliderH, valueW, musicVolumeLabel, ref _pendingMusic, fixedFont);
            DrawSliderRow(blockX, top + rowH * 2f, rowH, blockW, labelH, sliderH, valueW, sfxVolumeLabel, ref _pendingSfx, fixedFont);

            // Ред. 57: красная надпись поперёк страницы настроек. Снимается галочкой
            // settingsWipCaption в MainMenuConfig.
            if (config == null || config.settingsWipCaption)
            {
                string wip = config != null && !string.IsNullOrEmpty(config.settingsWipCaptionText)
                    ? config.settingsWipCaptionText
                    : "ПОКА НЕ РАБОТАЕТ";
                float wipH = Mathf.Clamp(rowH * 0.7f, 28f, 180f);
                var wipRect = new Rect(panel.x + pad, top + (rowH * 3f - wipH) * 0.5f, contentW, wipH);
                FitLabel(wipRect, wip, _wipStyle, 0f, 0f);
            }
        }

        /// <summary>
        /// Ред. 55: строка настроек — подпись, горизонтальный ползунок, значение в процентах.
        /// Ред. 56: фиксированный кегль fixedFont (0 — подпись вписывается в строку, FitLabel).
        /// Содержимое строки центрируется по вертикали в отведённой ей полосе rowH.
        /// </summary>
        private void DrawSliderRow(float x, float y, float rowH, float w, float labelH, float sliderH,
            float valueW, string label, ref float value, int fixedFont)
        {
            const float labelGap = 6f;
            float contentH = labelH + labelGap + sliderH;
            float oy = y + Mathf.Max(0f, (rowH - contentH) * 0.5f);

            float sliderW = Mathf.Max(80f, w - valueW - 12f);
            float sliderY = oy + labelH + labelGap;

            DrawSliderText(new Rect(x, oy, sliderW, labelH), label, fixedFont);

            // Ред. 57: ползунок свой — толщина полосы и размер бегунка из MainMenuConfig.
            float thickness = config != null && config.settingsSliderThickness > 0f
                ? config.settingsSliderThickness : 8f;
            float handle = config != null && config.settingsSliderHandleSize > 0f
                ? config.settingsSliderHandleSize : sliderH;

            float v = DrawSlider(new Rect(x, sliderY, sliderW, sliderH), value, thickness, handle);
            if (Mathf.Abs(v - value) > 0.0005f) value = Mathf.Clamp01(v);

            // Процент — справа от ползунка, по центру его высоты.
            float valueY = sliderY + sliderH * 0.5f - labelH * 0.5f;
            DrawSliderText(new Rect(x + sliderW + 12f, valueY, valueW, labelH),
                Mathf.RoundToInt(value * 100f) + "%", fixedFont);
        }

        /// <summary>
        /// Ред. 56: текст строки настроек. Кегль 0 — подпись вписывается в область (FitLabel),
        /// больше 0 — рисуется заданным кеглем (settingsFontSize).
        /// </summary>
        private void DrawSliderText(Rect r, string text, int fixedFont)
        {
            if (fixedFont <= 0) { FitLabel(r, text, _settingsStyle, 0f, 2f); return; }

            int saved = _settingsStyle.fontSize;
            _settingsStyle.fontSize = fixedFont;
            GUI.Label(r, text, _settingsStyle);
            _settingsStyle.fontSize = saved;
        }

        /// <summary>
        /// Ред. 57: горизонтальный ползунок настройки. Рисуется сам (полоса, заливка, бегунок),
        /// поэтому толщина полосы и размер бегунка задаются конфигом. Клик и протяжка внутри
        /// области ползунка двигают бегунок.
        /// </summary>
        private float DrawSlider(Rect r, float value, float thickness, float handle)
        {
            value = Mathf.Clamp01(value);

            float hSize = Mathf.Clamp(handle, 4f, Mathf.Max(4f, r.height));
            float barH = Mathf.Clamp(thickness, 2f, Mathf.Max(2f, r.height));

            // Полоса короче области на полбегунка с каждой стороны — бегунок на краях
            // не вылезает за прямоугольник ползунка.
            float barX = r.x + hSize * 0.5f;
            float barW = Mathf.Max(1f, r.width - hSize);
            float cy = r.y + r.height * 0.5f;

            int id = GUIUtility.GetControlID(FocusType.Passive);
            Event e = Event.current;

            if (e != null)
            {
                switch (e.GetTypeForControl(id))
                {
                    case EventType.MouseDown:
                        if (r.Contains(e.mousePosition))
                        {
                            GUIUtility.hotControl = id;
                            value = Mathf.Clamp01((e.mousePosition.x - barX) / barW);
                            e.Use();
                        }
                        break;

                    case EventType.MouseDrag:
                        if (GUIUtility.hotControl == id)
                        {
                            value = Mathf.Clamp01((e.mousePosition.x - barX) / barW);
                            e.Use();
                        }
                        break;

                    case EventType.MouseUp:
                        if (GUIUtility.hotControl == id)
                        {
                            GUIUtility.hotControl = 0;
                            e.Use();
                        }
                        break;
                }
            }

            if (e == null || e.type == EventType.Repaint)
            {
                Fill(new Rect(barX, cy - barH * 0.5f, barW, barH), SliderTrackColor);
                Fill(new Rect(barX, cy - barH * 0.5f, barW * value, barH), SliderFillColor);
                Fill(new Rect(barX + barW * value - hSize * 0.5f, cy - hSize * 0.5f, hSize, hSize), SliderHandleColor);
            }

            return value;
        }

        // ------------------------------------------------------------ кнопки и спрайты

        /// <summary>
        /// Кнопка меню: фон — спрайт из конфига (обычный / под курсором / нажатый) или
        /// однотонная плашка; подпись — свой GUI.Label, клик — невидимой кнопкой
        /// GUIStyle.none, поэтому стиль IMGUI не может перекрыть спрайт фона.
        /// </summary>
        private bool MenuButton(Rect r, string label, GUIStyle textStyle)
        {
            Sprite idle = config != null ? config.buttonBackground : null;

            if (idle == null)
            {
                Fill(r, ButtonColor);
            }
            else
            {
                bool hover = r.Contains(Event.current.mousePosition);
                bool down = IsPressed(r);

                Sprite surface = idle;
                Color tint = Color.white;

                if (down)
                {
                    if (config.buttonBackgroundPressed != null)
                    {
                        surface = config.buttonBackgroundPressed;
                    }
                    else
                    {
                        float k = Mathf.Clamp01(config.pressedDarken);
                        tint = new Color(k, k, k, 1f);
                    }
                }
                else if (hover && config.buttonBackgroundHover != null)
                {
                    surface = config.buttonBackgroundHover;
                }

                DrawSprite(r, surface, tint);
            }

            // Клик — невидимой кнопкой без стиля: GUIStyle.none ничего не рисует и
            // не перекрывает спрайт. Подпись рисуем сами, поверх фона.
            bool clicked = GUI.Button(r, GUIContent.none, GUIStyle.none);

            // Подпись с внутренним отступом кнопки.
            // Ред. 54: подпись вписывается в кнопку; отступ по высоте — ButtonTextPaddingY.
            FitLabel(r, label, textStyle, ButtonPaddingX, ButtonTextPaddingY);

            return clicked;
        }

        /// <summary>
        /// Ред. 54: подпись кнопки вписывается в её прямоугольник. Кегль стартует от высоты
        /// кнопки за вычетом отступа padY и уменьшается, пока строка не влезет по ширине.
        /// Базовый кегль стиля восстанавливается после рисования.
        /// </summary>
        private static void FitLabel(Rect r, string text, GUIStyle style, float padX, float padY)
        {
            if (style == null || string.IsNullOrEmpty(text)) return;

            float w = Mathf.Max(1f, r.width - 2f * padX);
            float h = Mathf.Max(1f, r.height - 2f * padY);
            var rect = new Rect(r.x + padX, r.y + padY, w, h);

            int saved = style.fontSize;
            var content = new GUIContent(text);

            int fs = Mathf.Max(6, Mathf.RoundToInt(h * 1.15f));
            style.fontSize = fs;

            while (fs > 6)
            {
                var size = style.CalcSize(content);
                if (size.x <= w && size.y <= h) break;
                fs--;
                style.fontSize = fs;
            }

            GUI.Label(rect, content, style);
            style.fontSize = saved;
        }

        /// <summary>
        /// Нажатие запоминаем по кадру, как GameHud: MouseDown и Repaint приходят
        /// в одном кадре разными событиями.
        /// </summary>
        private bool IsPressed(Rect r)
        {
            var e = Event.current;
            if (e == null) return false;

            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && r.Contains(e.mousePosition))
            {
                _pressFrame = Time.frameCount;
                _pressPos = e.mousePosition;
                return true;
            }

            return _pressFrame == Time.frameCount && r.Contains(_pressPos);
        }

        /// <summary>
        /// Кнопка-спрайт туториала: фон — спрайт (нажатая затемняется на pressedDarken),
        /// без спрайта — плитка buttonColor с подписью. Клик — невидимая кнопка IMGUI,
        /// поэтому стиль IMGUI не перекрывает спрайт.
        /// </summary>
        private bool TutorialButton(Rect r, Sprite sprite, string label)
        {
            if (sprite != null)
            {
                float k = IsPressed(r) ? Mathf.Clamp01(config != null ? config.pressedDarken : 0.82f) : 1f;
                DrawSprite(r, sprite, new Color(k, k, k, 1f));
            }
            else
            {
                Fill(r, ButtonColor);
            }

            bool clicked = GUI.Button(r, GUIContent.none, GUIStyle.none);

            if (sprite == null)
            {
                // Ред. 54: подпись тоже вписывается в кнопку.
                FitLabel(r, label, _smallButtonStyle, ButtonPaddingX, ButtonTextPaddingY);
            }

            return clicked;
        }

        /// <summary>Ширина кнопки туториала по пропорциям её спрайта; без спрайта — 2:1.</summary>
        private static float TutorialButtonWidth(Sprite sprite, float height)
        {
            float aspect = sprite != null ? SpriteAspect(sprite) : 2f;
            if (aspect <= 0f) aspect = 2f;
            return height * aspect;
        }

        /// <summary>Вписать спрайт в область без искажения пропорций, по центру.</summary>
        private static void DrawSpriteContain(Rect area, Sprite sprite, Color tint)
        {
            if (sprite == null || area.width <= 0f || area.height <= 0f) return;

            float aspect = SpriteAspect(sprite);
            float w = area.width;
            float h = w / aspect;

            if (h > area.height)
            {
                h = area.height;
                w = h * aspect;
            }

            var r = new Rect(area.x + (area.width - w) * 0.5f, area.y + (area.height - h) * 0.5f, w, h);
            DrawSprite(r, sprite, tint);
        }

        private static float SpriteAspect(Sprite sprite)
        {
            if (sprite == null) return 1f;

            var tr = sprite.textureRect;
            if (tr.height <= 0f || tr.width <= 0f) return 1f;

            return tr.width / tr.height;
        }

        private static void DrawSprite(Rect r, Sprite sprite, Color tint)
        {
            var tex = sprite != null ? sprite.texture : null;
            if (tex == null) return;

            var tr = sprite.textureRect;
            if (tr.width <= 0f || tr.height <= 0f) return;

            var uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);

            var saved = GUI.color;
            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(r, tex, uv, true);
            GUI.color = saved;
        }

        // ------------------------------------------------------------ действия

        private bool HasTutorialSprites()
        {
            return config != null && config.tutorialSprites != null && config.tutorialSprites.Length > 0;
        }

        private int TutorialPageCount()
        {
            int texts = tutorialPages != null ? tutorialPages.Length : 0;
            int sprites = HasTutorialSprites() ? config.tutorialSprites.Length : 0;

            if (texts == 0 && sprites == 0) return DefaultTutorialPages.Length;

            return Mathf.Max(texts, sprites);
        }

        private string TutorialText(int index)
        {
            if (tutorialPages != null && tutorialPages.Length > 0)
                return index >= 0 && index < tutorialPages.Length ? tutorialPages[index] : "";

            if (!HasTutorialSprites())
                return index >= 0 && index < DefaultTutorialPages.Length ? DefaultTutorialPages[index] : "";

            return "";
        }

        private Sprite TutorialSprite(int index)
        {
            if (!HasTutorialSprites()) return null;

            var sprites = config.tutorialSprites;
            return index >= 0 && index < sprites.Length ? sprites[index] : null;
        }

        /// <summary>Кнопка «Начать игру»: загружает сцену game по имени из Build Settings.</summary>
        public void StartGame()
        {
            Time.timeScale = 1f;
            _error = "";

            int index = FindSceneIndex(gameSceneName);

            if (index < 0)
            {
                _error = "Сцена «" + gameSceneName + "» не найдена в Build Settings. " +
                         "Добавьте её в список сцен после сцены MainMenu.";
                Debug.LogError("[MainMenu] " + _error);
                return;
            }

            SceneManager.LoadScene(index);
        }

        /// <summary>Кнопка «Выход»: закрывает приложение (в редакторе — останавливает Play).</summary>
        public void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private static int FindSceneIndex(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return -1;

            int count = SceneManager.sceneCountInBuildSettings;
            int fallback = -1;

            for (int i = 0; i < count; i++)
            {
                string path = SceneUtility.GetScenePathByBuildIndex(i);
                if (string.IsNullOrEmpty(path)) continue;

                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                if (string.IsNullOrEmpty(name)) continue;

                if (name == sceneName) return i;

                if (fallback < 0 && string.Equals(name, sceneName, System.StringComparison.OrdinalIgnoreCase))
                    fallback = i;
            }

            return fallback;
        }
    }
}
