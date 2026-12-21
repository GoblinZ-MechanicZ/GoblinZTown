using Game.Config;
using UnityEngine;

namespace Game.UI
{
    /// <summary>
    /// Канвас-плашка «поверните телефон». Показывается на первом плане, пока экран
    /// портретный (высота больше ширины), и сам гаснет, когда телефон повернули в ландшафт.
    /// Рисуется на IMGUI, как GameHud и MainMenuController: сборка Game.UI не ссылается на
    /// UnityEngine.UI, поэтому Canvas/Image недоступны без правки asmdef. Работает одинаково
    /// в APK и в WebGL: объект создаётся сам при старте и живёт между сценами
    /// (DontDestroyOnLoad), спрайт берётся из ассета Resources/PortraitOverlayConfig.
    /// </summary>
    public sealed class PortraitOverlayCanvas : MonoBehaviour
    {
        /// <summary>Имя ассета в папке Resources: Resources/PortraitOverlayConfig.</summary>
        public const string ResourceName = "PortraitOverlayConfig";

        private static PortraitOverlayCanvas _instance;
        private static readonly Color DefaultBackground = new Color(0.08f, 0.09f, 0.11f, 1f);

        public PortraitOverlayConfig config;

        private GUIStyle _hintStyle;

        /// <summary>Портретный экран: высота больше ширины. Признак одинаков для APK, WebGL и редактора.</summary>
        public static bool IsPortrait => Screen.height > Screen.width;

        /// <summary>Плашка сейчас видна на экране.</summary>
        public bool Visible => IsPortrait;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_instance != null) return;

            var go = new GameObject("PortraitOverlayCanvas");
            DontDestroyOnLoad(go);

            _instance = go.AddComponent<PortraitOverlayCanvas>();
            _instance.config = LoadConfig();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        /// <summary>
        /// Ассет из Resources (обязательно для билда). В редакторе, если в Resources его нет,
        /// ищем любой PortraitOverlayConfig проекта — так плашку видно и до переноса ассета.
        /// </summary>
        private static PortraitOverlayConfig LoadConfig()
        {
            var cfg = Resources.Load<PortraitOverlayConfig>(ResourceName);
            if (cfg != null) return cfg;

#if UNITY_EDITOR
            string[] guids = UnityEditor.AssetDatabase.FindAssets("t:PortraitOverlayConfig");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;

                cfg = UnityEditor.AssetDatabase.LoadAssetAtPath<PortraitOverlayConfig>(path);
                if (cfg != null) return cfg;
            }
#endif
            return null;
        }

        private void OnGUI()
        {
            if (!IsPortrait) return;

            // Меньшее значение GUI.depth — рисовать поверх остальных OnGUI (HUD и меню).
            GUI.depth = -10000;

            float w = Screen.width;
            float h = Screen.height;

            DrawBackground(w, h);

            Sprite sprite = config != null ? config.sprite : null;
            if (sprite != null) DrawSprite(w, h, sprite);
            else DrawHint(w, h);

            // Плашка первая на экране: нажатие по ней не должно попадать в HUD и меню.
            GUI.Button(new Rect(0f, 0f, w, h), GUIContent.none, GUIStyle.none);
        }

        private void DrawBackground(float w, float h)
        {
            Color color = config != null ? config.backgroundColor : DefaultBackground;
            if (color.a <= 0f) return;

            var saved = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = saved;
        }

        private void DrawSprite(float w, float h, Sprite sprite)
        {
            float aspect = SpriteAspect(sprite);
            float sw, sh;

            if (config == null || config.coverScreen)
            {
                // Заполнить экран: ширина по экрану, высота по ней; не хватило высоты — от высоты.
                sw = w;
                sh = w / aspect;
                if (sh < h) { sh = h; sw = h * aspect; }
            }
            else
            {
                float margin = Mathf.Clamp01(config.marginFraction) * Mathf.Min(w, h);
                sw = w - 2f * margin;
                sh = sw / aspect;
                if (sh > h - 2f * margin) { sh = h - 2f * margin; sw = sh * aspect; }
            }

            DrawSpriteRect(new Rect((w - sw) * 0.5f, (h - sh) * 0.5f, sw, sh), sprite, Color.white);
        }

        private void DrawHint(float w, float h)
        {
            string text = config != null ? config.hintText : "";
            if (string.IsNullOrEmpty(text)) return;

            EnsureStyles();

            var area = new Rect(w * 0.08f, h * 0.35f, w * 0.84f, h * 0.3f);
            GUI.Label(area, text, _hintStyle);
        }

        private void EnsureStyles()
        {
            if (_hintStyle == null)
            {
                _hintStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = true
                };
            }

            _hintStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(Mathf.Min(Screen.width, Screen.height) * 0.055f));
            _hintStyle.normal.textColor = new Color(0.90f, 0.91f, 0.93f, 1f);
        }

        private static float SpriteAspect(Sprite sprite)
        {
            if (sprite == null) return 1f;

            var tr = sprite.textureRect;
            if (tr.height <= 0f || tr.width <= 0f) return 1f;

            return tr.width / tr.height;
        }

        private static void DrawSpriteRect(Rect r, Sprite sprite, Color tint)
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
    }
}
