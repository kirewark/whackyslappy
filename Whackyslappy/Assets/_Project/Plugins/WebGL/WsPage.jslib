mergeInto(LibraryManager.library, {
  // Lets the canvas fill the page and hides Unity's default footer. The
  // loading bar element stays, because the CI boot check looks for it.
  WsFillPage: function () {
    if (typeof document === 'undefined' || document.getElementById('ws-page-style')) return;
    var css = document.createElement('style');
    css.id = 'ws-page-style';
    css.textContent =
      'html,body{margin:0;height:100%;overflow:hidden;background:#9fd3f2}' +
      '#unity-container,#unity-container.unity-desktop{position:fixed!important;left:0!important;top:0!important;' +
      'transform:none!important;width:100%!important;height:100%!important}' +
      '#unity-canvas{width:100%!important;height:100%!important;display:block}' +
      '#unity-footer{display:none!important}';
    document.head.appendChild(css);
  }
});
