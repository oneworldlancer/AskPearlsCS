// Match the master index.html brand markup on every existing public page.
(() => {
    const root = document.documentElement;
    const brand = document.querySelector('header .brand');
    const button = document.getElementById('publicTheme');
    if (brand) {
        brand.classList.add('brand-link');
        brand.setAttribute('aria-label', 'AskPearls Home');
        brand.innerHTML = '<img src="/assets/logo.webp" alt=""><div><strong>Ask<span>Pearls</span><sup>™</sup></strong><small>Capture. Engage. Convert.</small></div>';
    }
    if (!button) return;
    button.textContent = '☀ / ☾';
    const key = 'askpearls-public-theme';
    function apply(t) {
        root.dataset.theme = t;
        button.setAttribute('aria-label', 'Switch to ' + (t === 'dark' ? 'light' : 'dark') + ' theme');
    }
    try { apply(localStorage.getItem(key) === 'light' ? 'light' : 'dark'); }
    catch { apply('dark'); }
    button.addEventListener('click', () => {
        const t = root.dataset.theme === 'dark' ? 'light' : 'dark';
        apply(t);
        try { localStorage.setItem(key, t); } catch {}
    });
})();
