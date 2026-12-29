using System.Collections.Generic;
using System.Text;
using Game.Config;
using Game.Contracts;
using Game.Economy;
using Game.Entities;
using UnityEngine;

namespace Game.UI
{
    /// <summary>
    /// HUD на IMGUI под мобильный ландшафт (GDD §17).
    /// Раскладка: верхняя линейка (прогресс победы + таймер партии + иконки ресурсов),
    /// справа колонка квадратных иконок постройки со скроллом, слева снизу одно
    /// всплывающее окно — оно же карточка постройки, тайла, здания и юнита.
    /// </summary>
    public sealed class GameHud : MonoBehaviour, IResourceChanged, IGameOver, IWaveStarted
    {
        private enum PopupAction { None, StartBuilding, StopBuilding, RepairBuilding, Patrol, Attention, CancelPlacement }

        private EntityRegistry _reg;
        private EconomySystem _economy;
        private EconomyConfig _ecoConfig;
        private RuleConfig _rules;
        private BuildingSystem _buildings;
        private HudConfig _hud;
        private IMobilization _mobilization;

        /// <summary>Звук (ред. 36): флаг «Внимание» и прочие отклики интерфейса. Может быть пустым.</summary>
        public ISoundService Sound;

        /// <summary>Номер системного сообщения мобилизации: показываем один раз.</summary>
        private int _mobMessageSerial = -1;

        /// <summary>Каталог без ратуши: она одна и ставится автоматически.</summary>
        private readonly List<BuildingConfig> _menu = new List<BuildingConfig>();

        private readonly StringBuilder _sb = new StringBuilder(512);
        private Vector2 _scroll;
        private bool _listDragActive;
        private bool _listDragged;
        private float _listDragStartY;

        private string _lastMessage = "";
        private float _messageTimer;
        private bool _gameOver;
        private string _gameOverText;

        private RuntimeBuilding _selected;
        private RuntimeUnit _selectedUnit;
        private GridPos _selectedCell;
        private bool _hasCell;

        /// <summary>Ред. 49: страница карточки клетки: юнит → здание → биом (тап по той же клетке листает).</summary>
        private int _popupPage;
        /// <summary>Ред. 49: сейчас показана карточка здания (кнопки «Разрушить» и действие — только на ней).</summary>
        private bool _buildingPage;

        private bool _patrolMode;
        private int _placementId = -1;

        /// <summary>Кадр и точка последнего нажатия: по ним рисуется состояние «нажата».</summary>
        private int _pressFrame = -1;
        private Vector2 _pressPos;

        private string _popupTitle;
        private string _popupBody;
        private string _popupHighlight;
        private PopupAction _popupAction;

        /// <summary>Снос требует второго нажатия: первый тап только предупреждает.</summary>
        private int _demolishConfirmId = -1;
        private float _demolishConfirmUntil;
        private Rect _popupRect;

        /// <summary>Выход тоже требует второго нажатия (ред. 28).</summary>
        private float _exitConfirmUntil;

        private GUIStyle _label;
        private GUIStyle _title;
        private GUIStyle _center;
        private GUIStyle _status;

        // Таймер партии: считается от старта сцены до GameOver.
        private float _runSeconds;

        // Предупреждения о нехватке: считаются раз в кадр в Update.
        private bool _foodLow;
        private bool _goldLow;

        // Баннер начала волны.
        private string _bannerText;
        private float _bannerTimer;

        public int PlacementBuildingId => _placementId;
        public RuntimeUnit SelectedUnit => _selectedUnit;
        public bool PatrolMode => _patrolMode;

        /// <summary>Время текущей партии, секунд. Нужно и таймеру, и заглушке рекордов.</summary>
        public float ElapsedSeconds => _runSeconds;

        // ------------------------------------------------------------ геометрия

        private HudConfig Cfg => _hud;
        private float MX => Cfg != null ? Cfg.marginX : 8f;
        private float MY => Cfg != null ? Cfg.marginY : 8f;
        private float TopH => Cfg != null ? Cfg.topBarHeight : 54f;

        /// <summary>Ред. 49: базовый кегль HUD. На телефоне умножен на mobileFontScale.</summary>
        private int FontSize => Mathf.RoundToInt((Cfg != null ? Cfg.fontSize : 14) * FontScale);

        private float FontScale => Application.isMobilePlatform && Cfg != null
            ? Mathf.Clamp(Cfg.mobileFontScale, 1f, 2f)
            : 1f;

        /// <summary>Ред. 49: нижний предел подгонки подписей (HudConfig.minFontSize).</summary>
        private int MinLabelFont => Cfg != null ? Mathf.Max(6, Cfg.minFontSize) : 10;

        // ---------------------------------------------------- ред. 50: кегль инфо-панели

        private float InfoFontScale => Cfg != null ? Mathf.Clamp(Cfg.infoFontScale, 1f, 2f) : 1f;

        /// <summary>Кегль строк инфо-панели: базовый кегль HUD × infoFontScale.</summary>
        private int InfoFontSize => Mathf.RoundToInt(FontSize * InfoFontScale);

        /// <summary>Кегль заголовка и подсвеченной строки инфо-панели.</summary>
        private int InfoTitleFont => Mathf.RoundToInt((FontSize + 2) * InfoFontScale);

        /// <summary>Высота полосы заголовка: не меньше infoTitleHeight и с запасом под кегль.</summary>
        private float InfoTitleH => Mathf.Max(TitleH, InfoTitleFont + 8f);

        /// <summary>Высота подсвеченной строки (статус здания, стоимость постройки).</summary>
        private float InfoHighlightH => Mathf.Max(InfoTitleH * 0.78f, InfoFontSize + 12f);

        /// <summary>Шаг строки текста инфо-панели.</summary>
        private float InfoLineH => Mathf.Max(12f, InfoFontSize + 4f);

        /// <summary>Высота кнопок инфо-панели — растёт вместе с кеглем текста.</summary>
        private float InfoButtonH => Mathf.Max(34f, InfoFontSize + 16f);

        private float MenuPadX => Cfg != null ? Cfg.menuPaddingX : 6f;
        private float MenuPadY => Cfg != null ? Cfg.menuPaddingY : 6f;
        private float InfoPad => Cfg != null ? Cfg.infoPadding : 10f;
        private float InfoButtonPad => Cfg != null ? Cfg.infoButtonPadding : 8f;
        private TextAnchor InfoAnchor => Cfg != null ? Cfg.infoTextAnchor : TextAnchor.UpperLeft;
        private bool InfoFit => Cfg != null && Cfg.infoFitToPanel;
        private int InfoMinFont => Cfg != null ? Cfg.infoMinFontSize : 9;
        private float TitleH => Cfg != null ? Cfg.infoTitleHeight : 26f;
        private float MyTop => MY + TopH + MY;
        private float StatusWidthFraction => Cfg != null ? Cfg.statusWidthFraction : 0.3f;
        private float StatusHeight => Cfg != null ? Cfg.statusHeight : 30f;
        /// <summary>Ред. 60: высота строки состояния. Если показана кнопка «Выход» —
        /// равна её высоте (ExitHeight), иначе statusHeight.</summary>
        private float StatusLineHeight => ShowExitButton ? Mathf.Max(1f, ExitHeight) : StatusHeight;
        private float StatusPad => Cfg != null ? Cfg.statusPadding : 6f;
        private float StatusOffsetY => Cfg != null ? Cfg.statusOffsetY : 0f;
        private float Icon => Mathf.Clamp(VW * (Cfg != null ? Cfg.menuItemFraction : 0.125f), 40f, 260f);
        private float ResGap => Mathf.Max(2f, Mathf.Min(MX, MY) * 0.3f);
        private float ResSide
        {
            get
            {
                float side = Mathf.Max(12f, TopH - 2f * ResGap);

                // Ред. 49: на узком экране (мобильный браузер, окно 800 px) ячейки ресурсов
                // ужимаются, чтобы панель ресурсов, таймер и шкала прогресса влезли в ширину.
                float room = (VW - 2f * MX - TimerWidth - 2f * MX - 28f) / ResourceCellCount;
                if (room > 0f) side = Mathf.Min(side, Mathf.Max(12f, (room - 3f * ResGap) * 0.5f));

                return side;
            }
        }
        private float ResCellW => 2f * ResSide + 3f * ResGap;

        /// <summary>Ширина плашки таймера партии — между шкалой прогресса и ресурсами.</summary>
        private float TimerWidth => Mathf.Clamp(VW * 0.12f, 84f, 150f);

