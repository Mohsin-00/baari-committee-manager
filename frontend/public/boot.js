// Runs before the first paint, so the page never flashes in the wrong language or colours.
// It is a file of its own because the content security policy doesn't allow inline scripts.
(function () {
  var root = document.documentElement;
  var read = function (key) { try { return localStorage.getItem(key); } catch { return null; } };
  var language = read('baari.language') || (/^ur\b/i.test(navigator.language || '') ? 'ur' : 'en');
  root.lang = language;
  root.dir = language === 'ur' ? 'rtl' : 'ltr';
  var theme = read('baari.theme');
  var dark = theme === 'dark' || (theme !== 'light' && matchMedia('(prefers-color-scheme: dark)').matches);
  root.dataset.theme = dark ? 'dark' : 'light';
})();
