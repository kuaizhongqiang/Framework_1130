// JavaScript probe for the 3D circuit WebGL page (K6/T9).
// Unity calls Circuit3DProbe_Install on start and publishes snapshot JSON when it changes.
// Page/acceptance code calls window.__circuit3dProbe.snapshot() / operate(id, opKind) / step(sec).
mergeInto(LibraryManager.library, {
  Circuit3DProbe_Install: function (goPtr, operatePtr, stepPtr) {
    var go = UTF8ToString(goPtr);
    var operateMethod = UTF8ToString(operatePtr);
    var stepMethod = UTF8ToString(stepPtr);
    window.__circuit3dProbe = {
      _go: go,
      _op: operateMethod,
      _st: stepMethod,
      _snapshot: null,
      _error: null,
      ready: false,
      bundleProbe: null,
      snapshot: function () {
        if (!this._snapshot) return null;
        try { return JSON.parse(this._snapshot); } catch (e) { return null; }
      },
      snapshotJson: function () { return this._snapshot; },
      operate: function (id, opKind) {
        SendMessage(this._go, this._op, String(id) + '|' + String(opKind));
      },
      step: function (seconds) {
        SendMessage(this._go, this._st, String(seconds));
      }
    };
  },
  Circuit3DProbe_Publish: function (jsonPtr) {
    var probe = window.__circuit3dProbe;
    if (!probe) return;
    probe._snapshot = UTF8ToString(jsonPtr);
    probe.ready = true;
  },
  Circuit3DProbe_SetBundle: function (statusPtr) {
    var probe = window.__circuit3dProbe;
    if (!probe) return;
    probe.bundleProbe = UTF8ToString(statusPtr);
  }
});