        /// <summary>
        /// Ред. 49: масштаб HUD от физического размера экрана.
        /// На телефоне 1 виртуальный px = 1 dp (dpi/160): кегль 14 читается как системный
        /// текст Android. Мобильный браузер в CSS-пикселях держит логическую высоту около
        /// 800 (это примерно dp телефона). На десктопе — как было в ред. 48: 1 при ширине
        /// ≥ 900, 1.1 в узком окне; ниже 1 не опускаемся никогда.
        /// </summary>
        private float UiScale
        {
            get
            {
                if (Application.isMobilePlatform)
                {
                    float dpi = Screen.dpi;

                    // Настоящий dpi (300–500) бывает в APK и в браузере с canvas в пикселях
                    // устройства: тогда Screen.width / dpi даёт диагональ 5–8 дюймов.
                    float inches = dpi > 1f ? Screen.width / dpi : 0f;
                    if (dpi > 150f && inches >= 2.5f) return Mathf.Clamp(dpi / 160f, 1f, 3f);

                    // Браузер в CSS-пикселях (dpi ≈ 96): логическая высота около 800,
                    // как у телефона в dp. Ниже 1 не ужимаем.
                    return Mathf.Clamp(Screen.height / 800f, 1f, 2f);
                }

                // Десктоп: в узком окне интерфейс чуть крупнее, но никогда меньше 1 —
                // иначе в окне 800×450 текст становится нечитаемым (ред. 49).
                if (Screen.width < 900) return 1.1f;
                return 1f;
            }
        }

        private float VW => Screen.width / UiScale;
        private float VH => Screen.height / UiScale;

        private const int ResourceCellCount = 7; // четыре ресурса + население: всего, свободные, войска

        private Rect TopBarRect => new Rect(MX, MY, VW - 2f * MX, TopH);

        private Rect ResourcesRect =>
            new Rect(VW - MX - ResCellW * ResourceCellCount, MY, ResCellW * ResourceCellCount, TopH);

        private bool ShowExitButton => Cfg == null || Cfg.exitButtonEnabled;
        private float ExitHeight => Cfg != null ? Mathf.Max(0f, Cfg.exitButtonHeight) : 34f;
        private float ExitGap => Cfg != null ? Mathf.Max(0f, Cfg.exitButtonGap) : 6f;

        /// <summary>Кнопка выхода: анкер к правой стороне, под ресурсами и над меню строительства.</summary>
        private Rect ExitButtonRect
        {
            get
            {
                float w = Cfg != null && Cfg.exitButtonWidth > 0f
                    ? Cfg.exitButtonWidth
                    : Mathf.Clamp(VW * (Cfg != null ? Cfg.exitButtonWidthFraction : 0.16f), 72f, 260f);
                w = Mathf.Min(w, Mathf.Max(0f, VW - 2f * MX));
                float right = VW - MX - (Cfg != null ? Mathf.Max(0f, Cfg.exitButtonRightMargin) : 0f);
                return new Rect(right - w, MY + TopH + MY, w, ExitHeight);
            }
        }

        private float ExitAreaHeight => ShowExitButton ? ExitHeight + ExitGap : 0f;

        private Rect MenuPanelRect =>
            new Rect(VW - MX - Icon - 2f * MenuPadX, MY + TopH + MY + ExitAreaHeight,
                Icon + 2f * MenuPadX, Mathf.Max(0f, VH - TopH - 3f * MY - ExitAreaHeight));

        private Rect MenuRect
        {
            get
            {
                var panel = MenuPanelRect;
                return new Rect(panel.x + MenuPadX, panel.y + MenuPadY,
                    Mathf.Max(0f, panel.width - 2f * MenuPadX),
                    Mathf.Max(0f, panel.height - 2f * MenuPadY));
            }
        }

        private float PopupWidth => Mathf.Min(VW * (Cfg != null ? Cfg.popupWidthFraction : 0.42f), VW - 2f * MX);

        // ------------------------------------------------------------ публичное API

        public void Initialize(EntityRegistry reg, EconomySystem eco, EconomyConfig ecoCfg,
            RuleConfig rules, BuildingSystem buildings,
            List<BuildingConfig> catalog, HudConfig hudCfg = null,
            IMobilization mobilization = null)
        {
            _reg = reg;
            _economy = eco;
            _ecoConfig = ecoCfg;
            _rules = rules;
            _buildings = buildings;
            _hud = hudCfg;
            _mobilization = mobilization;
            _runSeconds = 0f;

            _menu.Clear();

            if (catalog != null)
            {
                // 1. Явный порядок из HudConfig.buildMenuOrder: только существующие id,
                //    без ратуши и без дублей. Пустой список — порядок каталога.
                if (hudCfg != null && hudCfg.buildMenuOrder != null)
                {
                    for (int i = 0; i < hudCfg.buildMenuOrder.Length; i++)
                    {
                        var c = FindInCatalog(catalog, hudCfg.buildMenuOrder[i]);
                        if (c == null || c.isTownHall) continue;
                        if (_menu.Contains(c)) continue;
                        _menu.Add(c);
                    }
                }

                // 2. Остальные — в порядке каталога: новое здание видно, даже если его
                //    забыли вписать в buildMenuOrder.
                for (int i = 0; i < catalog.Count; i++)
                {
                    var c = catalog[i];
                    if (c == null) continue;
                    if (c.isTownHall) continue;
                    if (_menu.Contains(c)) continue;
                    _menu.Add(c);
                }
            }

            Pointer.SetUiGuard(IsPointerOverUI);
        }

        public void Select(RuntimeBuilding b)
        {
            _selected = b;
            if (b != null) { _selectedCell = b.cell; _hasCell = true; }
        }

        public void SelectUnit(RuntimeUnit u)
        {
            _selectedUnit = u;
            if (u != null) { _selectedCell = u.cell; _hasCell = true; }
        }

        public void SelectTile(GridPos cell)
        {
            // Ред. 49: повторный тап по той же клетке листает карточки: юнит → здание → биом.
            // Тап по другой клетке начинает с первой страницы (юнит, если он там стоит).
            if (_hasCell && _selectedCell.x == cell.x && _selectedCell.y == cell.y)
                _popupPage = _popupPage >= 2 ? 0 : _popupPage + 1;   // счётчик держим в 0..2
            else _popupPage = 0;

            _selectedCell = cell;
            _hasCell = true;
        }

        public void SetPatrolMode(bool on)
        {
            _patrolMode = on;
            Message(on ? "Укажите клетку области патруля" : "Патруль отменён");
        }

        public void SetPlacement(int configId)
        {
            _placementId = configId;

            if (configId < 0) return;

            Message("Тапните клетку, чтобы поставить здание");

            // Предупреждаем до траты ресурсов: добывающему зданию нужен не просто
            // ресурс в радиусе, а клетка, к которой есть подход.
            var cfg = FindConfig(configId);
            if (cfg != null && cfg.productionMode == ProductionMode.Gather)
            {
                int range = cfg.hasMaxResourceRange ? Mathf.Max(1, cfg.maxResourceRange) : 8;
                Message($"{cfg.displayName}: нужен ресурс в радиусе {range} " +
                        "и свободный подход к клетке");
            }
        }

        public void Message(string text)
        {
            _lastMessage = text;
            _messageTimer = 4f;
        }

        public void OnResourceChanged(ResourceId r, int total) { }

        public void OnGameOver(GameOverInfo info)
        {
            _gameOver = true;
            _gameOverText = info.win
                ? $"ПОБЕДА: в казне накоплено {_rules.winGoldTarget} золота\nВремя партии: {Clock(_runSeconds)}"
                : $"ПОРАЖЕНИЕ: ратуша разрушена\nВремя партии: {Clock(_runSeconds)}";
        }

        /// <summary>Оповещение о начале волны (баг из теста в редакторе).</summary>
        public void OnWaveStarted(int waveIndex)
        {
            string format = Cfg != null && !string.IsNullOrEmpty(Cfg.waveBannerFormat)
                ? Cfg.waveBannerFormat
                : "ВОЛНА {0}";
            _bannerText = FormatBanner(format, "ВОЛНА {0}", waveIndex + 1);
            _bannerTimer = 3f;
        }

        private static string FormatBanner(string format, string fallback, int value)
        {
            try { return string.Format(string.IsNullOrEmpty(format) ? fallback : format, value); }
            catch { return string.Format(fallback, value); }
        }

        private void Update()
        {
            if (_messageTimer > 0f) _messageTimer -= Time.deltaTime;
            if (_bannerTimer > 0f) _bannerTimer -= Time.deltaTime;

            if (!_gameOver) _runSeconds += Time.deltaTime;

            UpdateShortage();
            UpdateMobilization();
        }

        /// <summary>
        /// Предупреждение до наступления голода и дезертирства: сравниваем запас
        /// с ближайшим списанием, а не с нулём (GDD §17).
        /// </summary>
        private void UpdateShortage()
        {
            _foodLow = false;
            _goldLow = false;

            if (_reg == null || _economy == null) return;

            int needFood = 0;
            int needGold = 0;

            foreach (var u in _reg.AliveUnits())
            {
                if (u == null || u.IsEnemy || u.cfg == null) continue;

                needFood += u.cfg.upkeepFood;

                // В казну уходит только часть зарплаты: остальное оседает в кармане
                // и при списании из казны не снимается.
                if (u.IsCombat)
                {
                    float share = 1f - Mathf.Clamp01(u.cfg.goldPocketFraction);
                    needGold += Mathf.RoundToInt(u.cfg.upkeepGold * share);
                }
            }

            _foodLow = needFood > 0 && _economy.Pool.Available(ResourceId.Food) < needFood;
            _goldLow = needGold > 0 && _economy.Pool.Available(ResourceId.Gold) < needGold;
        }

