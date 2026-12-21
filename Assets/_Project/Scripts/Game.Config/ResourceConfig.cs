using System;
using System.Collections.Generic;
using Game.Contracts;
using UnityEngine;

namespace Game.Config
{
    /// <summary>Где хранится ресурс: в общем пуле, в ратуше или нигде.</summary>
    public enum StorageKind { Pool, TownHall, None }

    [CreateAssetMenu(fileName = "ResourceCatalog", menuName = "GorodTD/Resources")]
    public sealed class ResourceConfig : ScriptableObject
    {
        [Tooltip("Список ресурсов игры. Рекомендовано: четыре записи — Stone, Wood, Food, Gold, по одной на каждый ResourceId.")]
        public List<ResourceDef> entries = new List<ResourceDef>();

        public ResourceDef Find(ResourceId id) => entries.Find(e => e.id == id);

        public StorageKind StorageOf(ResourceId id)
        {
            var e = Find(id);
            return e != null ? e.storage : StorageKind.None;
        }
    }

    [Serializable]
    public sealed class ResourceDef
    {
        [Tooltip("Идентификатор ресурса. Рекомендовано: Stone, Wood, Food, Gold — по одной записи на каждый.")]
        public ResourceId id;

        [Tooltip("Название для интерфейса. Рекомендовано: Камень, Дерево, Еда, Золото.")]
        public string displayName;

        [Tooltip("Где лежит ресурс: Pool — сумма по профильным зданиям, TownHall — только казна ратуши, None — нигде (всегда 0, тратить нельзя). Рекомендовано: Stone, Wood и Food — Pool; Gold — TownHall.")]
        public StorageKind storage;

        [Tooltip("Сколько выдать на старте. Рекомендовано: 0 — стартовый запас задаётся в RuleConfig.startingResources, иначе ресурс задвоится.")]
        public int initialAmount;
    }
}
