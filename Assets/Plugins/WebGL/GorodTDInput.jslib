// GorodTD: запрет прокрутки страницы, пока фокус на канвасе игры.
// Файл кладётся в Assets/Plugins/WebGL/GorodTDInput.jslib — Unity включит его в WebGL-сборку.
// Вызывается из Game.MapView.WebScrollGuard (DllImport "__Internal").
mergeInto(LibraryManager.library, {
  GorodTD_BlockPageScroll: function () {
    if (typeof document === 'undefined' || !document) return;
    if (window.__gorodTdScrollGuard) return;

    var canvas = document.getElementById('unity-canvas') || document.querySelector('canvas');
    if (!canvas) return;

    function focused() {
      return document.activeElement === canvas;
    }

    function isScrollKey(e) {
      var k = e.key;
      if (k === ' ' || k === 'Spacebar' || k === 'Space') return true;
      return k === 'ArrowUp' || k === 'ArrowDown' || k === 'ArrowLeft' || k === 'ArrowRight' ||
             k === 'PageUp' || k === 'PageDown' || k === 'Home' || k === 'End';
    }

    // Клик по канвасу делает его активным элементом — без этого фокус остаётся на странице.
    function onPointerDown() {
      if (!canvas.hasAttribute('tabindex')) canvas.setAttribute('tabindex', '0');
      try { canvas.focus({ preventScroll: true }); } catch (e) { canvas.focus(); }
    }

    function onWheel(e) {
      if (!focused()) return;
      e.preventDefault();
    }

    function onTouchMove(e) {
      if (!focused()) return;
      e.preventDefault();
    }

    function onKeyDown(e) {
      if (!focused()) return;
      if (isScrollKey(e)) e.preventDefault();
    }

    // Safari: щипок двумя пальцами масштабирует страницу, а не карту.
    function onGesture(e) {
      if (!focused()) return;
      e.preventDefault();
    }

    canvas.addEventListener('mousedown', onPointerDown, true);
    canvas.addEventListener('touchstart', onPointerDown, true);
    canvas.addEventListener('wheel', onWheel, { passive: false });
    canvas.addEventListener('touchmove', onTouchMove, { passive: false });
    canvas.addEventListener('gesturestart', onGesture, { passive: false });
    canvas.addEventListener('gesturechange', onGesture, { passive: false });
    window.addEventListener('keydown', onKeyDown, false);

    window.__gorodTdScrollGuard = {
      canvas: canvas,
      pointerDown: onPointerDown,
      wheel: onWheel,
      touchMove: onTouchMove,
      keyDown: onKeyDown,
      gesture: onGesture
    };
  },

  GorodTD_UnblockPageScroll: function () {
    if (typeof window === 'undefined') return;
    var guard = window.__gorodTdScrollGuard;
    if (!guard) return;

    guard.canvas.removeEventListener('mousedown', guard.pointerDown, true);
    guard.canvas.removeEventListener('touchstart', guard.pointerDown, true);
    guard.canvas.removeEventListener('wheel', guard.wheel, { passive: false });
    guard.canvas.removeEventListener('touchmove', guard.touchMove, { passive: false });
    guard.canvas.removeEventListener('gesturestart', guard.gesture, { passive: false });
    guard.canvas.removeEventListener('gesturechange', guard.gesture, { passive: false });
    window.removeEventListener('keydown', guard.keyDown, false);

    window.__gorodTdScrollGuard = null;
  }
});