        public bool IsPointerOverUI(Vector2 screenPosition)
        {
            if (_reg == null) return false;

            float s = UiScale;
            var p = new Vector2(screenPosition.x / s, (Screen.height - screenPosition.y) / s);

            if (TopBarRect.Contains(p)) return true;
            if (_mobilization != null && MobilizeRect.Contains(p)) return true;
            if (ShowExitButton && ExitButtonRect.Contains(p)) return true;
            if (MenuPanelRect.Contains(p)) return true;

            return _popupRect.width > 0f && _popupRect.Contains(p);
        }

        // ------------------------------------------------------------ отрисовка

        private void EnsureStyles()
        {
            int fs = Mathf.Max(8, FontSize);

            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { wordWrap = true };
                _title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false };
                _center = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
                _status = new GUIStyle(GUI.skin.label) { wordWrap = false };
            }

            _label.fontSize = fs;
            _title.fontSize = fs + 2;
            _center.fontSize = fs;
            _status.fontSize = fs;

            var font = Cfg != null ? Cfg.font : null;
            if (font != null)
            {
                _label.font = font;
                _title.font = font;
                _center.font = font;
                _status.font = font;
            }

            _label.alignment = InfoAnchor;
            _title.alignment = Cfg != null ? Cfg.infoTitleAnchor : TextAnchor.MiddleCenter;
            _status.alignment = Cfg != null ? Cfg.statusTextAnchor : TextAnchor.MiddleCenter;

