// Upstream bridge for WebGL: forward one envelope string to the page host.
// Contract: contracts/bridge.json bridgeNames.pageHost = window.__frameworkBridge
// The page object is optional; a missing host must never throw inside the Unity loop.
mergeInto(LibraryManager.library, {
  Send: function (envelopePtr) {
    var envelope = UTF8ToString(envelopePtr);
    try {
      var host = window.__frameworkBridge;
      if (host && typeof host.onUpstream === 'function') {
        host.onUpstream(envelope);
        return;
      }
      if (window.console && window.console.warn) {
        window.console.warn('[Bridge] page host missing, dropped: ' + envelope);
      }
    } catch (error) {
      if (window.console && window.console.error) {
        window.console.error('[Bridge] upstream failed: ' + error);
      }
    }
  }
});
