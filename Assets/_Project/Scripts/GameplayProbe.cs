using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace GorodTD.Diagnostics
{
    /// <summary>
    /// Зонд геймплея: раз в 3 секунды пишет в лог и в файл probe.txt состояние зданий
    /// и рабочих, а также причину, по которой рабочий не может дойти до здания.
    /// Ставить не нужно: компонент создаёт сам себя после загрузки сцены.
    /// Класть в Assets/Scripts/ (вне папок с .asmdef), файл: probe.txt в persistentDataPath.
    /// </summary>
    public sealed class GameplayProbe : MonoBehaviour
    {
        private const float Interval = 3f;
        private const int MaxReports = 40;
        private const string FileName = "probe.txt";

        private static GameplayProbe _instance;

        private float _timer;
        private int _reports;
        private bool _pathLogged;
        private readonly StringBuilder _sb = new StringBuilder(4096);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null) return;

            var go = new GameObject("GameplayProbe");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<GameplayProbe>();
        }

        private void Update()
        {
            if (_reports >= MaxReports) return;

            _timer += Time.unscaledDeltaTime;
            if (_timer < Interval) return;

            _timer = 0f;
            Report();
        }

        private void Report()
        {
            // FindObjectOfType в новых версиях Unity помечен устаревшим, поэтому ищем через
            // Resources.FindObjectsOfTypeAll: работает одинаково в 2020–6000 без предупреждений.
            Game.Bootstrap.GameLoop loop = null;
            var all = Resources.FindObjectsOfTypeAll<MonoBehaviour>();

            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is Game.Bootstrap.GameLoop gl)
                {
                    loop = gl;
                    break;
                }
            }

            if (loop == null)
            {
                Write("[Probe] GameLoop не найден: симуляция не запущена (Start у GameBootstrap не дошёл до создания GameLoop).");
                return;
            }

            var reg = loop.Registry;

            if (reg == null)
            {
                Write("[Probe] GameLoop есть, но Registry пуст.");
                return;
            }

            _reports++;
            _sb.Length = 0;

            _sb.AppendLine("[Probe #" + _reports + "] " + DateTime.Now.ToString("HH:mm:ss") +
                           "  тик=" + Time.time.ToString("0.0") + "с");

            // ---- связки, без которых найм и доставка не работают
            _sb.AppendLine("Связки: RequestWorker=" + (loop.Buildings != null && loop.Buildings.RequestWorker != null ? "есть" : "НЕТ") +
                           ", OnDelivered=" + (loop.Units != null && loop.Units.OnDelivered != null ? "есть" : "НЕТ") +
                           ", rules=" + (loop.Rules != null ? "есть" : "НЕТ"));

            // ---- биомы: проходимость решает, дойдёт ли рабочий до здания
            _sb.AppendLine("БИОМЫ (passability: 1 — непроходим, 10 — свободно):");

            var bio = reg.map != null ? reg.map.biomeMap : null;
            int badBiomes = 0;

            if (bio != null && bio.biomeDefs != null)
            {
                for (int i = 0; i < bio.biomeDefs.Length; i++)
                {
                    var d = bio.biomeDefs[i];
                    if (d == null) { _sb.AppendLine("  #" + i + " (пусто)"); continue; }

                    _sb.Append("  #").Append(i).Append(' ').Append(d.name);
                    _sb.Append(" pass=").Append(d.passability);
                    _sb.Append(" buildable=").Append(d.buildable ? "да" : "нет");
                    if (d.resource.HasValue) _sb.Append(" res=").Append(d.resource.Value);

                    if (d.passability <= 1 && d.buildable)
                    {
                        badBiomes++;
                        _sb.Append("  <-- ОШИБКА: строить можно, ходить нельзя");
                    }

                    _sb.AppendLine();
                }
            }

            // ---- здания
            _sb.AppendLine("ЗДАНИЯ:");

            foreach (var b in reg.AliveBuildings())
            {
                if (b == null || b.cfg == null) continue;

                _sb.Append("  #").Append(b.id).Append(' ').Append(b.cfg.displayName);
                _sb.Append(" state=").Append(b.state);
                _sb.Append(" worker=").Append(b.workerId);
                _sb.Append(" cell=(").Append(b.cell.x).Append(',').Append(b.cell.y).Append(')');
                _sb.Append(" hp=").Append(b.hp).Append('/').Append(b.maxHp);
                _sb.Append(" mode=").Append(b.cfg.productionMode);
                _sb.Append(" needWorker=").Append(b.cfg.hasWorkerProfession ? "да" : "нет");
                _sb.Append(" stock=").Append(b.productStock).Append('/').Append(b.cfg.maxStock);
                _sb.Append(" buffer=").Append(b.gatheredBuffer);

                if (b.workerId >= 0 && reg.units.TryGetValue(b.workerId, out var w) && w != null)
                {
                    _sb.Append(" workerCell=(").Append(w.cell.x).Append(',').Append(w.cell.y).Append(')');
                    _sb.Append(" workerState=").Append(w.state);

                    // Рабочему достаточно стоять в здании или на соседней клетке.
                    if (Game.Entities.MapRules.Distance(w.cell, b.cell) > 1)
                    {
                        _sb.Append("  <-- рабочий ДАЛЕКО от здания");

                        bool walk = Game.Entities.Pathfinder.IsWalkable(reg, b.cell.x, b.cell.y, false, w);
                        _sb.Append("; вход рабочему разрешён=").Append(walk ? "да" : "НЕТ");

                        if (Game.Entities.Pathfinder.TryNextStep(reg, w.cell, b.cell, false, out var step))
                        {
                            _sb.Append("; шаг=(").Append(step.x).Append(',').Append(step.y).Append(')');
                            _sb.Append("; войти можно=").Append(Game.Entities.Pathfinder.CanEnter(reg, step.x, step.y, w) ? "да" : "НЕТ");
                        }
                        else
                        {
                            _sb.Append("; маршрута НЕТ (BFS не нашёл путь)");
                        }

                        int dist = Game.Entities.Pathfinder.Distance(reg, w.cell, b.cell, false);
                        _sb.Append("; расстояние=").Append(dist);
                    }
                }

                _sb.AppendLine();
            }

            // ---- юниты
            _sb.AppendLine("ЮНИТЫ:");

            int shown = 0;

            foreach (var u in reg.AliveUnits())
            {
                if (u == null || u.IsEnemy) continue;
                if (shown++ >= 12) break;

                _sb.Append("  #").Append(u.id).Append(' ').Append(u.profession);
                _sb.Append(" state=").Append(u.state);
                _sb.Append(" home=").Append(u.homeBuildingId);
                _sb.Append(" cell=(").Append(u.cell.x).Append(',').Append(u.cell.y).Append(')');
                _sb.Append(" cfg=").Append(u.cfg != null ? "есть" : "НЕТ");
                _sb.Append(" canWork=").Append(u.CanWork ? "да" : "НЕТ");

                if (u.hasTaskTile)
                {
                    _sb.Append(" task=(").Append(u.taskTile.x).Append(',').Append(u.taskTile.y).Append(')');
                    _sb.Append(" taskWalkable=").Append(Game.Entities.Pathfinder.IsWalkable(reg, u.taskTile.x, u.taskTile.y, false) ? "да" : "НЕТ");
                }
                else
                {
                    _sb.Append(" task=нет");
                }

                if (u.homeBuildingId >= 0 && reg.buildings.TryGetValue(u.homeBuildingId, out var home) && home != null)
                {
                    _sb.Append(" homeCell=(").Append(home.cell.x).Append(',').Append(home.cell.y).Append(')');
                }

                _sb.AppendLine();
            }

            // ---- выводы
            _sb.AppendLine("ВЫВОДЫ:");

            if (loop.Buildings != null && loop.Buildings.RequestWorker == null)
                _sb.AppendLine("  ! RequestWorker не подключён — GameBootstrap.WireCallbacks не выполнилась, " +
                               "здания не могут взять рабочего вообще");

            if (loop.Units != null && loop.Units.OnDelivered == null)
                _sb.AppendLine("  ! OnDelivered не подключён — добыча не начисляет налог (экономика)");

            if (loop.Rules == null)
                _sb.AppendLine("  ! Rules пуст — GameLoop.Update выходит сразу, симуляция стоит целиком");

            int stuck = 0;
            int unwalkable = 0;

            foreach (var b in reg.AliveBuildings())
            {
                if (b == null || b.cfg == null) continue;
                if (b.workerId < 0) continue;
                if (!reg.units.TryGetValue(b.workerId, out var w) || w == null) continue;
                if (Game.Entities.MapRules.Distance(w.cell, b.cell) <= 1) continue;

                stuck++;

                if (!Game.Entities.Pathfinder.IsWalkable(reg, b.cell.x, b.cell.y, false, w)) unwalkable++;
            }

            if (stuck > 0)
                _sb.AppendLine("  ! рабочих далеко от здания: " + stuck + ", из них вход в здание закрыт у " + unwalkable);

            if (badBiomes > 0)
                _sb.AppendLine("  ! биомов, где строить можно, а ходить нельзя: " + badBiomes +
                               " — задайте лесу passability 7, горам 3 (или снимите Buildable). " +
                               "ConfigRoot поднимает такие биомы до 2 в рантайме, но лучше исправить ассет");

            if (stuck == 0)
            {
                int idleNeeding = 0;

                foreach (var b in reg.AliveBuildings())
                {
                    if (b == null || b.cfg == null) continue;
                    if (b.cfg.hasWorkerProfession && b.workerId < 0) idleNeeding++;
                }

                if (idleNeeding > 0)
                    _sb.AppendLine("  ! зданий с потребностью в работнике, но без него: " + idleNeeding +
                                   " — нажмите «Запустить» у здания (автозапуск у них выключен в новой версии)");
            }

            Write(_sb.ToString());
        }

        private void Write(string text)
        {
            Debug.Log(text);

            try
            {
                File.WriteAllText(Path.Combine(Application.persistentDataPath, FileName), text, new UTF8Encoding(false));
                if (!_pathLogged)
                {
                    _pathLogged = true;
                    Debug.Log("[Probe] Файл отчёта: " + Path.Combine(Application.persistentDataPath, FileName));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Probe] Не удалось записать " + FileName + ": " + e.Message);
                Debug.LogWarning("[Probe] Папка данных: " + Application.persistentDataPath);
            }
        }
    }
}
