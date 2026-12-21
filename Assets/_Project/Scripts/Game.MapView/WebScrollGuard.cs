using System.Runtime.InteropServices;
using UnityEngine;

namespace Game.MapView
{
    /// <summary>
    /// WebGL: запрещает прокрутку страницы, пока фокус на канвасе игры (колесо мыши,
    /// стрелки, Space, PageUp/PageDown, Home/End, свайп пальцем). Обработчики ставит
    /// плагин Assets/Plugins/WebGL/GorodTDInput.jslib; в редакторе и на других
    /// платформах компонент ничего не делает и сам не создаётся.
    /// </summary>
    public sealed class WebScrollGuard : MonoBehaviour
    {
        private const string JsLib = "__Internal";

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport(JsLib)] private static extern void GorodTD_BlockPageScroll();
        [DllImport(JsLib)] private static extern void GorodTD_UnblockPageScroll();

        private static WebScrollGuard _instance;
#endif

        /// <summary>Создаёт охрану один раз при старте WebGL-сборки — сцену править не нужно.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (_instance != null) return;
            var go = new GameObject("WebScrollGuard");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<WebScrollGuard>();
#endif
        }

        private void OnEnable()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            GorodTD_BlockPageScroll();
#endif
        }

        private void OnDisable()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            GorodTD_UnblockPageScroll();
#endif
        }
    }
}