            var c = Cfg != null ? Cfg.textColor : Color.white;
            _label.normal.textColor = c;
            _title.normal.textColor = c;
            _center.normal.textColor = c;
            _status.normal.textColor = c;
        }

        private void OnGUI()
        {
            if (_reg == null || _economy == null || _rules == null) return;

            float s = UiScale;
            var savedMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));

            EnsureStyles();
            RefreshPopup();

            DrawTopBar();
            DrawMobilizeButton();
            DrawExitButton();
            DrawBuildMenu();

            if (_popupTitle != null) DrawPopup();
            else _popupRect = new Rect(0f, 0f, 0f, 0f);

            DrawMessage();
            DrawWaveBanner();
            DrawAlarmBanner();

            if (_gameOver) DrawGameOver();

            GUI.matrix = savedMatrix;
        }

        private void DrawTopBar()
        {
            DrawPanel(TopBarRect, TopBarSprite, TopBarColor);

            var res = ResourcesRect;
            float padLeft = Cfg != null ? Cfg.progressPaddingLeft : 4f;
            float padTop = Cfg != null ? Cfg.progressPaddingTop : 4f;
            float padBottom = Cfg != null ? Cfg.progressPaddingBottom : 4f;

            var bar = TopBarRect;
            float barX = bar.x + padLeft;
            float barY = bar.y + padTop;
            float barH = Mathf.Max(6f, bar.height - padTop - padBottom);

            // Таймер партии стоит между шкалой прогресса и линейкой ресурсов.
            float timerW = TimerWidth;
            float timerX = res.x - MX - timerW;
            var timerRect = new Rect(timerX, barY, timerW, barH);

            float barW = Mathf.Max(0f, timerX - MX - barX);
            var barRect = new Rect(barX, barY, barW, barH);

            if (barRect.width > 20f) DrawProgress(barRect);
            if (timerRect.width > 10f) DrawTimer(timerRect);

            DrawResources(res);
        }

        private void DrawTimer(Rect r)
        {
            DrawPanel(r, Cfg != null ? Cfg.iconBackground : null,
                Cfg != null ? Cfg.iconColor : new Color(0.16f, 0.18f, 0.22f, 0.95f));

            // Ред. 51: таймер партии — заполнением по ячейке (как Fit text у ресурсов).
            DrawFitToRect(r, Clock(_runSeconds), _center);
        }


        /// <summary>
        /// Рисует текст в блоке, уменьшая кегль только для этого блока (ред. 28):
        /// сначала пробуем базовый размер, затем шагаем вниз до minFont, пока
        /// текст не впишется в ширину (wrap = false) или высоту (wrap = true).
        /// Ред. 49: ниже HudConfig.minFontSize не опускаемся — на телефоне мелкий
        /// кегль уже не читается (лучше подпись чуть обрежется, чем не читается).
        /// </summary>
        private void DrawFittedLabel(Rect r, string text, GUIStyle style, int baseFont,
            int minFont = 7, bool wrap = false)
        {
            if (style == null || string.IsNullOrEmpty(text)) return;

            int saved = style.fontSize;
            int floor = Mathf.Max(4, Mathf.Max(Mathf.RoundToInt(minFont), MinLabelFont));
            int fs = Mathf.Max(floor, Mathf.RoundToInt(baseFont));
            var content = new GUIContent(text);

            style.fontSize = fs;

            if (r.width > 2f && r.height > 2f)
            {
                while (fs > floor)
                {
                    bool fits;
                    if (wrap)
                    {
                        fits = style.CalcHeight(content, Mathf.Max(1f, r.width)) <= r.height + 0.5f;
                    }
                    else
                    {
                        var size = style.CalcSize(content);
                        fits = size.x <= r.width - 1f && size.y <= r.height + 0.5f;
                    }

                    if (fits) break;
                    fs--;
                    style.fontSize = fs;
                }
            }

            GUI.Label(r, content, style);
            style.fontSize = saved;
        }

        /// <summary>
        /// Ред. 50: «Fit text» — текст занимает прямоугольник целиком. Кегль стартует от
        /// высоты блока и уменьшается, пока строка не влезет и по ширине, и по высоте.
        /// Подгонка только вниз (до 4 px), поэтому длинное число не вылезет за ячейку.
        /// </summary>
        private void DrawFitToRect(Rect r, string text, GUIStyle style)
        {
            if (style == null || string.IsNullOrEmpty(text) || r.width < 2f || r.height < 2f) return;

            int saved = style.fontSize;
            float pad = Mathf.Max(1f, Mathf.Min(r.width, r.height) * 0.06f);
            float maxW = Mathf.Max(1f, r.width - 2f * pad);
            float maxH = Mathf.Max(1f, r.height - 2f * pad);

            var content = new GUIContent(text);
            int fs = Mathf.Max(4, Mathf.RoundToInt(maxH * 1.15f));
            style.fontSize = fs;

            while (fs > 4)
            {
                var size = style.CalcSize(content);
                if (size.x <= maxW && size.y <= maxH) break;
                fs--;
                style.fontSize = fs;
            }

            GUI.Label(r, content, style);
            style.fontSize = saved;
        }

        private static string Clock(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{total / 60:00}:{total % 60:00}";
        }

        private void DrawProgress(Rect r)
        {
            int gold = _economy.Pool.Available(ResourceId.Gold);
            int target = Mathf.Max(1, _rules.winGoldTarget);
            float k = Mathf.Clamp01((float)gold / target);

            var back = Cfg != null ? Cfg.barBackgroundColor : new Color(0.15f, 0.16f, 0.2f, 0.9f);
            DrawPanel(r, Cfg != null ? Cfg.barBackground : null, back);

            var fill = new Rect(r.x, r.y, r.width * k, r.height);
            var fillColor = Cfg != null ? Cfg.barColor : new Color(0.95f, 0.78f, 0.25f, 1f);
            DrawSprite(fill, Cfg != null ? Cfg.barFill : null, Color.white, fillColor);

            string caption = _ecoConfig != null
                ? $"{gold} / {target}   •   налог через {_economy.TimeToUpkeep:0} с"
                : $"{gold} / {target}";

            // Ред. 51: статус победы (золото к цели) — заполнением по шкале.
            DrawFitToRect(r, caption, _center);
        }

        private void DrawResources(Rect row)
        {
            float cellW = ResCellW;
            int i = 0;

            foreach (ResourceId r in System.Enum.GetValues(typeof(ResourceId)))
            {
                var cell = new Rect(row.x + i * cellW, row.y, cellW, row.height);
                DrawResourceCell(cell, ResourceIcon(r), _economy.Pool.Available(r), AlarmFor(r));
                i++;
            }

            var pop = new Rect(row.x + i * cellW, row.y, cellW, row.height);
            DrawResourceCell(pop, Cfg != null ? Cfg.populationIcon : null, Population(), HungryCount() > 0);
            i++;

            var free = new Rect(row.x + i * cellW, row.y, cellW, row.height);
            DrawResourceCell(free, Cfg != null ? Cfg.freeResidentIcon : null, FreeResidents(), false);
            i++;

            var combat = new Rect(row.x + i * cellW, row.y, cellW, row.height);
            DrawResourceCell(combat, Cfg != null ? Cfg.warriorIcon : null, CombatUnits(), false);
        }

        /// <summary>Мигает ли иконка этого ресурса: предупреждение до наступления нехватки.</summary>
        private bool AlarmFor(ResourceId r)
        {
            if (r == ResourceId.Food) return _foodLow;
            if (r == ResourceId.Gold) return _goldLow;
            return false;
        }

        private int Population()
        {
            int total = 0;

            foreach (var u in _reg.AliveUnits())
            {
                if (u == null || u.IsEnemy) continue;
                total++;
            }

            return total;
        }

        /// <summary>Сколько своих юнитов сейчас голодает (hunger &gt; 0) — мигание ячейки населения.</summary>
        private int HungryCount()
        {
            int count = 0;

            foreach (var u in _reg.AliveUnits())
            {
                if (u == null || u.IsEnemy) continue;
                if (u.hunger > 0) count++;
            }

            return count;
        }

        /// <summary>Свободные жители: не бойцы, не мобилизованы, ни на какой работе.</summary>
        private int FreeResidents()
        {
            int count = 0;

            foreach (var u in _reg.AliveUnits())
            {
                if (u == null || u.IsEnemy || u.cfg == null) continue;
                if (u.IsCombat || u.mobilized) continue;
                if (u.state != UnitState.Free) continue;
                count++;
            }

            return count;
        }

        /// <summary>Войска: воины и дозорные — все не-вражеские юниты с признаком isCombat.</summary>
        private int CombatUnits()
        {
            int count = 0;

            foreach (var u in _reg.AliveUnits())
            {
                if (u == null || u.IsEnemy || u.cfg == null) continue;
                if (!u.IsCombat) continue;
                count++;
            }

            return count;
        }

        private void DrawResourceCell(Rect cell, Sprite icon, int value, bool alarm)
        {
            float side = Mathf.Min(ResSide, cell.height - 2f * ResGap);
            float top = cell.y + (cell.height - side) * 0.5f;

            var iconRect = new Rect(cell.x + ResGap, top, side, side);

            Color tint = Color.white;
            if (alarm)
            {
                // Мигание: красный раз в секунду, без резких скачков.
                float k = Mathf.PingPong(Time.unscaledTime * 2f, 1f);
                tint = Color.Lerp(Color.white, new Color(1f, 0.25f, 0.2f, 1f), k);
            }

            DrawSprite(iconRect, icon, tint, new Color(0.55f, 0.62f, 0.7f, 0.9f));

            var valueRect = new Rect(iconRect.xMax + ResGap, top, side, side);
            DrawPanel(valueRect,
                Cfg != null ? Cfg.iconBackground : null,
                Cfg != null ? Cfg.iconColor : new Color(0.16f, 0.18f, 0.22f, 0.95f));

            // Ред. 50: галочка «Fit text» (HudConfig.resourceFitText) — число занимает
            // ячейку целиком: кегль подбирается по её размеру. Выключена — прежний
            // режим: базовый кегль HUD с подгонкой вниз до minFontSize.
            if (Cfg != null && Cfg.resourceFitText)
                DrawFitToRect(valueRect, value.ToString(), _center);
            else
                DrawFittedLabel(valueRect, value.ToString(), _center, _center.fontSize, 7);
        }

        private void DrawWaveBanner()
        {
            if (_bannerTimer <= 0f || string.IsNullOrEmpty(_bannerText)) return;

            // Ред. 59: размер плашки и кегль — из HudConfig (0 — прежние значения).
            float w = Cfg != null && Cfg.waveBannerWidth > 0f
                ? Mathf.Min(Cfg.waveBannerWidth, Mathf.Max(1f, VW - 2f * MX))
                : Mathf.Min(VW * 0.4f, 420f);
            float h = Cfg != null && Cfg.waveBannerHeight > 0f ? Cfg.waveBannerHeight : StatusHeight * 1.6f;
            int fs = Cfg != null && Cfg.waveBannerFontSize > 0f
                ? Mathf.RoundToInt(Cfg.waveBannerFontSize) : _title.fontSize + 8;

            float y = MyTop + StatusLineHeight + MY;

            // Баннер тревоги стоит выше: предупреждения не должны перекрываться.
            if (_mobilization != null && _mobilization.AlarmActive)
                y += (Cfg != null && Cfg.alarmBannerHeight > 0f ? Cfg.alarmBannerHeight : StatusHeight * 1.6f) + MY;

            var rect = new Rect((VW - w) * 0.5f, y, w, h);

            Color fallback = Cfg != null ? Cfg.waveBannerColor : new Color(0.55f, 0.15f, 0.12f, 0.92f);
            DrawPanel(rect, Cfg != null ? Cfg.waveBannerSprite : null, fallback);
            DrawFittedLabel(rect, _bannerText, _title, fs, 8);
        }

        // ------------------------------------------------------------ тревога и мобилизация

        /// <summary>Кнопка приказа: слева под верхней линейкой, вне окна и меню.</summary>
        private Rect MobilizeRect
        {
            get
            {
                float fraction = Cfg != null ? Cfg.mobilizeWidthFraction : 0.17f;
                float height = Cfg != null ? Cfg.mobilizeHeight : Mathf.Max(30f, StatusHeight);

                return new Rect(MX, MyTop + StatusOffsetY,
                    Mathf.Clamp(VW * fraction, 112f, 240f), Mathf.Max(24f, height));
            }
        }

        private void UpdateMobilization()
        {
            if (_mobilization == null) return;
            if (_mobilization.MessageSerial == _mobMessageSerial) return;

            _mobMessageSerial = _mobilization.MessageSerial;

            // Автоотбой и гибель ополчения приходят из системы, а не от нажатия.
            if (!string.IsNullOrEmpty(_mobilization.LastMessage))
                Message(_mobilization.LastMessage);
        }

        private void DrawMobilizeButton()
        {
            if (_mobilization == null) return;

            var r = MobilizeRect;

            Color fallback;
            if (_mobilization.Active)
                fallback = Cfg != null ? Cfg.mobilizeActiveColor : new Color(0.55f, 0.12f, 0.10f, 0.95f);
            else if (_mobilization.Ready)
                fallback = Cfg != null ? Cfg.mobilizeReadyColor : new Color(0.55f, 0.42f, 0.12f, 0.95f);
            else
                fallback = Cfg != null ? Cfg.mobilizeCooldownColor : new Color(0.18f, 0.20f, 0.24f, 0.95f);

            DrawButtonSurface(r, Cfg != null ? Cfg.mobilizeButtonSprite : null,
                Cfg != null ? Cfg.mobilizeButtonPressedSprite : null, fallback);

            int mobFont = _center.fontSize + (_mobilization.Active ? 2 : 0);
            DrawFittedLabel(r, MobilizeLabel(), _center, mobFont, 8);

            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) ToggleMobilization();
        }

        private string MobilizeLabel()
        {
            if (_mobilization.Active) return "ОТБОЙ · " + _mobilization.MobilizedCount;

            float cd = _mobilization.CooldownLeft;
            if (cd > 0f) return "МОБИЛИЗАЦИЯ " + Mathf.CeilToInt(cd) + "с";

            return "МОБИЛИЗАЦИЯ";
        }

        /// <summary>
        /// Кнопка «Выход» (ред. 28): справа под панелью ресурсов, над меню строительства.
        /// Выход только по повторному нажатию в течение exitConfirmTime.
        /// </summary>
        private void DrawExitButton()
        {
            if (!ShowExitButton) return;

            var r = ExitButtonRect;
            if (r.width < 8f || r.height < 8f) return;

            bool confirm = Time.unscaledTime < _exitConfirmUntil;

            Color fallback = confirm
                ? (Cfg != null ? Cfg.exitConfirmColor : new Color(0.62f, 0.10f, 0.08f, 0.95f))
                : (Cfg != null ? Cfg.exitButtonColor : new Color(0.30f, 0.13f, 0.13f, 0.95f));

            DrawButtonSurface(r, Cfg != null ? Cfg.exitButtonSprite : null,
                Cfg != null ? Cfg.exitButtonPressedSprite : null, fallback);

            string label = confirm
                ? (Cfg != null && !string.IsNullOrEmpty(Cfg.exitConfirmLabel) ? Cfg.exitConfirmLabel : "ВЫЙТИ?")
                : (Cfg != null && !string.IsNullOrEmpty(Cfg.exitButtonLabel) ? Cfg.exitButtonLabel : "ВЫХОД");

            DrawFittedLabel(r, label, _center, _center.fontSize, 7);

            if (!GUI.Button(r, GUIContent.none, GUIStyle.none)) return;

            if (confirm)
            {
                QuitGame();
                return;
            }

            float wait = Cfg != null ? Mathf.Clamp(Cfg.exitConfirmTime, 0.5f, 10f) : 3f;
            _exitConfirmUntil = Time.unscaledTime + wait;
            Message("Нажмите «Выйти?» ещё раз, чтобы выйти из игры");
        }

        private static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void ToggleMobilization()
        {
            if (_mobilization.RequestToggle(out string msg) && !string.IsNullOrEmpty(msg))
                Message(msg);
        }

        private void DrawAlarmBanner()
        {
            if (_mobilization == null || !_mobilization.AlarmActive) return;

            // Ред. 59: размер плашки и кегль — из HudConfig (0 — прежние значения).
            float w = Cfg != null && Cfg.alarmBannerWidth > 0f
                ? Mathf.Min(Cfg.alarmBannerWidth, Mathf.Max(1f, VW - 2f * MX))
                : Mathf.Min(VW * 0.5f, 460f);
            float h = Cfg != null && Cfg.alarmBannerHeight > 0f ? Cfg.alarmBannerHeight : StatusHeight * 1.6f;
            int fs = Cfg != null && Cfg.alarmBannerFontSize > 0f
                ? Mathf.RoundToInt(Cfg.alarmBannerFontSize) : _title.fontSize + 6;

            var rect = new Rect((VW - w) * 0.5f, MyTop + StatusLineHeight + MY, w, h);

            // Пульсация: тревога бросается в глаза, но не мешает читать цифры.
            float pulse = 0.7f + 0.3f * Mathf.PingPong(Time.time * 1.6f, 1f);
            Color fallback = Cfg != null ? Cfg.alarmBannerColor : new Color(0.62f, 0.10f, 0.08f, 0.92f);
            fallback.a *= pulse;

            // Спрайт баннера тоже пульсирует прозрачностью, как цветовая подложка.
            Color spriteTint = new Color(1f, 1f, 1f, pulse);
            DrawSprite(rect, Cfg != null ? Cfg.alarmBannerSprite : null, spriteTint, fallback);

            string text;
            if (_mobilization.AlarmEnemyCount > 0)
            {
                string format = Cfg != null && !string.IsNullOrEmpty(Cfg.alarmAttackFormat)
                    ? Cfg.alarmAttackFormat
                    : "БАЗА АТАКОВАНА · врагов: {0}";
                text = FormatBanner(format, "БАЗА АТАКОВАНА · врагов: {0}", _mobilization.AlarmEnemyCount);
            }
            else
            {
                text = Cfg != null && !string.IsNullOrEmpty(Cfg.alarmWarningText)
                    ? Cfg.alarmWarningText
                    : "ТРЕВОГА · враг рядом";
            }

            DrawFittedLabel(rect, text, _title, fs, 8);
        }

        private void DrawBuildMenu()
        {
            if (_menu.Count == 0) return;

            var view = MenuRect;
            if (view.height < Icon * 0.5f) return;

            float gap = Mathf.Max(4f, MX * 0.6f);
            bool scroll = _menu.Count * (Icon + gap) > view.height;

            float side = scroll ? Mathf.Min(Icon, view.width - 16f) : Mathf.Min(Icon, view.width);
            var content = new Rect(0f, 0f, side, _menu.Count * (side + gap));
            var listRect = new Rect(view.x, view.y, side + 16f, view.height);

            // Ред. 30: список строений рисуется ПОД плашкой фона меню, а фон — поверх
            // (рамка обрезает края кнопок). DrawPanel не использует GUI.Button, поэтому
            // фон прозрачен для кликов: кнопки списка остаются кликабельными.
            if (scroll) HandleListDrag(listRect, content.height);

            if (scroll) _scroll = GUI.BeginScrollView(listRect, _scroll, content, false, true);
            else _scroll = Vector2.zero;

            for (int i = 0; i < _menu.Count; i++)
            {
                var c = _menu[i];
                var cell = new Rect(0f, i * (side + gap), side, side);

                bool active = _placementId == c.id;
                var bg = Cfg != null ? (active ? Cfg.iconBackgroundActive : Cfg.iconBackground) : null;
                var bgColor = active
                    ? (Cfg != null ? Cfg.iconColorActive : new Color(0.55f, 0.42f, 0.12f, 0.95f))
                    : (Cfg != null ? Cfg.iconColor : new Color(0.16f, 0.18f, 0.22f, 0.95f));

                DrawButtonSurface(cell, bg, Cfg != null ? Cfg.iconBackgroundPressed : null,
                    bgColor, IsPressedInList(cell, listRect, _scroll));

                var icon = BuildingIcon(c.id);
                if (icon != null) DrawSprite(cell, icon, Color.white, Color.white);
                else DrawFittedLabel(cell, ShortName(c.displayName), _center, _center.fontSize, 6);

                if (!GUI.Button(cell, GUIContent.none, GUIStyle.none)) continue;

                _placementId = active ? -1 : c.id;

                if (_placementId >= 0)
                {
                    _selected = null;
                    _selectedUnit = null;
                    _hasCell = false;
                    Message("Тапните клетку, чтобы поставить здание");
                }
                else
                {
                    Message("Постройка отменена");
                }
            }

            if (scroll) GUI.EndScrollView();

            DrawPanel(MenuPanelRect, BuildSprite, BuildColor);
        }

        /// <summary>
        /// Протяжка и колесо для списка зданий. IMGUI ScrollView сам так не умеет;
        /// колесо перехватывается здесь, чтобы не уходило в зум камеры.
        /// </summary>
        private void HandleListDrag(Rect listRect, float contentHeight)
        {
            var e = Event.current;

            if (e == null) return;

            if (e.type == EventType.ScrollWheel && listRect.Contains(e.mousePosition))
            {
                _scroll.y = Mathf.Clamp(_scroll.y + e.delta.y * (Icon * 0.25f),
                    0f, Mathf.Max(0f, contentHeight - listRect.height));
                e.Use();
                return;
            }

            if (e.type == EventType.MouseDown && listRect.Contains(e.mousePosition))
            {
                _listDragActive = true;
                _listDragged = false;
                _listDragStartY = e.mousePosition.y;
                return;
            }

            if (!_listDragActive) return;

            if (e.type == EventType.MouseDrag || e.type == EventType.MouseMove)
            {
                if (!_listDragged && Mathf.Abs(e.mousePosition.y - _listDragStartY) > 6f)
                    _listDragged = true;

                if (!_listDragged) return;

                _scroll.y = Mathf.Clamp(_scroll.y - e.delta.y, 0f, Mathf.Max(0f, contentHeight - listRect.height));
                e.Use();
                return;
            }

            if (e.type != EventType.MouseUp) return;

            _listDragActive = false;

            if (!_listDragged) return;

            _listDragged = false;
            e.Use(); // иначе отпускание пальца «нажмёт» здание под ним
        }

        // ------------------------------------------------------------ единственное окно

        private void RefreshPopup()
        {
            BuildPopup(out var title, out var body, out var highlight, out var action, out int lines);

            _popupTitle = title;
            _popupBody = body;
            _popupHighlight = highlight;
            _popupAction = action;

            if (string.IsNullOrEmpty(title)) { _popupRect = new Rect(0f, 0f, 0f, 0f); return; }

            float lineH = InfoLineH;
            float maxH = VH * (Cfg != null ? Cfg.popupMaxHeightFraction : 0.5f);
            bool demolish = CanDemolishSelected();
            bool attention = CanAttentionSelected();
            float footer = action != PopupAction.None || demolish || attention
                ? InfoButtonH + 2f * InfoButtonPad : InfoPad;
            float highlightH = string.IsNullOrEmpty(highlight) ? 0f : InfoHighlightH + InfoPad * 0.25f;
            float h = Mathf.Min(maxH, InfoPad + InfoTitleH + highlightH + lines * lineH + footer);

            _popupRect = new Rect(MX, VH - h - MY, PopupWidth, Mathf.Max(InfoTitleH + InfoPad * 2f, h));
        }

        private void DrawPopup()
        {
            var rect = _popupRect;
            if (rect.width <= 0f) return;

            DrawPanel(rect, InfoSprite, InfoColor);

            float pad = InfoPad;
            float titleH = InfoTitleH;
            var titleRect = new Rect(rect.x + pad * 0.5f, rect.y + pad * 0.3f,
                rect.width - pad, titleH);

            DrawPanel(titleRect, Cfg != null ? Cfg.infoTitleBackground : null, TitleColor);

            DrawFittedLabel(titleRect, _popupTitle, _title, InfoTitleFont, 8);

            float bodyTop = titleRect.yMax + pad * 0.5f;

            // Ред. 29: ключевая строка инфо-панели — стоимость постройки или статус здания —
            // выводится отдельной подсвеченной плашкой.
            if (!string.IsNullOrEmpty(_popupHighlight))
            {
                float hlH = InfoHighlightH;
                var hlRect = new Rect(titleRect.x, bodyTop, titleRect.width, hlH);
                bool isStatus = _popupHighlight.StartsWith("Статус");
                Color hlColor = isStatus
                    ? (Cfg != null ? Cfg.popupStatusColor : new Color(0.14f, 0.25f, 0.36f, 0.95f))
                    : (Cfg != null ? Cfg.popupCostColor : new Color(0.36f, 0.29f, 0.12f, 0.95f));

                DrawPanel(hlRect, Cfg != null ? Cfg.popupHighlightBackground : null, hlColor);
                DrawFittedLabel(hlRect, _popupHighlight, _title, InfoTitleFont, 7);
                bodyTop = hlRect.yMax + pad * 0.35f;
            }
            bool hasButtons = _popupAction != PopupAction.None || CanDemolishSelected() || CanAttentionSelected();
            float bodyBottom = hasButtons
                ? rect.yMax - InfoButtonPad - InfoButtonH - InfoButtonPad
                : rect.yMax - pad;
            float maxW = Mathf.Max(0f, rect.width - 2f * pad);
            float maxH = Mathf.Max(0f, bodyBottom - bodyTop);

            float textW = Mathf.Clamp(maxW * (Cfg != null ? Cfg.infoTextWidth : 1f), 20f, maxW);
            float textH = Mathf.Clamp(maxH * (Cfg != null ? Cfg.infoTextHeight : 1f), 8f, maxH);

            var bodyRect = new Rect(rect.x + pad, bodyTop, textW, textH);

            DrawFittedLabel(bodyRect, _popupBody, _label, InfoFontSize, Mathf.Min(InfoMinFont, 7), true);

            if (!hasButtons) return;

            DrawPopupButtons(rect, _popupAction);
        }

        private void DrawPopupButtons(Rect rect, PopupAction action)
        {
            float h = InfoButtonH;
            float pad = InfoButtonPad;
            float y = rect.yMax - h - pad;

            bool demolish = CanDemolishSelected();
            bool attention = CanAttentionSelected();

            int count = (attention ? 1 : 0) + (action != PopupAction.None ? 1 : 0) + (demolish ? 1 : 0);
            if (count == 0) return;

            float width = rect.width - 2f * pad;
            float gap = pad;
            float each = Mathf.Max(28f, (width - gap * (count - 1)) / count);
            float x = rect.x + pad;

            if (attention)
            {
                var r = new Rect(x, y, each, h);
                if (DrawAttentionButton(r)) ToggleAttentionFlag();
                x += each + gap;
            }

            if (action != PopupAction.None)
            {
                var r = new Rect(x, y, each, h);
                if (DrawPopupButton(r, action)) RunAction(action);
                x += each + gap;
            }

            if (demolish)
            {
                var r = new Rect(x, y, each, h);
                if (DrawDemolishButton(r)) DemolishSelected();
            }
        }

        /// <summary>Кнопка «Внимание» есть в окне любой клетки (ред. 28).</summary>
        private bool CanAttentionSelected()
        {
            if (_reg == null || _reg.map == null) return false;
            if (_placementId >= 0 || !_hasCell) return false;
            return _reg.map.InBounds(_selectedCell.x, _selectedCell.y);
        }

        private bool DrawAttentionButton(Rect r)
        {
            bool active = _reg != null && _reg.AttentionFlagAt(_selectedCell) != null;
            Color color = active
                ? (Cfg != null ? Cfg.iconColorActive : new Color(0.62f, 0.48f, 0.12f, 0.95f))
                : (Cfg != null ? Cfg.buttonBackground != null ? Color.white : new Color(0.36f, 0.30f, 0.14f, 0.95f)
                    : new Color(0.36f, 0.30f, 0.14f, 0.95f));

            DrawButtonSurface(r, Cfg != null ? Cfg.buttonBackground : null,
                Cfg != null ? Cfg.buttonPressedBackground : null, color);

            DrawFittedLabel(r, active ? "Снять внимание" : "Внимание", _center, InfoFontSize, 6);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private void ToggleAttentionFlag()
        {
            if (_reg == null || _reg.map == null) return;
            if (!_reg.map.InBounds(_selectedCell.x, _selectedCell.y)) return;

            if (_reg.AttentionFlagAt(_selectedCell) != null)
            {
                _reg.RemoveAttentionFlagAt(_selectedCell);
                Message("Флаг внимания снят");
                return;
            }

            _reg.AddAttentionFlag(_selectedCell);

            // Ред. 36: флаг «Внимание» поставлен — звук в клетке флага.
            if (Sound != null) Sound.PlayAttentionOrder(_selectedCell);

            Message("Флаг внимания поставлен: свободный житель проверит клетку");
        }

        /// <summary>Ратушу сносить нельзя: это условие поражения.</summary>
        private bool CanDemolishSelected()
        {
            // Ред. 49: «Разрушить» — только на странице здания, иначе кнопка висела бы
            // и на карточке юнита, и на карточке биома.
            return _buildingPage && _selected != null && _selected.IsAlive
                   && _selected.cfg != null && !_selected.cfg.isTownHall;
        }

        private bool DrawDemolishButton(Rect r)
        {
            bool confirm = _selected != null
                           && _demolishConfirmId == _selected.id
                           && Time.time < _demolishConfirmUntil;

            Color confirmColor = Cfg != null ? Cfg.demolishConfirmColor : new Color(0.62f, 0.10f, 0.08f, 0.95f);
            Color idleColor = Cfg != null ? Cfg.demolishColor : new Color(0.30f, 0.13f, 0.13f, 0.95f);

            DrawButtonSurface(r, Cfg != null ? Cfg.demolishButtonSprite : null,
                Cfg != null ? Cfg.demolishButtonPressedSprite : null, confirm ? confirmColor : idleColor);

            DrawFittedLabel(r, confirm ? "Точно?" : "Разрушить", _center, InfoFontSize, 7);

            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private void DemolishSelected()
        {
            if (_buildings == null) { Message("Система зданий не готова"); return; }
            if (_selected == null) return;
            if (!CanDemolishSelected()) { Message("Ратушу разрушить нельзя"); return; }

            // Снос необратим: первый тап — предупреждение, второй в течение 3 с — снос.
            if (_demolishConfirmId != _selected.id || Time.time >= _demolishConfirmUntil)
            {
                _demolishConfirmId = _selected.id;
                _demolishConfirmUntil = Time.time + 3f;
                Message("Повторное нажатие «Точно?» разрушит здание");
                return;
            }

            int id = _selected.id;
            _demolishConfirmId = -1;

            var refund = new List<ResourceAmount>();

            if (!_buildings.Demolish(id, out var reason, refund))
            {
                Message(reason);
                return;
            }

            _selected = null;

            string list = "";
            for (int i = 0; i < refund.Count; i++)
            {
                if (refund[i].amount <= 0) continue;
                if (list.Length > 0) list += ", ";
                list += ResourceName(refund[i].resource) + " " + refund[i].amount;
            }

            Message(list.Length > 0 ? "Здание разрушено. В казну: " + list : "Здание разрушено");
        }

        private bool DrawPopupButton(Rect r, PopupAction action)
        {
            DrawButtonSurface(r, Cfg != null ? Cfg.buttonBackground : null,
                Cfg != null ? Cfg.buttonPressedBackground : null,
                new Color(0.22f, 0.25f, 0.31f, 0.95f));
            DrawFittedLabel(r, ActionLabel(action), _center, InfoFontSize, 7);

            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private string ActionLabel(PopupAction a)
        {
            switch (a)
            {
                case PopupAction.StartBuilding:
                    return _selected != null && _selected.IsTower && _selected.workerId < 0
                        ? "Посадить дозорного"
                        : "Запустить";
                case PopupAction.StopBuilding:
                    return _selected != null && _selected.IsTower
                        ? "Снять дозорного"
                        : "Остановить";
                case PopupAction.RepairBuilding: return "Ремонт";
                case PopupAction.Patrol: return _patrolMode ? "Отменить патруль" : "Патрулировать";
                case PopupAction.Attention: return "Внимание";
                case PopupAction.CancelPlacement: return "Отмена";
                default: return "";
            }
        }

        private void RunAction(PopupAction action)
        {
            switch (action)
            {
                case PopupAction.StartBuilding:
                    if (_buildings == null) { Message("Система зданий не готова"); break; }
                    if (_selected == null) break;

                    if (_buildings.TryStart(_selected.id, out var startReason)) Message("Здание запущено");
                    else Message(startReason);
                    break;

                case PopupAction.StopBuilding:
                    if (_buildings == null) { Message("Система зданий не готова"); break; }
                    if (_selected == null) break;

                    if (_buildings.TryStop(_selected.id, out var stopReason)) Message("Работа остановлена");
                    else Message(stopReason);
                    break;

                case PopupAction.RepairBuilding:
                    if (_buildings == null) { Message("Система зданий не готова"); break; }
                    if (_selected == null) break;

                    if (_buildings.TryRepair(_selected.id, out var repairReason)) Message("Ремонт начат");
                    else Message(repairReason);
                    break;

                case PopupAction.Patrol:
                    SetPatrolMode(!_patrolMode);
                    break;

                case PopupAction.Attention:
                    ToggleAttentionFlag();
                    break;

                case PopupAction.CancelPlacement:
                    SetPlacement(-1);
                    Message("Постройка отменена");
                    break;
            }
        }

        /// <summary>Какое действие доступно для выделенного здания (GDD §8.2, §13.4).</summary>
        private PopupAction ActionForBuilding(RuntimeBuilding b)
        {
            if (b == null || !b.IsAlive) return PopupAction.None;

            // Башня без дозорного: либо ремонт, либо посадить.
            if (b.cfg.attackRequiresWorker)
            {
                if (b.workerId >= 0) return PopupAction.StopBuilding;
                return b.hp < b.maxHp ? PopupAction.RepairBuilding : PopupAction.StartBuilding;
            }

            if (b.IsWall) return PopupAction.None;

            if (b.hp < b.maxHp)
                return b.workerId >= 0 ? PopupAction.StopBuilding : PopupAction.RepairBuilding;

            // Непроизводящее здание (ратуша, склад, склад камней): «Запустить» ему нечего —
            // кнопка только сыпала сообщением «Здание без производства» (правка 26c).
            if (b.cfg.productionMode == ProductionMode.None) return PopupAction.None;

            return b.state == BuildingState.InProgress ? PopupAction.StopBuilding : PopupAction.StartBuilding;
        }

        private void BuildPopup(out string title, out string body, out string highlight,
            out PopupAction action, out int lines)
        {
            _sb.Clear();
            title = null;
            highlight = null;
            action = PopupAction.None;
            _buildingPage = false;

            if (_placementId >= 0)
            {
                var cfg = FindConfig(_placementId);

                if (cfg == null)
                {
                    title = "Постройка";
                    _sb.AppendLine("Конфиг не найден");
                    action = PopupAction.CancelPlacement;
                }
                else
                {
                    title = cfg.displayName;
                    // Название выделено полосой заголовка, стоимость — отдельной плашкой (ред. 29).
                    highlight = $"Стоимость: {CostString(cfg)}";
                    _sb.AppendLine($"Прочность: {cfg.maxHp}   Категория: {CategoryLabel(cfg.category)}");

                    if (cfg.hasProducedUnit || cfg.productionMode == ProductionMode.Timer)
                        _sb.AppendLine($"Цикл: {cfg.productionTime:0.#} с   Склад: {cfg.maxStock}");
                    else if (cfg.hasProducedResource)
                        _sb.AppendLine($"Склад: {cfg.maxStock}");

                    if (cfg.hasGatherResource)
                        _sb.AppendLine($"Добывает: {ResourceName(cfg.gatherResource)} в радиусе {cfg.maxResourceRange}");

                    if (cfg.attackDamage > 0)
                        _sb.AppendLine($"Урон: {cfg.attackDamage}   Дальность: {cfg.attackRange:0.#}");

                    _sb.Append("Тап по клетке — поставить. Тап по иконке — отмена.");
                    action = PopupAction.CancelPlacement;
                }
            }
            else if (_hasCell && _reg.map != null && _reg.map.InBounds(_selectedCell.x, _selectedCell.y))
            {
                var tile = _reg.map.Get(_selectedCell);
                var biome = _reg.map.biomeDefs != null && tile.biome >= 0 && tile.biome < _reg.map.biomeDefs.Length
                    ? _reg.map.biomeDefs[tile.biome]
                    : null;

                var b = _reg.BuildingAt(_selectedCell);
                if (b != null && !b.IsAlive) b = null;
                _selected = b;

                // Выделение юнита не привязано к клетке: пока игрок выбирает область
                // патруля, боец успевает уйти с тайла. Раньше из-за этого гасла кнопка
                // «Патрулировать» и приказ было не отдать.
                var u = _selectedUnit;
                if (u != null && u.IsDead) u = null;
                _selectedUnit = u;

                // Ред. 49: карточка клетки показывает одно — юнит, здание или биом.
                // Только юнит — одна карточка юнита; только здание — одна карточка
                // здания; пустая клетка — биом. Циклический листаж (юнит → здание → биом)
                // включается только когда на клетке стоят оба (ТЗ ред. 49).
                bool both = u != null && b != null;
                int page = both ? ((_popupPage % 3) + 3) % 3 : 0;

                if (both)
                {
                    if (page == 0)
                    {
                        BuildUnitCard(u, out title, out highlight);
                        if (!u.IsEnemy && u.cfg != null && u.cfg.isCombat) action = PopupAction.Patrol;
                    }
                    else if (page == 1)
                    {
                        BuildBuildingCard(b, out title, out highlight);
                        action = ActionForBuilding(b);
                        _buildingPage = true;
                    }
                    else
                    {
                        BuildBiomeCard(tile, biome, _selectedCell, out title);
                    }
                }
                else if (u != null)
                {
                    BuildUnitCard(u, out title, out highlight);
                    if (!u.IsEnemy && u.cfg != null && u.cfg.isCombat) action = PopupAction.Patrol;
                }
                else if (b != null)
                {
                    BuildBuildingCard(b, out title, out highlight);
                    action = ActionForBuilding(b);
                    _buildingPage = true;
                }
                else
                {
                    BuildBiomeCard(tile, biome, _selectedCell, out title);
                }
            }
            else
            {
                _hasCell = false;
                lines = 0;
                body = "";
                return;
            }

            body = _sb.ToString();
            lines = Mathf.Max(1, CountLines(body));
        }

        /// <summary>
        /// Ред. 49: карточка юнита — только он сам: имя, состояние, прочность, груз.
        /// Без клетки, биома и здания: они на своих страницах.
        /// </summary>
        private void BuildUnitCard(RuntimeUnit u, out string title, out string highlight)
        {
            title = UnitTitle(u);
            highlight = $"Состояние: {UnitStateLabel(u.state)}";

            _sb.AppendLine(u.cfg != null
                ? $"Прочность: {u.hp}/{u.cfg.maxHp}"
                : $"Прочность: {u.hp}");

            if (u.cowCarrying) _sb.AppendLine("Несёт: корову");
            else if (u.carrying) _sb.AppendLine($"Несёт: {ResourceName(u.carriedResource)} × {u.carriedAmount}");
        }

        /// <summary>Ред. 49: карточка здания — только оно: имя, статус (по-русски), прочность, склад.</summary>
        private void BuildBuildingCard(RuntimeBuilding b, out string title, out string highlight)
        {
            title = b.cfg.displayName;
            highlight = $"Статус: {BuildingStateLabel(b.state)}";

            _sb.AppendLine($"Прочность: {b.hp}/{b.maxHp}");

            if (b.cfg.hasWorkerProfession)
                _sb.AppendLine(b.workerId >= 0 ? "Работник: есть" : "Работник: нет");

            // У склада (productionMode None) ресурс лежит в gatheredBuffer, а не в
            // productStock: иначе «Склад камней» показывал бы вечный ноль.
            if (b.cfg.hasProducedResource && b.cfg.productionMode == ProductionMode.None)
                _sb.AppendLine($"Хранится: {b.gatheredBuffer}/{b.cfg.maxStock}");
            else if (b.cfg.hasProducedResource)
                _sb.AppendLine($"Накоплено: {b.productStock}/{b.cfg.maxStock}");
        }

        /// <summary>Ред. 49: карточка клетки — биом, запас ресурса и дорога.</summary>
        private void BuildBiomeCard(TileState tile, BiomeDef biome, GridPos cell, out string title)
        {
            title = biome != null ? biome.name : $"Клетка {cell.x}, {cell.y}";

            _sb.AppendLine($"Клетка: {cell.x}, {cell.y}");

            var res = biome != null ? biome.resource : null;
            if (res.HasValue && tile.stock > 0 && !tile.depleted)
                _sb.AppendLine($"Ресурс: {ResourceName(res.Value)} × {tile.stock}");
            else
                _sb.AppendLine("Ресурс: нет");

            _sb.AppendLine(tile.hasRoad ? "Дорога: есть" : "Дорога: нет");
        }

        /// <summary>Ред. 49: имя юнита по-русски: враг — «Враг», остальные — по профессии.</summary>
        private static string UnitTitle(RuntimeUnit u)
        {
            if (u.IsEnemy) return "Враг";
            return ProfessionLabel(u.profession);
        }

        private static string ProfessionLabel(ProfessionId p)
        {
            switch (p)
            {
                case ProfessionId.Warrior: return "Воин";
                case ProfessionId.Watchman: return "Дозорный";
                case ProfessionId.Archer: return "Лучник";
                default: return "Житель";
            }
        }

        /// <summary>Ред. 49: состояние юнита по-русски (в карточке не должно быть «Fighting»).</summary>
        private static string UnitStateLabel(UnitState state)
        {
            switch (state)
            {
                case UnitState.Assigned: return "Назначен";
                case UnitState.Working: return "Работает";
                case UnitState.Hauling: return "Несёт груз";
                case UnitState.Repairing: return "Ремонтирует";
                case UnitState.Fighting: return "В бою";
                case UnitState.Patrolling: return "Патруль";
                case UnitState.Dead: return "Мёртв";
                default: return "Свободен";
            }
        }

        private static string BuildingStateLabel(BuildingState state)
        {
            switch (state)
            {
                case BuildingState.InProgress: return "В работе";
                case BuildingState.Damaged: return "Повреждено";
                case BuildingState.Destroyed: return "Разрушено";
                default: return "Ожидание";
            }
        }

        /// <summary>Ред. 49: категория здания по-русски — в карточке постройки не должно быть «Military».</summary>
        private static string CategoryLabel(BuildingCategory category)
        {
            switch (category)
            {
                case BuildingCategory.Housing: return "Жильё";
                case BuildingCategory.Military: return "Военное";
                case BuildingCategory.Defense: return "Защита";
                case BuildingCategory.Storage: return "Склад";
                case BuildingCategory.Utility: return "Прочее";
                default: return "Производство";
            }
        }

        private RuntimeUnit UnitOnTile(GridPos cell)
        {
            var tile = _reg.map.Get(cell);
            if (tile.unitId < 0) return null;

            return _reg.units.TryGetValue(tile.unitId, out var u) ? u : null;
        }

        private static int CountLines(string s)
        {
            int n = 1;
            for (int i = 0; i < s.Length; i++) if (s[i] == '\n') n++;
            return n;
        }

        /// <summary>
        /// Панель сообщений/событий (ред. 29): растягивается по ширине между кнопкой
        /// «Мобилизация» слева и меню строительства справа.
        /// Ред. 59: если показана кнопка «Выход», строка состояния вписывается в промежуток
        /// между «Мобилизацией» и «Выходом», а не тянется до меню строительства.
        /// </summary>
        private Rect MessageRect
        {
            get
            {
                float left = MX;
                if (_mobilization != null) left = Mathf.Max(left, MobilizeRect.xMax + MX);
                float right = MenuPanelRect.x - MX;
                if (ShowExitButton)
                {
                    var exit = ExitButtonRect;
                    if (exit.width > 8f) right = Mathf.Min(right, exit.x - MX);
                }
                float w = right - left;
                // Ред. 60: высота строки состояния равна высоте кнопки «Выход».
                float h = StatusLineHeight;
                if (w < 60f) return new Rect(MX, MyTop + StatusOffsetY, Mathf.Max(0f, VW - 2f * MX), h);
                return new Rect(left, MyTop + StatusOffsetY, w, h);
            }
        }

        private void DrawMessage()
        {
            if (_messageTimer <= 0f || string.IsNullOrEmpty(_lastMessage)) return;

            var rect = MessageRect;

            DrawPanel(rect, StatusSprite, StatusColor);
            // Ред. 52: панель подсказки (сообщения) — текст заполнением по высоте панели.
            DrawFitToRect(new Rect(rect.x + StatusPad, rect.y, rect.width - 2f * StatusPad, rect.height),
                _lastMessage, _status);
        }

        private void DrawGameOver()
        {
            float w = Mathf.Min(460f, VW - 2f * MX);
            float x = (VW - w) * 0.5f;
            float y = VH * 0.5f - 70f;

            DrawPanel(new Rect(x, y, w, 150f), InfoSprite, InfoColor);
            DrawFittedLabel(new Rect(x + 20f, y + 20f, w - 40f, 80f), _gameOverText, _label, _label.fontSize, 8, true);

            var btn = new Rect(x + (w - 160f) * 0.5f, y + 108f, 160f, 34f);
            DrawButtonSurface(btn, Cfg != null ? Cfg.buttonBackground : null,
                Cfg != null ? Cfg.buttonPressedBackground : null,
                new Color(0.22f, 0.25f, 0.31f, 0.95f));
            DrawFittedLabel(btn, "Новая партия", _center, _center.fontSize, 7);

            if (!GUI.Button(btn, GUIContent.none, GUIStyle.none)) return;

            RunContext.Seed = RunContext.RollNewSeed();
            UnityEngine.SceneManagement.SceneManager.LoadScene(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }

        // ------------------------------------------------------------ рисование спрайтов

        private static readonly Color PanelFallback = new Color(0.09f, 0.10f, 0.13f, 0.92f);

        private Sprite PanelSprite(Sprite specific)
        {
            if (specific != null) return specific;
            return Cfg != null ? Cfg.panelBackground : null;
        }

        private Sprite TopBarSprite => PanelSprite(Cfg != null ? Cfg.topBarBackground : null);
        private Sprite InfoSprite => PanelSprite(Cfg != null ? Cfg.infoPanelBackground : null);
        private Sprite BuildSprite => PanelSprite(Cfg != null ? Cfg.buildPanelBackground : null);
        private Color TopBarColor => Cfg != null ? Cfg.topBarColor : PanelFallback;
        private Color InfoColor => Cfg != null ? Cfg.infoPanelColor : PanelFallback;
        private Color BuildColor => Cfg != null ? Cfg.buildPanelColor : PanelFallback;
        private Color TitleColor => Cfg != null ? Cfg.infoTitleColor : new Color(0.16f, 0.18f, 0.22f, 0.95f);
        private Sprite StatusSprite => PanelSprite(Cfg != null ? Cfg.statusPanelBackground : null);
        private Color StatusColor => Cfg != null ? Cfg.statusPanelColor : PanelFallback;

        private void DrawPanel(Rect r, Sprite sprite, Color fallback)
        {
            DrawSprite(r, sprite, Color.white, fallback);
        }

        /// <summary>
        /// Кнопка HUD: спокойное состояние — как раньше, нажатое — отдельный спрайт
        /// или затемнение текущего цвета. Нажатие читается из IMGUI-события до того,
        /// как GUI.Button его заберёт, поэтому обработка клика не меняется.
        /// </summary>
        private void DrawButtonSurface(Rect r, Sprite idle, Sprite pressed, Color idleColor)
        {
            DrawButtonSurface(r, idle, pressed, idleColor, IsPressed(r));
        }

        private void DrawButtonSurface(Rect r, Sprite idle, Sprite pressed, Color idleColor, bool down)
        {
            if (!down)
            {
                DrawPanel(r, idle, idleColor);
                return;
            }

            if (pressed != null)
            {
                DrawSprite(r, pressed, Color.white, idleColor);
                return;
            }

            float k = Mathf.Clamp01(Cfg != null ? Cfg.pressedDarken : 0.82f);

            if (idle != null) DrawSprite(r, idle, new Color(k, k, k, 1f), idleColor);
            else DrawPanel(r, null, new Color(idleColor.r * k, idleColor.g * k, idleColor.b * k, idleColor.a));
        }

        /// <summary>
        /// Нажатие запоминаем по кадру: MouseDown и Repaint приходят в одном кадре,
        /// но разными событиями, поэтому одного Event.current.type недостаточно.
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
        /// То же для иконок внутри ScrollView: содержимое списка сдвинуто на величину
        /// прокрутки, поэтому точка нажатия пересчитывается в координаты содержимого.
        /// </summary>
        private bool IsPressedInList(Rect cell, Rect viewport, Vector2 scroll)
        {
            var e = Event.current;
            if (e == null) return false;

            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag)
                && viewport.Contains(e.mousePosition)
                && cell.Contains(ToContent(e.mousePosition, viewport, scroll)))
            {
                _pressFrame = Time.frameCount;
                _pressPos = e.mousePosition;
                return true;
            }

            return _pressFrame == Time.frameCount
                   && viewport.Contains(_pressPos)
                   && cell.Contains(ToContent(_pressPos, viewport, scroll));
        }

        private static Vector2 ToContent(Vector2 point, Rect viewport, Vector2 scroll)
        {
            return new Vector2(point.x - viewport.x + scroll.x, point.y - viewport.y + scroll.y);
        }

        private static void DrawSprite(Rect r, Sprite sprite, Color tint, Color fallback)
        {
            var tex = sprite != null ? sprite.texture : null;
            var saved = GUI.color;

            if (tex == null)
            {
                GUI.color = fallback;
                GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true);
                GUI.color = saved;
                return;
            }

            var tr = sprite.textureRect;
            var uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);

            GUI.color = tint;
            GUI.DrawTextureWithTexCoords(r, tex, uv, true);
            GUI.color = saved;
        }

        private Sprite ResourceIcon(ResourceId r)
        {
            if (Cfg == null || Cfg.resourceIcons == null) return null;

            int i = (int)r;
            return i >= 0 && i < Cfg.resourceIcons.Length ? Cfg.resourceIcons[i] : null;
        }

        private Sprite BuildingIcon(int id)
        {
            if (Cfg == null || Cfg.buildingIcons == null) return null;
            return id >= 0 && id < Cfg.buildingIcons.Length ? Cfg.buildingIcons[id] : null;
        }

        private BuildingConfig FindConfig(int id)
        {
            for (int i = 0; i < _menu.Count; i++)
                if (_menu[i].id == id) return _menu[i];

            return null;
        }

        private static BuildingConfig FindInCatalog(List<BuildingConfig> catalog, int id)
        {
            for (int i = 0; i < catalog.Count; i++)
                if (catalog[i] != null && catalog[i].id == id) return catalog[i];

            return null;
        }

        private static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            return name.Length <= 2 ? name : name.Substring(0, 2);
        }

        private static string ResourceName(ResourceId r)
        {
            switch (r)
            {
                case ResourceId.Stone: return "Камень";
                case ResourceId.Wood: return "Дерево";
                case ResourceId.Food: return "Пища";
                default: return "Золото";
            }
        }

        private static string CostString(BuildingConfig c)
        {
            if (c.buildCost == null || c.buildCost.Count == 0) return "бесплатно";

            var sb = new StringBuilder();

            foreach (var x in c.buildCost)
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(x.amount).Append(' ').Append(ResourceName(x.resource));
            }

            return sb.ToString();
        }
    }
}
