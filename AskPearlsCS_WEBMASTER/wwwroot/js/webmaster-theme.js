(function () {
  'use strict';
  var root = document.documentElement;
  var theme = 'dark';
  try { theme = localStorage.getItem('askpearls-webmaster-theme') === 'light' ? 'light' : 'dark'; } catch (_) {}
  root.dataset.theme = theme;
  document.addEventListener('DOMContentLoaded', function () {
    var button = document.getElementById('themeToggle');
    if (!button) return;
    function sync() {
      var label = root.dataset.theme === 'dark' ? 'Light theme' : 'Dark theme';
      button.textContent = label;
      button.setAttribute('aria-label', 'Switch to ' + label.toLowerCase());
    }
    sync();
    button.addEventListener('click', function () {
      root.dataset.theme = root.dataset.theme === 'dark' ? 'light' : 'dark';
      try { localStorage.setItem('askpearls-webmaster-theme', root.dataset.theme); } catch (_) {}
      sync();
    });
  });
})();
