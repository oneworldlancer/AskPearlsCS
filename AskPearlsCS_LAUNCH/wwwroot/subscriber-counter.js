(() => {
  function init() {
    const form = document.getElementById('signup') || document.querySelector('form:has(input[type=email])');
    if (!form || document.getElementById('ap-early-rewards')) return;
    const panel = document.createElement('section');
    panel.id = 'ap-early-rewards';
    panel.innerHTML = `<div class="ap-rewards-top"><span class="ap-open"><i></i> FOUNDING 100</span><span>JANUARY 2027 · PLANNED</span></div><div class="ap-rewards-main"><div><strong>Be early. Be rewarded.</strong><p>Unlock exclusive founding member benefits.</p></div><div class="ap-count" aria-live="polite"><strong id="ap-count-value">—</strong><small>Places remaining</small></div></div><div class="ap-rewards-bottom"><span>✦ 50% off first 3 paid months</span><span>✦ 30-day premium trial</span></div><small id="ap-count-note">Free to join · Priority access</small>`;
    form.prepend(panel);
    const button = form.querySelector('button[type=submit]');
    if (button) button.textContent = 'Claim Early Access →';
    const value = document.getElementById('ap-count-value');
    const note = document.getElementById('ap-count-note');
    let busy = false, last = null, revision = 0, retryAfter = 0, pending = false;
    const fmt = n => n.toLocaleString('en-US');
    function render(d) {
      if (!d || ![d.actualCount,d.capacity,d.remaining].every(n => Number.isSafeInteger(n) && n >= 0) || d.remaining !== Math.max(0, d.capacity - d.actualCount)) return false;
      last = d;
      value.textContent = fmt(d.remaining);
      panel.querySelector('.ap-rewards-bottom').hidden = d.remaining === 0;
      panel.querySelector('.ap-rewards-bottom').style.display = d.remaining === 0 ? 'none' : '';
      panel.querySelector('.ap-rewards-main p').textContent = d.remaining > 0 ? 'Unlock exclusive founding member benefits.' : 'Join the regular launch waitlist.';
      note.textContent = d.remaining > 0 ? 'Free to join · Priority access' : 'Founding places filled · Join the regular waitlist';
      return true;
    }
    async function refresh(force = false) {
      if (busy) { if (force) pending = true; return; }
      if ((!force && document.hidden) || Date.now() < retryAfter) return;
      busy = true;
      const started = revision;
      try {
        const r = await fetch('/api/early-access/count', {cache:'no-store'});
        if (r.status === 429) {
          const header = r.headers.get('Retry-After');
          const seconds = header && /^\d+$/.test(header) ? Number(header) : 60;
          retryAfter = Date.now() + Math.max(60, seconds) * 1000;
        }
        if (!r.ok) throw new Error(`HTTP ${r.status}`);
        const d = await r.json();
        if (started === revision && !render(d)) throw new Error('Invalid count');
      } catch(e) {
        if (started === revision) note.textContent = last ? 'Last checked availability · Refreshing soon' : 'Availability temporarily unavailable.';
        console.warn('AskPearls counter:', e);
      } finally { busy = false; if (pending) { pending = false; refresh(true); } }
    }
    window.askPearlsUpdateCounter = data => {
      revision++;
      if (!render(data)) refresh(true);
    };
    document.addEventListener('askpearls:registered', event => window.askPearlsUpdateCounter(event.detail));
    refresh();
    setInterval(refresh, 60000);
    document.addEventListener('visibilitychange', () => { if (!document.hidden) refresh(); });
  }
  if(document.readyState==='loading') document.addEventListener('DOMContentLoaded',init,{once:true}); else init();
})();
