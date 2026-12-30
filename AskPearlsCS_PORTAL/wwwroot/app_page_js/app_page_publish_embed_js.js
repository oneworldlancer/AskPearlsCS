(function () {
    'use strict';
    const root = document.querySelector('.publish-embed-page');
    if (!root || root.dataset.peInitialized === 'true') return;
    root.dataset.peInitialized = 'true';
    const $ = id => root.querySelector('#' + id);
    const checkboxes = Array.from(root.querySelectorAll('.pe-checklist-checkbox'));
    const isActive = () => root.isConnected;
    const endpoint = '/Widget/Api/widgets';
    // Public installation endpoints; never use these for authenticated Portal requests.
    // Replace these development URLs when deploying to production.
    const scriptUrl = root.dataset.peScriptUrl || 'https://cdn.askpearls.com/app.widgets/widget.js';
    const apiOrigin = root.dataset.peApiOrigin || 'https://api.askpearls.com';
    const widgetBuilderUrl = '/Dashboard/WidgetBuilder';
    const state = { widgets: [], selected: null, platform: 'html', publishing: false, loading: false, domains: [], availableDomains: [], domainLoading: false, domainBusy: false, quota: null };
    const platformInfo = {
        html: [ 'Custom HTML', 'HTML embed snippet', 'Copy your embed code', 'Copy the snippet below and add it to your website.', 'Paste the code into your website', 'Place the snippet before the closing body tag, then save your page.', 'Add the snippet once per website.' ],
        wordpress: [ 'WordPress', 'WordPress embed snippet', 'Copy your widget snippet', 'Use the standard embed snippet on WordPress.', 'Add the snippet to WordPress', 'Use a trusted custom-code plugin or your theme footer.', 'Back up your site before changing theme files.' ],
        shopify: [ 'Shopify', 'Shopify embed snippet', 'Copy your widget snippet', 'Prepare the snippet for your Shopify storefront.', 'Add the snippet to your theme', 'Use the theme code editor or supported custom-code area.', 'Duplicate your theme before editing it.' ],
        wix: [ 'Wix', 'Wix embed snippet', 'Copy your widget snippet', 'Prepare the snippet for your Wix website.', 'Add the code using Wix', 'Use Wix supported custom-code or embed features.', 'Available features depend on your Wix plan.' ]
    };
    const integerVersion = value => { const n = Number.parseInt(String(value ?? '0'), 10); return Number.isFinite(n) && n > 0 ? n : 0; };
    const text = (id, value) => { if ($(id)) $(id).textContent = value; };
    const get = (obj, ...names) => names.map(n => obj?.[ n ]).find(v => v !== undefined && v !== null);
    const keyOf = w => String(get(w, 'publicKey', 'PublicKey', 'widgetPublicKey', 'WidgetPublicKey') || '');
    const nameOf = w => String(get(w, 'name', 'Name', 'widgetName', 'WidgetName') || 'Untitled widget');
    const draftOf = w => integerVersion(get(w, 'draftVersionNumber', 'DraftVersionNumber', 'widgetDraftVersion', 'WidgetDraftVersion'));
    const liveOf = w => integerVersion(get(w, 'publishedVersionNumber', 'PublishedVersionNumber', 'widgetPublishedVersion', 'WidgetPublishedVersion'));
    const hasDraft = w => !!w && (get(w, 'hasDraft', 'HasDraft') === true || draftOf(w) > 0);
    const hasLive = w => !!w && liveOf(w) > 0;
    const csrf = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value || document.querySelector('meta[name="request-verification-token"]')?.content || document.cookie.split('; ').find(x => x.startsWith('XSRF-TOKEN='))?.split('=').slice(1).join('=') || '';
    let toastTimeout;
    function toast (message) { const el = $('peToast'); if (!el) return; el.textContent = message; el.classList.add('is-visible'); clearTimeout(toastTimeout); toastTimeout = setTimeout(() => el.classList.remove('is-visible'), 3200); }
    async function request (url, options = {}) {
        const headers = { Accept: 'application/json', ...(options.headers || {}) };
        if (options.method && options.method.toUpperCase() !== 'GET') { const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value || csrf(); if (token) headers.RequestVerificationToken = token; }
        const response = await fetch(url, { credentials: 'same-origin', ...options, headers });
        if (response.redirected && /login|signin|account\/login/i.test(response.url)) throw new Error('Session expired. Please sign in again.');
        const body = await response.text(); let result;
        try { result = body ? JSON.parse(body) : {}; } catch { result = {}; }
        if (!response.ok || result?.success === false) {
            const error = new Error(result?.message || `Request failed (HTTP ${response.status}).`);
            error.status = response.status;
            error.body = result;
            error.code = result?.code || null;
            throw error;
        }
        if (body && !body.trimStart().startsWith('{') && !body.trimStart().startsWith('[')) throw new Error('Expected JSON from ' + url + '. Check authentication and endpoint routing.');
        return result;
    }
    function renderStatus () {
        const w = state.selected, draft = hasDraft(w), live = hasLive(w);
        const badge = $('peStatusBadge'), button = $('pePublishBtn');
        const busy = state.loading || state.publishing;
        const currentReadiness = root.dataset.peReadinessKey === keyOf(w) &&
            $('peWidgetSelect')?.value === keyOf(w) ? root.dataset.peReadiness : '';
        const status = !w ? 'idle' : busy ? 'pending' :
            draft ? (['passed', 'blocked', 'error'].includes(currentReadiness) ? currentReadiness : 'pending') :
            live ? 'live' : 'blocked';
        let title, description;
        switch (status) {
            case 'passed':
                title = 'Ready to publish';
                description = live ? 'All publishing checks passed. The current published version remains live.' : 'All publishing checks passed.';
                break;
            case 'blocked':
                title = 'Not ready to publish';
                description = draft ? 'Complete the missing publishing requirements listed above.' : 'Save a draft before publishing.';
                break;
            case 'error':
                title = 'Readiness check failed';
                description = 'Unable to verify readiness. Check again before publishing.';
                break;
            case 'pending':
                title = state.publishing ? 'Publishing…' : 'Checking readiness…';
                description = 'Please wait for the publishing status to be verified.';
                break;
            case 'live':
                title = 'Published';
                description = 'Published version is live. No pending draft changes.';
                break;
            default:
                title = 'No widget selected';
                description = 'Select a widget to view its publishing status.';
        }
        if (badge) {
            const good = status === 'passed' || status === 'live';
            const bad = status === 'blocked' || status === 'error';
            badge.classList.toggle('is-published', good);
            badge.classList.toggle('is-error', bad);
            badge.classList.toggle('is-draft', draft && status === 'pending');
            badge.dataset.status = status;
            const icon = good ? 'bi-check-circle-fill' : bad ? 'bi-exclamation-circle-fill' : 'bi-circle-fill';
            badge.innerHTML = '<i class="bi ' + icon + '"></i> ' + (status === 'idle' ? 'Select a widget' : title);
        }

        AskPearlsWidgetVersion.update("peVersion", w);
        if (w && !draft && $('peVersion')) $('peVersion').textContent = `Draft — · Live ${live ? 'v' + liveOf(w) : '—'}`;
        for (const [name, value] of Object.entries({ peSelectedKey: keyOf(w), peHasDraft: String(draft), peHasLive: String(live), peBusy: String(state.loading || state.publishing) })) {
            if (root.dataset[name] !== value) root.dataset[name] = value;
        }

        text('peSummaryStatus', title);
        text('peStatusDescription', description);
        for (const id of ['peSummaryStatus', 'peStatusDescription']) {
            if ($(id)) $(id).dataset.status = status;
        }
        if (button) { button.disabled = status !== 'passed' || !draft || busy; button.innerHTML = state.publishing ? '<i class="bi bi-arrow-repeat"></i> Publishing…' : '<i class="bi bi-rocket-takeoff"></i> Publish Widget'; }
        if ($('peCopyCode')) $('peCopyCode').disabled = !w || !live;
    }
    function embedCode () {
        if (!state.selected || !hasLive(state.selected)) return '<!-- Select a published widget to generate an installation snippet. -->';
        const key = keyOf(state.selected);
        return '<!-- AskPearls DecisionOS widget -->\n' + '<script src="' + scriptUrl + '" data-widget="' + key + '" data-api-url="' + apiOrigin + '"><' + '/script>';
    }
    function renderCode () { text('peEmbedCode', embedCode()); }
    function renderPlatform (platform) {
        state.platform = platformInfo[ platform ] ? platform : 'html';
        const p = platformInfo[ state.platform ];
        root.querySelectorAll('[data-pe-platform]').forEach(btn => { const active = btn.dataset.pePlatform === state.platform; btn.classList.toggle('active', active); btn.setAttribute('aria-selected', String(active)); });
        [ 'peSummaryPlatform', 'peCodeLabel', 'peInstructionHeading', 'peInstructionDescription', 'peStepTwoHeading', 'peStepTwoDescription', 'peInstallTip' ].forEach((id, i) => text(id, p[ i ]));
        renderCode();
    }
    function renderSelector () {
        const select = $('peWidgetSelect'); if (!select) return;
        select.replaceChildren(new Option('-- Select a widget --', ''));
        for (const w of state.widgets) { const key = keyOf(w); if (key) select.add(new Option(nameOf(w), key)); }
        select.value = state.selected ? keyOf(state.selected) : '';
    }
    async function loadWidgets (preferredKey = '') {
        state.loading = true; renderStatus();
        try {
            const data = await request(endpoint);
            if (data.success === false) throw new Error(data.message || 'Unable to load widgets.');
            const payload = data.data ?? data;
            state.widgets = Array.isArray(payload) ? payload : Array.isArray(payload.widgets) ? payload.widgets : Array.isArray(payload.items) ? payload.items : Array.isArray(payload.jsonlist) ? payload.jsonlist : [];
            if (!isActive()) return;
            state.selected = preferredKey ? state.widgets.find(w => keyOf(w) === preferredKey) || null : null;
            renderSelector(); renderStatus(); renderCode(); await loadDomains();
        } catch (e) { console.error('[AskPearls Publish] Widget load failed:', e); if (!isActive()) return; state.widgets = []; state.selected = null; state.domains = []; state.availableDomains = []; renderDomains(); renderSelector(); toast(e.message || 'Unable to load widgets.'); }
        finally { if (isActive()) { state.loading = false; renderStatus(); renderCode(); } }
    }
    async function publish () {
        const selected = state.selected;
        if (!selected || !hasDraft(selected) || state.publishing) return;
        const key = keyOf(selected);
        if (!window.AskPearlsUI?.confirm) { toast('Confirmation service unavailable. Reload the portal.'); return; }
        const action = await window.AskPearlsUI.confirm({title:'Publish widget',message:`Publish the saved draft for "${nameOf(selected)}"? This will replace its live version.`,actions:[{id:'ok',label:'Publish Widget'},{id:'cancel',label:'Cancel'}]});
        if (action !== 'ok' || !isActive() || keyOf(state.selected) !== key || state.publishing) return;
        state.publishing = true; renderStatus();
        try {
            const result = await request(`${ endpoint }/${ encodeURIComponent(key) }/publish`, { method: 'POST' });
            if (result.success === false) throw new Error(result.message || 'Publish failed.');
            toast('Widget published successfully.');
            await loadWidgets(key);
        } catch (e) { toast(e.message || 'Could not publish widget.'); }
        finally { state.publishing = false; renderStatus(); }
    }
    async function copy () {
        if (!state.selected || !hasLive(state.selected)) return;
        try { await navigator.clipboard.writeText(embedCode()); toast('Embed snippet copied.'); }
        catch { toast('Clipboard access failed. Select the snippet and copy it manually.'); }
    }
    function normalizeDomain (value) {
        let s = String(value || '').trim().toLowerCase();
        if (!s) return null;
        try {
            if (/^https?:\/\//i.test(s)) {
                const url = new URL(s);
                if (url.username || url.password || url.pathname !== '/' || url.search || url.hash || url.port) return null;
                s = url.hostname;
            }
        } catch { return null; }
        s = s.replace(/\.$/, '');
        return s.length <= 253 && s.includes('.') && s.split('.').every(part =>
            /^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$/.test(part)) ? s : null;
    }
    function domainUrl () {
        return state.selected ? endpoint + '/' + encodeURIComponent(keyOf(state.selected)) + '/domains' : null;
    }
    async function loadDomains () {
        const url = domainUrl();
        if (!url) { state.domains = []; state.availableDomains = []; state.quota = null; state.domainLoading = false; dnsPanels.clear(); renderDomains(); return; }
        const selectedKey = keyOf(state.selected);
        state.domainLoading = true; renderDomains();
        try {
            const data = await request(url, { cache: "no-store" });
            if (keyOf(state.selected) !== selectedKey) return;
            state.domains = Array.isArray(data.domains) ? data.domains : [];
            state.availableDomains = Array.isArray(data.availableDomains) ? data.availableDomains : [];
            state.quota = data.quota || null;
        } catch (error) {
            if (keyOf(state.selected) === selectedKey) { state.quota = null; state.availableDomains = []; toast(error.message || 'Failed to load domains.'); }
        } finally { if (keyOf(state.selected) === selectedKey) { state.domainLoading = false; renderDomains(); } }
    }
    async function saveDomain (domain) {
        const url = domainUrl();
        if (!url || state.domainBusy) return;
        const selectedKey = keyOf(state.selected);
        state.domainBusy = true;
        text('peDomainError', '');
        renderDomains();
        try {
            const result = await request(url, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ domain })
            });
            if (result?.quota) {
                window.AskPearlsEntitlements?.publishQuotaUpdate?.(result.quota);
            }
            if (!isActive() || keyOf(state.selected) !== selectedKey) return;
            if (result?.quota) {
                state.quota = { ...result.quota, planCode: result.quota.planCode ?? result.quota.plan };
            }
            await loadDomains();
            if (isActive() && keyOf(state.selected) === selectedKey) {
                toast(result.isNewDomain === false ? 'Existing domain assigned successfully.' : 'Domain saved successfully.');
            }
        } catch (error) {
            if (!isActive() || keyOf(state.selected) !== selectedKey) return;
            const quota = window.AskPearlsEntitlements?.getQuotaError?.(error) || error.body;
            if (quota?.code === 'PLAN_DOMAIN_LIMIT_REACHED') {
                state.quota = { planCode: quota.plan, used: quota.used, limit: quota.limit, remaining: quota.remaining };
                text('peDomainError', `Your ${quota.plan || 'current'} subscription allows ${quota.limit} account domains. You have already registered ${quota.used}. You can assign an existing domain or upgrade your subscription.`);
                window.AskPearlsEntitlements?.publishQuotaError?.(error);
                await showDomainLimit();
            } else {
                text('peDomainError', error.message || 'Failed to save domain.');
            }
        } finally {
            state.domainBusy = false;
            if (isActive()) renderDomains();
        }
    }
    async function deleteDomain (domain) {
        const url = domainUrl();
        if (!url || state.domainBusy || state.domainLoading) return;
        const selectedKey = keyOf(state.selected);
        const active = () => isActive() && keyOf(state.selected) === selectedKey;
        const target = url + '/' + encodeURIComponent(domain);
        state.domainBusy = true;
        renderDomains();
        try {
            if (!window.AskPearlsUI?.confirm) throw new Error('Confirmation dialog unavailable. Reload the page.');
            let impact = (await request(target + '/removal-impact', { cache: 'no-store' })).impact;
            let changed = false;
            while (active()) {
                if (!impact?.confirmationToken || !impact.quota || !Array.isArray(impact.otherWidgets))
                    throw new Error('Domain removal impact unavailable. Nothing was removed.');
                const others = impact.otherWidgets;
                const limit = impact.quota.limit ?? 'Unlimited';
                const message = (changed ? 'Domain usage has changed. Please review again. ' : '') +
                    `Remove ${impact.domain} from ${impact.widgetName}? ` +
                    (impact.releasesDomain
                        ? 'No other widgets use this domain. Its account registration will be released. '
                        : `Also assigned to ${others.length} other widget(s): ${others.map(w => w.name).join(', ')}. Only this assignment will be removed; other widgets remain unaffected. `) +
                    `Account domain usage: ${impact.quota.used} / ${limit} → ${impact.usedAfter} / ${limit}.`;
                const action = await window.AskPearlsUI.confirm({ title: 'Remove domain?', message,
                    actions: [{ id: 'discard', label: impact.releasesDomain ? 'Remove Domain' : 'Remove Assignment' }, { id: 'cancel', label: 'Cancel' }] });
                if (action !== 'discard' || !active()) return;
                try {
                    const result = await request(target + '/remove', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ confirmationToken: impact.confirmationToken }) });
                    if (result.quota) window.AskPearlsEntitlements?.publishQuotaUpdate?.({ ...result.quota, resource: 'domains', plan: result.quota.planCode });
                    if (!active()) return;
                    dnsPanels.delete(domain);
                    await loadDomains();
                    if (active()) toast(result.releasedDomain ? 'Domain removed from account.' : 'Domain assignment removed.');
                    return;
                } catch (error) {
                    if (error.status === 409 && error.code === 'DOMAIN_REMOVAL_CONFIRMATION_REQUIRED' && error.body?.impact) {
                        impact = error.body.impact; changed = true; continue;
                    }
                    throw error;
                }
            }
        } catch (error) { if (active()) toast(error.message || 'Failed to remove domain.'); }
        finally { state.domainBusy = false; if (isActive()) renderDomains(); }
    }
    const dnsPanels = new Map();
    function dnsPanel (domain, dns, expires) {
        const panel = document.createElement('section');
        panel.className = 'pe-dns-panel';
        panel.setAttribute('aria-label', 'DNS verification for ' + domain);
        const heading = document.createElement('strong'); heading.textContent = 'DNS TXT record for ' + domain;
        panel.append(heading);
        const fields = [ [ 'Type', dns.type || 'TXT' ], [ 'Host / Name', dns.host || '' ], [ 'Value / Content', dns.value || '' ], [ 'Expires (UTC)', expires || 'Not provided' ] ];
        for (const [ label, value ] of fields) {
            const line = document.createElement('div'); line.className = 'pe-dns-field';
            const caption = document.createElement('span'); caption.textContent = label;
            const code = document.createElement('code'); code.textContent = String(value);
            line.append(caption, code);
            if (label === 'Host / Name' || label === 'Value / Content') {
                const copy = document.createElement('button'); copy.type = 'button'; copy.className = 'pe-domain-action'; copy.textContent = 'Copy';
                copy.addEventListener('click', async () => {
                    try { await navigator.clipboard.writeText(String(value)); toast(label + ' copied.'); }
                    catch { toast('Clipboard unavailable. Select the value to copy.'); }
                });
                line.append(copy);
            }
            panel.append(line);
        }
        const help = document.createElement('small');
        help.textContent = 'Add this TXT record at your DNS provider. Some providers append the domain automatically; use _askpearls as the Host in that case. Then click Check DNS.';
        panel.append(help);
        return panel;
    }
    async function domainAction (domain, action, button) {
        const url = domainUrl(); if (!url || state.domainBusy) return;
        if (action === 'verification' && dnsPanels.has(domain)) {
            const info = dnsPanels.get(domain);
            info.open = !info.open;
            const panel = document.querySelector('[data-pe-dns-panel-for="' + CSS.escape(domain) + '"]');
            if (panel) { panel.hidden = !info.open; button?.setAttribute('aria-expanded', String(info.open)); }
            return;
        }
        state.domainBusy = true;
        if (button) { button.disabled = true; button.dataset.originalText = button.textContent; button.textContent = action === 'verify' ? 'Checking…' : 'Loading…'; }
        try {
            const result = await request(url + '/' + encodeURIComponent(domain) + '/' + action, { method: 'POST' });
            if (action === 'verification') {
                if (!result.dns) throw new Error('The server did not return a DNS TXT record.');
                dnsPanels.set(domain, { dns: result.dns, expires: result.expiresAtUtc, open: true });
                renderDomains();
            } else {
                await loadDomains();
                toast(result.message || 'DNS verification checked.');
            }
        } catch (error) { toast(error.message || 'Verification request failed.'); }
        finally { state.domainBusy = false; if (button?.isConnected) { button.disabled = false; button.textContent = button.dataset.originalText; } if (isActive()) renderDomains(); }
    }
    function renderDomains () {
        const list = $('peDomainList'); if (!list) return;
        list.replaceChildren();
        for (const entry of state.domains) {
            const domain = typeof entry === 'string' ? entry : entry.domain;
            if (!domain) continue;
            const verified = entry.verificationStatus === 'verified';
            const row = document.createElement('div'); row.className = 'pe-domain-row';
            const name = document.createElement('strong'); name.textContent = domain;
            const status = document.createElement('span'); status.textContent = verified ? 'Verified' : 'Pending verification';
            status.className = 'pe-domain-verification-status';
            const controls = document.createElement('div'); controls.className = 'pe-domain-actions';
            if (!verified) {
                for (const [ label, action ] of [ [ 'Get DNS record', 'verification' ], [ 'Check DNS', 'verify' ] ]) {
                    const button = document.createElement('button'); button.type = 'button'; button.textContent = label;
                    button.className = 'pe-domain-action'; button.addEventListener('click', () => domainAction(domain, action, button));
                    if (action === 'verification') button.setAttribute('aria-expanded', String(dnsPanels.get(domain)?.open || false));
                    controls.append(button);
                }
            }
            const remove = document.createElement('button'); remove.type = 'button';
            remove.className = 'pe-domain-remove'; remove.setAttribute('aria-label', 'Remove ' + domain);
            remove.disabled = state.domainBusy || state.domainLoading;
            remove.textContent = 'Remove'; remove.addEventListener('click', () => deleteDomain(domain));
            controls.append(remove); row.append(name, status, controls); list.append(row);
            if (verified) dnsPanels.delete(domain);
            const info = dnsPanels.get(domain);
            if (info && !verified) {
                const panel = dnsPanel(domain, info.dns, info.expires);
                panel.dataset.peDnsPanelFor = domain;
                panel.hidden = !info.open;
                list.append(panel);
            }
        }
        const count = state.domains.length;
        text('peDomainCount', count + ' domain' + (count === 1 ? '' : 's'));
        text('peDomainListCount', state.quota ? `${ state.quota.used } / ${ state.quota.limit ?? 'Unlimited' } account domains` : String(count));
        if ($('peDomainEmpty')) $('peDomainEmpty').hidden = count !== 0;
        list.hidden = count === 0;
        window.AskPearlsListPager?.sync(list, {rows: ":scope > .pe-domain-row", label: "Domains", relatedNext: "[data-pe-dns-panel-for]", context: keyOf(state.selected) || ""});
        const q = state.quota;
        const ready = !!state.selected && !!q && !state.domainBusy && !state.domainLoading;
        const full = q?.limit != null && Number(q.used) >= Number(q.limit);
        text('peAccountUsage', q ? `Account domain usage: ${q.used} / ${q.limit ?? 'Unlimited'}` : 'Domain usage unavailable');
        text('peDomainRemaining', q ? `Remaining: ${q.remaining ?? 'Unlimited'}` : '');
        const progress = $('peDomainProgress');
        progress.hidden = !q || q.limit == null;
        progress.max = Math.max(1, Number(q?.limit ?? 1)); progress.value = Number(q?.used ?? 0);
        $('peRegisterDomain').disabled = !ready;
        $('peDomainInput').disabled = !ready;
        $('peUpgradeDomain').hidden = !full;
        const select = $('peExistingDomain'), previous = select.value;
        select.replaceChildren(new Option('Select an account domain', ''));
        for (const d of state.availableDomains) if (d.domain) select.add(new Option(d.domain + (d.verificationStatus === 'verified' ? ' — Verified' : ' — Pending verification'), d.domain));
        select.value = previous; if (select.selectedIndex < 0) select.selectedIndex = 0;
        select.disabled = !ready || !state.availableDomains.length;
        $('peAssignDomain').disabled = select.disabled || !select.value;
        if ($('peWidgetSelect')) $('peWidgetSelect').disabled = state.domainBusy;
    }
    function openPlans () {
        const link = [...document.querySelectorAll('#askPearlsSidebar [data-page]')].find(e => /Plans\s*&\s*Pricing/i.test(e.textContent));
        if (link) link.click(); else toast('Open Subscription & Billing → Plans & Pricing.');
    }
    async function showDomainLimit () {
        const q = state.quota;
        if (!window.AskPearlsUI?.confirm) { toast('Domain limit reached. Upgrade or assign an existing domain.'); return; }
        const action = await window.AskPearlsUI.confirm({title:'Domain limit reached',message:`Your ${q?.planCode || 'current'} plan allows ${q?.limit} account domains. You are using ${q?.used}. Assign an existing domain or upgrade your plan.`,actions:[{id:'upgrade',label:'View Plans & Pricing'},{id:'assign',label:'Assign Existing Domain'},{id:'cancel',label:'Close'}]});
        if (!isActive()) return;
        if (action === 'upgrade') openPlans();
        if (action === 'assign') $('peExistingDomain')?.focus();
    }
    function updateChecklist () {
        const done = checkboxes.filter(x => x.checked).length;
        text('peChecklistStatus', `${ done } of ${ checkboxes.length } steps completed`);
        const bar = $('peChecklistProgressBar'); if (bar) { bar.style.width = `${ checkboxes.length ? done * 100 / checkboxes.length : 0 }%`; bar.setAttribute('aria-valuenow', String(done)); bar.setAttribute('aria-valuemax', String(checkboxes.length)); }
        if ($('peChecklistComplete')) $('peChecklistComplete').hidden = done !== checkboxes.length;
    }
    root.querySelectorAll('[data-pe-platform]').forEach(btn => btn.addEventListener('click', () => renderPlatform(btn.dataset.pePlatform)));
    $('peWidgetSelect')?.addEventListener('change', e => {
        state.selected = state.widgets.find(w => keyOf(w) === e.target.value) || null;
        state.domains = []; state.availableDomains = []; state.quota = null; text('peDomainError', '');
        dnsPanels.clear(); renderDomains(); renderStatus(); renderCode(); loadDomains(); checkboxes.forEach(x => x.checked = false); updateChecklist();
    });
    root.addEventListener('pe-readiness-change', renderStatus);
    $('pePublishBtn')?.addEventListener('click', publish);
    $('peCopyCode')?.addEventListener('click', copy);
    $('peNewWidgetBtn')?.addEventListener('click', () => { window.location.href = widgetBuilderUrl; });
    $('peDomainForm')?.addEventListener('submit', async e => {
        e.preventDefault();
        const input = $('peDomainInput');
        const domain = normalizeDomain(input.value);
        text('peDomainError', !state.selected ? 'Select a widget first.' : !domain ? 'Enter a valid hostname, such as example.com.' : state.domains.some(x => (typeof x === "string" ? x : x.domain) === domain) ? 'Domain already configured.' : '');
        if (!state.selected || !domain || state.domains.some(x => (typeof x === "string" ? x : x.domain) === domain)) return;
        if (!state.quota || state.domainLoading || state.domainBusy) return;
        if (state.availableDomains.some(x => x.domain === domain)) { $('peExistingDomain').value = domain; $('peAssignDomain').disabled = false; $('peExistingDomain').focus(); text('peDomainError', 'This domain is already registered. Use Assign Domain.'); return; }
        if (state.quota.limit != null && state.quota.used >= state.quota.limit) { await showDomainLimit(); return; }
        await saveDomain(domain);
        if (!state.domainBusy && state.domains.some(x => (typeof x === "string" ? x : x.domain) === domain)) input.value = '';
    });
    $('peUpgradeDomain')?.addEventListener('click', openPlans);
    $('peExistingDomain')?.addEventListener('change', () => { $('peAssignDomain').disabled = $('peExistingDomain').disabled || !$('peExistingDomain').value; });
    $('peAssignForm')?.addEventListener('submit', async e => {
        e.preventDefault(); const domain = $('peExistingDomain').value;
        if (state.domainBusy || state.domainLoading || !state.quota || !state.availableDomains.some(d => d.domain === domain)) return;
        await saveDomain(domain);
    });
    checkboxes.forEach(x => x.addEventListener('change', updateChecklist));
    $('peChecklistNext')?.addEventListener('click', () => { $('pePublishBtn')?.scrollIntoView({ behavior: 'smooth', block: 'center' }); $('pePublishBtn')?.focus({ preventScroll: true }); });
    renderPlatform('html'); renderDomains(); updateChecklist(); renderStatus();
    console.info('[AskPearls Publish] Initializing widget list:', endpoint);
    loadWidgets();
})();


