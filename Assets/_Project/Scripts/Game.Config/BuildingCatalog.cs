using System.Collections.Generic;
using UnityEngine;

namespace Game.Config
{
    /// <summary>Каталог зданий: выдаёт стабильные id и быстрый поиск по id.</summary>
    [CreateAssetMenu(fileName = "BuildingCatalog", menuName = "GorodTD/Building Catalog")]
    public sealed class BuildingCatalog : ScriptableObject
    {
        [Tooltip("Девять зданий в порядке ратуша → склад → хижина → лесопилка → каменоломня → ферма → казарма → башня → стена. Порядок задаёт id и попадает в клетки карты, поэтому после первой партии его не меняют.")]
        public List<BuildingConfig> buildings = new List<BuildingConfig>();

        private Dictionary<int, BuildingConfig> _byId;

        private void OnValidate()
        {
            AssignIds();
        }

        public void AssignIds()
        {
            if (buildings == null) return;
            for (int i = 0; i < buildings.Count; i++)
                if (buildings[i] != null) buildings[i].id = i;
            _byId = null;
        }

        private void EnsureIndex()
        {
            if (_byId != null) return;

            _byId = new Dictionary<int, BuildingConfig>(buildings != null ? buildings.Count : 0);
            if (buildings == null) return;

            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null) continue;
                if (!_byId.ContainsKey(b.id)) _byId.Add(b.id, b);
            }
        }

        public BuildingConfig Get(int id)
        {
            EnsureIndex();
            return _byId.TryGetValue(id, out var b) ? b : null;
        }

        public BuildingConfig TownHall()
        {
            EnsureIndex();
            foreach (var kv in _byId)
                if (kv.Value != null && kv.Value.isTownHall) return kv.Value;
            return null;
        }
    }
}
