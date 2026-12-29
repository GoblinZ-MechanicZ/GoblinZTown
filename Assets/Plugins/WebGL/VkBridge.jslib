mergeInto(LibraryManager.library, {
    // Ред. 58: VK Bridge для WebGL-сборки. Скрипт библиотеки @vkontakte/vk-bridge
    // (browser.min.js) должен быть подключён в index.html страницы игры до загрузки
    // Unity; если его нет — плагин пробует догрузить его с unpkg.

    // 1 — библиотека vkBridge найдена в window, 0 — нет.
    GorodTD_VkBridgeAvailable: function () {
        return (typeof vkBridge !== 'undefined') ? 1 : 0;
    },

    // Отправляет VKWebAppInit (первое событие, без него игра в VK не работает).
    // Результат приходит в C# в VkBridge.OnVkBridgeInit: '1' — инициализировано.
    GorodTD_VkBridgeInit: function (hostPtr) {
        var host = UTF8ToString(hostPtr);

        var doInit = function () {
            try {
                vkBridge.subscribe(function (e) {
                    if (!e || !e.detail || !e.detail.type) return;
                    SendMessage(host, 'OnVkBridgeEvent', JSON.stringify({
                        type: e.detail.type,
                        data: JSON.stringify(e.detail.data || {})
                    }));
                });
            } catch (err) { }

            try {
                vkBridge.send('VKWebAppInit', {}).then(function (res) {
                    SendMessage(host, 'OnVkBridgeInit', (res && res.result) ? '1' : '0');
                }).catch(function (err) {
                    SendMessage(host, 'OnVkBridgeInit', '0');
                });
            } catch (err) {
                SendMessage(host, 'OnVkBridgeInit', '0');
            }
        };

        if (typeof vkBridge !== 'undefined') {
            doInit();
            return;
        }

        try {
            var s = document.createElement('script');
            s.src = 'https://unpkg.com/@vkontakte/vk-bridge/dist/browser.min.js';
            s.onload = function () {
                if (typeof vkBridge !== 'undefined') doInit();
                else SendMessage(host, 'OnVkBridgeInit', '0');
            };
            s.onerror = function () {
                SendMessage(host, 'OnVkBridgeInit', '0');
            };
            document.head.appendChild(s);
        } catch (err) {
            SendMessage(host, 'OnVkBridgeInit', '0');
        }
    },

    // Произвольное событие VK Bridge: method — имя события, paramsJson — объект
    // параметров в JSON (пустая строка — без параметров).
    // Ответ приходит в C# в VkBridge.OnVkBridgeResponse:
    // { method, ok (1/0), data (JSON-строка результата), error }.
    GorodTD_VkBridgeSend: function (methodPtr, paramsPtr, hostPtr) {
        var method = UTF8ToString(methodPtr);
        var paramsJson = UTF8ToString(paramsPtr);
        var host = UTF8ToString(hostPtr);

        if (typeof vkBridge === 'undefined') {
            SendMessage(host, 'OnVkBridgeResponse', JSON.stringify({
                method: method, ok: 0, data: '', error: 'VK Bridge not loaded'
            }));
            return;
        }

        var params = {};
        if (paramsJson) {
            try { params = JSON.parse(paramsJson); } catch (e) { params = {}; }
        }

        try {
            vkBridge.send(method, params).then(function (res) {
                SendMessage(host, 'OnVkBridgeResponse', JSON.stringify({
                    method: method, ok: 1, data: JSON.stringify(res || {}), error: ''
                }));
            }).catch(function (err) {
                var msg = (err && (err.error_msg || err.error_reason))
                    ? String(err.error_msg || err.error_reason)
                    : String(err);
                SendMessage(host, 'OnVkBridgeResponse', JSON.stringify({
                    method: method, ok: 0, data: '', error: msg
                }));
            });
        } catch (err) {
            SendMessage(host, 'OnVkBridgeResponse', JSON.stringify({
                method: method, ok: 0, data: '', error: String(err)
            }));
        }
    }
});
