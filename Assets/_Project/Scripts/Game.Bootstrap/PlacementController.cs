using Game.Config;
using Game.Contracts;
using Game.Entities;
using Game.MapView;
using Game.UI;
using UnityEngine;

namespace Game.Bootstrap
{
    /// <summary>Наведение, призрак постройки и клики по карте.</summary>
    public sealed class PlacementController : MonoBehaviour
    {
        public EntityRegistry Registry;
        public BuildingSystem Buildings;
        public BuildingCatalog Catalog;
        public GameHud Hud;
        public UnitSystem Units;
        public ISoundService Sound;
        public Camera cam;

        private int _pendingId = -1;
        private GameObject _ghost;
        private SpriteRenderer _ghostRenderer;
        private GridPos _hoverCell;
        private bool _hoverValid;

        private void Awake()
        {
            if (cam == null) cam = Camera.main;
        }

        private void Update()
        {
            if (Registry == null || Registry.map == null) return;
            if (cam == null) cam = Camera.main;
            if (cam == null) return;

            Pointer.Poll();

            SyncPendingFromHud();
            UpdateHover();
            UpdateGhost();

            if (!InputCompat.Available) return;

            // Отмена: ПКМ/СКМ/Esc на ПК, тап двумя пальцами на телефоне.
            if (Pointer.CancelPressed)
            {
                CancelPlacement();
                return;
            }

            // На телефоне «клика» нет — реагируем на тап: отпускание без сдвига.
            if (!Pointer.TapReleased) return;

            // Тап по панели HUD не должен ставить здание под кнопкой.
            if (Hud != null && Hud.IsPointerOverUI(Pointer.Position)) return;

            // Клетку берём по точке отпускания: палец мог уехать от места нажатия.
            _hoverCell = PointerToCell(Pointer.Position);
            _hoverValid = CanPlaceHover();

            if (_pendingId >= 0) TryPlaceAtHover();
            else if (Hud != null && Hud.PatrolMode) CommandPatrolAtHover();
            else TrySelectAtHover();
        }

        private void SyncPendingFromHud()
        {
            if (Hud == null) return;

            int fromHud = Hud.PlacementBuildingId;
            if (fromHud != _pendingId) _pendingId = fromHud;
        }

        private void UpdateHover()
        {
            // Указатель один для мыши и пальца: призрак стоит там, где палец.
            _hoverCell = PointerToCell(Pointer.Position);
            _hoverValid = CanPlaceHover();
        }

        private GridPos PointerToCell(Vector2 screenPosition)
        {
            Vector3 world = cam.ScreenToWorldPoint(screenPosition);
            world.z = 0f;
            return Isometry.WorldToGrid(world);
        }

        private bool CanPlaceHover()
        {
            if (_pendingId < 0) return false;
            if (!Registry.map.InBounds(_hoverCell.x, _hoverCell.y)) return false;

            var cfg = FindConfig(_pendingId);
            if (cfg == null) return false;

            var check = BuildingPlacement.CanPlace(
                Registry, cfg, _hoverCell.x, _hoverCell.y,
                Buildings != null ? Buildings.Available : null);

            return check.ok;
        }

        private void UpdateGhost()
        {
            if (_pendingId < 0)
            {
                if (_ghost != null) _ghost.SetActive(false);
                return;
            }

            if (_ghost == null) CreateGhost();

            _ghost.SetActive(true);
            _ghost.transform.position = Isometry.GridToWorld(_hoverCell, 0.03f);

            _ghostRenderer.color = _hoverValid
                ? new Color(0.4f, 1f, 0.4f, 0.55f)
                : new Color(1f, 0.35f, 0.3f, 0.55f);
        }

        private void CreateGhost()
        {
            _ghost = new GameObject("PlacementGhost");
            _ghostRenderer = _ghost.AddComponent<SpriteRenderer>();
            _ghostRenderer.sprite = FallbackSprites.CreateDiamond(64, Color.white);
            _ghostRenderer.sortingOrder = 100;
            _ghost.transform.localScale = Isometry.ScaleToTile(_ghostRenderer.sprite);
        }

        private void TryPlaceAtHover()
        {
            var cfg = FindConfig(_pendingId);
            if (cfg == null) { CancelPlacement(); return; }

            if (Buildings == null)
            {
                if (Hud != null) Hud.Message("Система зданий не готова");
                return;
            }

            var result = Buildings.TryPlace(cfg, _hoverCell);

            if (result.ok)
            {
                if (Hud != null) Hud.Message($"{cfg.displayName} построено");
                CancelPlacement();
            }
            else if (Hud != null)
            {
                Hud.Message(result.reason);
            }
        }

        private void TrySelectAtHover()
        {
            if (!Registry.map.InBounds(_hoverCell.x, _hoverCell.y)) return;

            // Ред. 36: клик по тайлу — звук биома (шум воды, шуршание леса…).
            if (Sound != null) Sound.PlayTile(Registry.map.Get(_hoverCell).biome, _hoverCell);

            // Одно окно HUD показывает всё про клетку: биом, ресурс, здание и юнита.
            if (Hud != null) Hud.SelectTile(_hoverCell);

            var b = Registry.BuildingAt(_hoverCell);
            if (Hud != null) Hud.Select(b);

            RuntimeUnit u = null;
            var tile = Registry.map.Get(_hoverCell);
            if (tile.unitId >= 0) Registry.units.TryGetValue(tile.unitId, out u);
            if (Hud != null) Hud.SelectUnit(u);

            // Ред. 36: выбран юнит — звук по его состоянию (Dead тоже выбирается).
            if (u != null && Sound != null) Sound.PlayUnitState(u.state, u.cell);
        }

        /// <summary>Приказ патруля (GDD §13.5): выбранному дозорному — область вокруг клетки.</summary>
        private void CommandPatrolAtHover()
        {
            if (Hud == null || Units == null) return;
            if (!Registry.map.InBounds(_hoverCell.x, _hoverCell.y)) return;

            var u = Hud.SelectedUnit;
            if (u == null)
            {
                Hud.SetPatrolMode(false);
                Hud.Message("Сначала выберите дозорного");
                return;
            }

            bool ok = Units.AssignPatrol(u, _hoverCell);

            // Ред. 36: приказ патруля назначен — звук в точке приказа.
            if (ok && Sound != null) Sound.PlayPatrolOrder(_hoverCell);

            Hud.SetPatrolMode(false);
            Hud.Message(ok ? "Патруль назначен" : "Патруль недоступен этому юниту");
        }

        private void CancelPlacement()
        {
            _pendingId = -1;
            if (Hud != null) Hud.SetPlacement(-1);
            if (_ghost != null) _ghost.SetActive(false);
        }

        private BuildingConfig FindConfig(int id)
        {
            if (Catalog == null || Catalog.buildings == null) return null;

            for (int i = 0; i < Catalog.buildings.Count; i++)
                if (Catalog.buildings[i] != null && Catalog.buildings[i].id == id) return Catalog.buildings[i];

            return null;
        }
    }
}
