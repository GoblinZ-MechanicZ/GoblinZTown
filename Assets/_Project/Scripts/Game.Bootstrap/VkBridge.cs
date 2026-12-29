using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Game.Bootstrap
{
    /// <summary>Параметры запуска ВКонтакте (событие VKWebAppGetLaunchParams).</summary>
    [Serializable]
    public sealed class VkLaunchParams
    {
        public long vk_user_id;
        public long vk_app_id;
        public string vk_platform = "";
        public int vk_is_app_user;
        public int vk_are_notifications_enabled;
        public int vk_is_favorite;
        public string vk_language = "";
        public string vk_ref = "";
        public long vk_ts;
        public string sign = "";
    }

    /// <summary>Профиль пользователя ВКонтакте (событие VKWebAppGetUserInfo).</summary>
    [Serializable]
    public sealed class VkUser
    {
        public long id;
        public string first_name = "";
        public string last_name = "";
        public string photo_200 = "";
    }

    /// <summary>
    /// Ред. 58: VK Bridge для WebGL-сборки. JS-часть — Assets/Plugins/WebGL/VkBridge.jslib:
    /// она вызывает vkBridge.send(...) из браузерной библиотеки @vkontakte/vk-bridge и
    /// возвращает ответ через SendMessage. При старте WebGL-сборки сам создаёт хост
    /// VkBridgeHost и отправляет VKWebAppInit; в редакторе и на других платформах
    /// класс ничего не делает. Подробная инструкция — GorodTD_VK_Bridge_instrukciya.docx.
    /// </summary>
    public sealed class VkBridge : MonoBehaviour
    {
        public static VkBridge Instance { get; private set; }

        /// <summary>Библиотека vkBridge найдена в окне браузера.</summary>
        public bool Available { get; private set; }

        /// <summary>VKWebAppInit ответил result = true.</summary>
        public bool Initialized { get; private set; }

        /// <summary>VKWebAppInit не ответил или вернул ошибку.</summary>
        public bool InitFailed { get; private set; }

        public bool HasLaunchParams { get; private set; }
        public VkLaunchParams LaunchParams { get; private set; }

        public bool HasUser { get; private set; }
        public VkUser User { get; private set; }

        public string LastError { get; private set; } = "";

        /// <summary>Инициализация завершена: true — VKWebAppInit ответил успехом.</summary>
        public event Action<bool> InitCompleted;

        /// <summary>Ответ на Send: имя события, успех, JSON результата (или текст ошибки).</summary>
        public event Action<string, bool, string> Response;

        /// <summary>Событие от платформы VK: тип события и JSON данных.</summary>
        public event Action<string, string> BridgeEvent;

        private const string JsLib = "__Internal";
        private const string HostName = "VkBridgeHost";

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport(JsLib)] private static extern int GorodTD_VkBridgeAvailable();
        [DllImport(JsLib)] private static extern void GorodTD_VkBridgeInit(string hostName);
        [DllImport(JsLib)] private static extern void GorodTD_VkBridgeSend(string method, string paramsJson, string hostName);
#endif

        [Serializable]
        private sealed class Envelope
        {
            public string method;
            public int ok;
            public string data;
            public string error;
        }

        [Serializable]
        private sealed class EventEnvelope
        {
            public string type;
            public string data;
        }

        /// <summary>Создаёт хост VK Bridge один раз при старте WebGL-сборки — сцену править не нужно.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Instance != null) return;
            var go = new GameObject(HostName);
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<VkBridge>();
#endif
        }

        private void Awake()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Instance == null) Instance = this;
            Available = GorodTD_VkBridgeAvailable() != 0;
            GorodTD_VkBridgeInit(HostName);
#endif
        }

        /// <summary>Отправить событие VK Bridge. Ответ придёт в событии Response.</summary>
        public void Send(string method, string paramsJson = "")
        {
            if (string.IsNullOrEmpty(method)) return;

#if UNITY_WEBGL && !UNITY_EDITOR
            GorodTD_VkBridgeSend(method, paramsJson ?? "", HostName);
#else
            OnVkBridgeResponse("{ \"method\": \"" + method + "\", \"ok\": 0, \"data\": \"\", \"error\": \"not WebGL\" }");
#endif
        }

        /// <summary>Запросить параметры запуска: vk_user_id, vk_platform, vk_app_id и др.</summary>
        public void RequestLaunchParams()
        {
            Send("VKWebAppGetLaunchParams", "");
        }

        /// <summary>Запросить профиль пользователя (VKWebAppGetUserInfo).</summary>
        public void RequestUserInfo()
        {
            Send("VKWebAppGetUserInfo", "");
        }

        // --------------------------------------------------------------- ответы из JS

        /// <summary>Вызывается из VkBridge.jslib: '1' — VKWebAppInit прошёл.</summary>
        private void OnVkBridgeInit(string flag)
        {
            Initialized = flag == "1";
            InitFailed = !Initialized;

            if (InitCompleted != null) InitCompleted(Initialized);
        }

        /// <summary>Вызывается из VkBridge.jslib: ответ на Send.</summary>
        private void OnVkBridgeResponse(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;

            Envelope env = JsonUtility.FromJson<Envelope>(payload);
            if (env == null) return;

            bool ok = env.ok != 0;
            string data = env.data ?? "";

            if (!ok) LastError = env.error ?? "";

            if (ok && env.method == "VKWebAppGetLaunchParams")
            {
                try
                {
                    LaunchParams = JsonUtility.FromJson<VkLaunchParams>(data);
                    HasLaunchParams = LaunchParams != null;
                }
                catch (Exception e)
                {
                    LastError = e.Message;
                }
            }

            if (ok && env.method == "VKWebAppGetUserInfo")
            {
                try
                {
                    User = JsonUtility.FromJson<VkUser>(data);
                    HasUser = User != null;
                }
                catch (Exception e)
                {
                    LastError = e.Message;
                }
            }

            if (Response != null) Response(env.method ?? "", ok, ok ? data : (env.error ?? ""));
        }

        /// <summary>Вызывается из VkBridge.jslib: событие платформы VK (subscribe).</summary>
        private void OnVkBridgeEvent(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;

            EventEnvelope env = JsonUtility.FromJson<EventEnvelope>(payload);
            if (env == null) return;

            if (BridgeEvent != null) BridgeEvent(env.type ?? "", env.data ?? "");
        }
    }
}
