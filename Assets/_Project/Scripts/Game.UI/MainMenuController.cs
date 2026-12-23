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

        private MainMenuPage _page = MainMenuPage.Main;
        private int _tutorialIndex;
        private Vector2 _scroll;
        private string _error = "";

        private int _pressFrame = -1;
        private Vector2 _pressPos;

        private GUIStyle _titleStyle;
        private GUIStyle _subtitleStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _smallButtonStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _settingsStyle;
        private GUIStyle _errorStyle;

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
        private float ButtonPaddingY => config != null ? Mathf.Max(0f, config.buttonPaddingY) : 4f;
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
            _headerStyle = MakeLabel(24, FontStyle.Bold, TextAnchor.MiddleLeft, false, TitleColor);
            _bodyStyle = MakeLabel(20, FontStyle.Normal, TextAnchor.UpperLeft, true, BodyColor);
            _settingsStyle = MakeLabel(20, FontStyle.Normal, TextAnchor.MiddleLeft, false, BodyColor);
            _errorStyle = MakeLabel(16, FontStyle.Normal, TextAnchor.MiddleCenter, true, ErrorColor);
            _buttonStyle = MakeLabel(26, FontStyle.Bold, TextAnchor.MiddleCenter, false, buttonText);
            _smallButtonStyle = MakeLabel(18, FontStyle.Normal, TextAnchor.MiddleCenter, false, buttonText);

            if (font == null) return;

            _titleStyle.font = font;
            _subtitleStyle.font = font;
            _headerStyle.font = font;
            _bodyStyle.font = font;
            _settingsStyle.font = font;
            _errorStyle.font = font;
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
            float bh = 64f;
            float gap = ButtonSpacing;
            float blockHeight = 4f * bh + 3f * gap;

            // Стопка «заголовок — подзаголовок — кнопки» центрируется в панели,
            // но не ближе panelPadding к её краям.
            float total = titleH + TitleSpacing + subtitleH + ButtonsTopSpacing + blockHeight;
            float top = panel.y + Mathf.Max(pad, (panel.height - total) * 0.5f);

            GUI.Label(new Rect(panel.x + pad, top, contentW, titleH), title, _titleStyle);
            _titleStyle.fontSize = baseTitleSize;

            float subtitleY = top + titleH + TitleSpacing;
            GUI.Label(new Rect(panel.x + pad, subtitleY, contentW, subtitleH), subtitle, _subtitleStyle);

            float bw = Mathf.Min(contentW, 420f);
            float x = panel.x + pad + (contentW - bw) * 0.5f;
            float y = subtitleY + subtitleH + ButtonsTopSpacing;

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
                _page = MainMenuPage.Settings;
                _scroll = Vector2.zero;
            }
            y += bh + gap;

            if (MenuButton(new Rect(x, y, bw, bh), "Выход", _buttonStyle)) QuitGame();

            if (!string.IsNullOrEmpty(_error))
                GUI.Label(new Rect(panel.x + pad, panel.y + panel.height - pad - 68f, contentW, 68f), _error, _errorStyle);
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
            // Ред. 24: панель во весь экран минус panelMargin (как в DrawMain), потолка 520 нет.
            float margin = PanelMargin;
            var panel = new Rect(margin, margin,
                Mathf.Max(0f, VW - 2f * margin), Mathf.Max(0f, VH - 2f * margin));

            DrawPanel(panel);

            float pad = Mathf.Min(PanelPadding, Mathf.Min(panel.width, panel.height) * 0.25f);
            float contentW = Mathf.Max(0f, panel.width - 2f * pad);

            float headerH = 42f;
            float headerY = panel.y + pad;
            GUI.Label(new Rect(panel.x + pad, headerY, contentW, headerH), "Настройки", _headerStyle);

            float bh = 52f;
            float by = panel.y + panel.height - pad - bh;

            float sp = SettingsPadding;
            float rowX = panel.x + pad + sp;
            float rowW = Mathf.Max(0f, contentW - 2f * sp);
            float y = headerY + headerH + 8f + sp + 12f;

            // Громкость звука (ред. 36): та же запись PlayerPrefs (SoundSettings.Volume),
            // которую читает SoundRuntime перед каждым звуком, — менять её можно на ходу.
            GUI.Label(new Rect(rowX, y, rowW, 30f), soundVolumeLabel, _settingsStyle);

            y += 38f;
            const float valueW = 72f;
            float sliderW = Mathf.Max(80f, rowW - valueW - 12f);

            float volume = GUI.HorizontalSlider(new Rect(rowX, y + 4f, sliderW, 24f),
                SoundSettings.Volume, 0f, 1f);
            if (Mathf.Abs(volume - SoundSettings.Volume) > 0.0005f) SoundSettings.Volume = volume;

            GUI.Label(new Rect(rowX + sliderW + 12f, y, valueW, 30f),
                Mathf.RoundToInt(SoundSettings.Volume * 100f) + "%", _settingsStyle);

            if (MenuButton(new Rect(panel.x + pad + (contentW - 200f) * 0.5f, by, 200f, bh),
                    "Назад", _smallButtonStyle))
            {
                _page = MainMenuPage.Main;
                _scroll = Vector2.zero;
            }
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
            float px = ButtonPaddingX;
            float py = ButtonPaddingY;
            var labelRect = new Rect(r.x + px, r.y + py,
                Mathf.Max(0f, r.width - 2f * px), Mathf.Max(0f, r.height - 2f * py));
            GUI.Label(labelRect, label, textStyle);

            return clicked;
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
                float px = ButtonPaddingX;
                float py = ButtonPaddingY;
                var labelRect = new Rect(r.x + px, r.y + py,
                    Mathf.Max(0f, r.width - 2f * px), Mathf.Max(0f, r.height - 2f * py));

                GUI.Label(labelRect, label, _smallButtonStyle);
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
