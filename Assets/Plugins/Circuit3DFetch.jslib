// Browser fetch bridge for WebGL (bypasses UnityWebRequest's plain-http rejection).
// Contract: Assets/Scripts/Net/Circuit3DBundleFetch.cs
// Data transfer: bytes are written into the wasm heap (Module._malloc); only ptr+size
// are sent back through SendMessage to avoid base64 inflation.
mergeInto(LibraryManager.library, {
  Circuit3DFetch_Begin: function (idPtr, urlPtr, goPtr, methodPtr) {
    var id = UTF8ToString(idPtr);
    var url = UTF8ToString(urlPtr);
    var go = UTF8ToString(goPtr);
    var method = UTF8ToString(methodPtr);
    var malloc = Module['_malloc'] || _malloc;

    fetch(url, { cache: 'no-cache' })
      .then(function (response) {
        if (!response.ok) throw new Error('HTTP ' + response.status);
        return response.arrayBuffer();
      })
      .then(function (buffer) {
        var size = buffer.byteLength;
        var ptr = malloc(size);
        if (!ptr) throw new Error('malloc failed: ' + size);
        Module['HEAPU8'].set(new Uint8Array(buffer), ptr);
        SendMessage(go, method, id + '|' + ptr + '|' + size + '|ok');
      })
      .catch(function (error) {
        var message = error && error.message ? error.message : 'fetch failed';
        SendMessage(go, method, id + '|0|0|' + message);
      });
  },

  Circuit3DFetch_Free: function (ptrPtr) {
    var free = Module['_free'] || _free;
    var ptr = ptrPtr | 0;
    if (ptr && free) free(ptr);
  }
});
