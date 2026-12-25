using Game.Config;
using Game.Contracts;
using Game.Entities;
using UnityEngine;

namespace Game.Bootstrap
{
    /// <summary>Волны врагов: задержка, интервал, рост количества (GDD §14/§33.1 — заглушка).</summary>
    public sealed class WaveSpawner : MonoBehaviour
    {
        public IEventBus Bus;
        public MapState Map;
        public RuleConfig Rules;

        private float _timer;
        private int _waveIndex;
        private int _spawnedThisWave;
        private bool _running;

        public int WaveIndex => _waveIndex;

        public void Begin(RuleConfig rules)
        {
            Rules = rules;
            _timer = 0f;
            _waveIndex = 0;
            _spawnedThisWave = 0;
            _running = false;
        }

        public void StartWaves()
        {
            if (Rules == null) return;

            _running = true;
            _waveIndex = 0;
            _spawnedThisWave = 0;
            _timer = Mathf.Max(0.5f, Rules.firstWaveDelay);
        }

        private void Update()
        {
            if (!_running || Map == null || Bus == null || Rules == null) return;

            _timer -= Time.deltaTime;
            if (_timer > 0f) return;

            if (_spawnedThisWave == 0) Bus.PublishWaveStarted(_waveIndex);

            int count = Mathf.Max(1, Rules.waveBaseCount + Rules.waveCountGrowth * _waveIndex);

            if (_spawnedThisWave < count)
            {
                var cell = PickEntranceCell();

                if (cell.HasValue)
                {
                    // Ред. 38: вариант врага — по вероятностям RuleConfig.enemyVariants.
                    // Список пуст — -1, враг по умолчанию.
                    Bus.PublishSpawnEnemy(cell.Value, Rules.PickEnemyVariant(Random.value));
                    _spawnedThisWave++;
                }

                _timer = Mathf.Max(0.1f, Rules.waveSpawnStagger);
            }

            if (_spawnedThisWave < count) return;

            _waveIndex++;
            _spawnedThisWave = 0;
            _timer = Mathf.Max(1f, Rules.waveInterval);
        }

        private GridPos? PickEntranceCell()
        {
            var entrances = Map.Entrances;
            if (entrances == null || entrances.Count == 0) return null;

            int start = Random.Range(0, entrances.Count);

            for (int k = 0; k < entrances.Count; k++)
            {
                var e = entrances[(start + k) % entrances.Count];

                if (IsFreeWalkable(e)) return e;

                // Полное имя: одновременно подключены UnityEngine и Game.Contracts,
                // и имя Grid у них общее — без уточнения компилятор даёт CS0104.
                foreach (var n in Game.Contracts.Grid.Neighbours4)
                {
                    int nx = e.x + n.x, ny = e.y + n.y;
                    if (!Map.InBounds(nx, ny)) continue;

                    var p = new GridPos(nx, ny);
                    if (IsFreeWalkable(p)) return p;
                }
            }

            return null;
        }

        private bool IsFreeWalkable(GridPos p)
        {
            var t = Map.Get(p);
            if (t.unitId >= 0 || t.buildingId >= 0) return false;

            return Map.biomeDefs[t.biome].passability > 1;
        }
    }
}
