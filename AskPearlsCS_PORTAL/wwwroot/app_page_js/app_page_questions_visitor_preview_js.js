(() => {
    'use strict';
    const root = document.querySelector('[data-ap-page="questions"]');
    if (!root || root.dataset.visitorDesignInitialized === 'true') return;
    const select = root.querySelector('#qnaWidgetSelect');
    const card = root.querySelector('.preview-card');
    const brand = card?.querySelector('.preview-brand');
    const version = root.querySelector('#qnaWidgetVersion');
    if (!select || !card || !brand || !version) return;
    root.dataset.visitorDesignInitialized = 'true';
    const api = (root.dataset.apiBase || '/Widget/Api').replace(/\/+$/, '');
    const note = document.createElement('p');
    note.className = 'muted'; note.setAttribute('role', 'status');
    card.parentElement.before(note);
    const footer = document.createElement('div');
    footer.style.cssText = 'text-align:center;font-size:.75em;margin-top:16px;padding-top:12px;border-top:1px solid var(--qa-preview-border);';
    card.append(footer);
    const style = document.createElement('style');
    style.textContent = `
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] {background:var(--qa-preview-bg)!important;color:var(--qa-preview-text)!important;border-color:var(--qa-preview-border)!important;font-family:var(--qa-preview-font)!important;font-size:var(--qa-preview-size)!important;border-radius:var(--qa-preview-radius)!important;box-shadow:var(--qa-preview-shadow)!important;width:100%;max-width:var(--qa-preview-width);margin-inline:auto;overflow:hidden;box-sizing:border-box;}
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] :is(h2,h3,p,span,strong,small) {color:inherit!important;}
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] .preview-brand {background:var(--qa-preview-primary)!important;color:var(--qa-preview-on-primary)!important;padding:12px;border-radius:var(--qa-preview-radius);display:flex;align-items:center;gap:10px;}
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] .preview-brand * {color:inherit!important;}
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] .preview-brand-icon {background:transparent!important;flex-shrink:0;}
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] .preview-question {color:inherit!important;font-family:inherit!important;font-size:1.375em!important;overflow-wrap:anywhere;}
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] .preview-help,
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] .progress-meta {color:inherit!important;font-family:inherit!important;}
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] .progress-fill {background:var(--qa-preview-primary)!important;}
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] .progress-track {background:var(--qa-preview-border)!important;}
      .qna-page[data-ap-page="questions"] .preview-card[data-saved-design][data-saved-design] .preview-option {background:transparent!important;color:inherit!important;border:1px solid var(--qa-preview-border)!important;border-radius:var(--qa-preview-button-radius)!important;font-family:inherit!important;font-size:1em!important;overflow-wrap:anywhere;}
    `;
    root.append(style);
    const hex = (v, fallback) => /^#[0-9a-f]{6}$/i.test(v || '') ? v : fallback;
    const num = (v, fallback, min, max) => v != null && v !== '' && Number.isFinite(Number(v)) ? Math.max(min, Math.min(max, Number(v))) : fallback;
    const clean = v => typeof v === 'string' && v.trim() !== '0' ? v.trim() : '';
    const bool = v => v === true || v === 'true';
    function apply(raw, allowed) {
        const get = k => raw[k] ?? raw[k[0].toUpperCase() + k.slice(1)];
        const theme = String(get('theme') || 'custom').trim().toLowerCase();
        const primary = hex(get('primary'), '#0DA88B');
        const bg = theme === 'dark' ? '#15231E' : theme === 'light' ? '#FFFFFF' : hex(get('background'), '#FFFFFF');
        const fg = theme === 'dark' ? '#E7F0EC' : theme === 'light' ? '#17212B' : hex(get('text'), '#17212B');
        const radius = num(get('radius'), 12, 0, 28);
        const font = clean(get('font'));
        const fonts = ['Inter, Arial, sans-serif','Arial, sans-serif','Georgia, serif','Verdana, sans-serif','system-ui, sans-serif','Inter','Arial','Georgia','Verdana','system-ui'];
        const vars = {bg,text:fg,primary,'on-primary':'#FFFFFF',font:fonts.includes(font)?font:fonts[0],size:num(get('fontSize'),14,12,18)+'px',radius:radius+'px',width:num(get('width'),360,300,520)+'px',shadow:get('shadow')===false||get('shadow')==='false'?'none':'0 18px 55px rgba(20,35,30,.18)',border:fg+'55','button-radius':get('buttonShape')==='pill'?'999px':get('buttonShape')==='square'?'2px':radius+'px'};
        Object.entries(vars).forEach(([k,v])=>card.style.setProperty('--qa-preview-'+k,v));
        card.dataset.savedDesign = 'true';
        card.style.setProperty('background', bg, 'important');
        card.style.setProperty('color', fg, 'important');
        card.style.setProperty('border-color', vars.border, 'important');
        const icon = document.createElement('div'); icon.className = 'preview-brand-icon';
        const glyph = document.createElement('i'); glyph.className = 'bi bi-' + (allowed ? ({building:'building',chat:'chat-dots',robot:'robot'}[get('brandIcon')] || 'stars') : 'stars');
        icon.append(glyph);
        const logo = allowed ? clean(get('logoUrl')) : '';
        if (/^https:\/\//i.test(logo)) {
            const img = document.createElement('img'); img.alt = 'Company logo'; img.referrerPolicy = 'no-referrer'; img.style.cssText='width:32px;height:32px;object-fit:contain;';
            img.onerror = () => icon.replaceChildren(glyph); icon.replaceChildren(img); img.src = logo;
        }
        const labels = document.createElement('div');
        const title = document.createElement('strong'); title.textContent = (allowed && clean(get('headerTitle'))) || 'AskPearls Assistant'; labels.append(title);
        const company = allowed ? clean(get('brandName')) : '';
        if (company && company !== title.textContent) { const sub = document.createElement('div'); sub.textContent=company; sub.style.fontSize='.8em'; labels.append(sub); }
        brand.replaceChildren(icon,labels);
        const custom = allowed ? clean(get('footer')) : '';
        footer.textContent = [custom !== 'Powered by AskPearls' ? custom : '', allowed && bool(get('hideAskPearlsBranding')) ? '' : 'Powered by AskPearls'].filter(Boolean).join(' · ');
        footer.hidden = !footer.textContent;
    }
    async function get(path, signal) {
        const response = await fetch(api + path, {credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'},signal});
        if (!response.ok) throw new Error('HTTP '+response.status);
        return response.json();
    }
    let signature = null, controller;
    async function refresh(force = false) {
        const key = select.value;
        const next = key+'|'+version.textContent.trim();
        if (!force && next === signature) return;
        signature = next; controller?.abort(); controller = new AbortController();
        const signal = controller.signal;
        apply({},false);
        card.hidden = true;
        note.textContent = key ? 'Loading saved widget appearance…' : 'Select a widget to preview its appearance.';
        if (!key) return;
        try {
            const [data, permissions] = await Promise.all([get('/widgets/'+encodeURIComponent(key)+'/draft/configuration',signal),get('/widgets/branding-permissions',signal).catch(()=>null)]);
            if (signal.aborted || select.value !== key || !root.isConnected) return;
            let raw = data.configuration;
            if (typeof raw === 'string') raw = JSON.parse(raw);
            if (!raw || typeof raw !== 'object' || Array.isArray(raw)) throw new Error('Missing configuration');
            const allowed = !!permissions && ['companyName','companyLogo','customAssistantIcon','customFooterText','removeAskPearlsBranding'].every(k=>permissions[k]===true);
            apply(raw,allowed); card.hidden=false;
            note.textContent = permissions ? '' : 'Branding permissions unavailable; default branding shown.';
        } catch (err) {
            if (signal.aborted) return;
            note.textContent = 'Could not load saved widget appearance. Reselect the widget to retry.';
        }
    }
    select.addEventListener('change',()=>refresh(true));
    const observer = new MutationObserver(()=>refresh());
    observer.observe(version,{childList:true,characterData:true,subtree:true});
    observer.observe(select,{childList:true,subtree:true});
    const question = root.querySelector('#previewQuestion');
    if (question) observer.observe(question,{childList:true,characterData:true,subtree:true});
    // A draft can change without changing its version number.
    // Reload on page activation, not only on version changes.
    let wasVisible = false;
    const visibilityObserver = new IntersectionObserver(entries => {
        const visible = entries.some(entry => entry.isIntersecting);
        if (visible && !wasVisible) refresh(true);
        wasVisible = visible;
    });
    visibilityObserver.observe(root);
    const onReturn = () => {
        if (!root.isConnected) {
            observer.disconnect(); visibilityObserver.disconnect();
            controller?.abort();
            window.removeEventListener('focus', onReturn);
            window.removeEventListener('pageshow', onReturn);
            document.removeEventListener('visibilitychange', onReturn);
            return;
        }
        if (!document.hidden && root.getClientRects().length) refresh(true);
    };
    window.addEventListener('focus', onReturn);
    window.addEventListener('pageshow', onReturn);
    document.addEventListener('visibilitychange', onReturn);
    refresh();
})();
