(() => {
    'use strict';
    const el = (tag, text, cls) => { const n = document.createElement(tag); if (text != null) n.textContent = text; if (cls) n.className = cls; return n; };
    const card = (title, ...nodes) => { const n = el('article', null, 'ap-card ap-billing-card'); n.append(el('h3', title, 'ap-card-title'), ...nodes); return n; };
    const grid = (...nodes) => { const n = el('div', null, 'ap-billing-grid'); n.append(...nodes); return n; };
    const date = v => v && Number.isFinite(Date.parse(v)) ? new Date(v).toLocaleDateString() : 'Not scheduled';
    const money = v => v == null ? 'Not configured' : new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' }).format(v);
    const btn = (label, fn) => { const n = el('button', label, 'btn btn-outline-secondary'); n.type = 'button'; n.disabled = !fn; if (fn) n.addEventListener('click', fn); return n; };
    const nav = (label, page) => btn(label, () => window.loadPortalSection?.(page));
    const line = (label, value) => el('p', label + ': ' + (value ?? 'Unavailable'));
    const labels = { widgets: 'Widgets', domains: 'Domains', sessions_monthly: 'Monthly sessions', decisions_monthly: 'Monthly decisions' };
    const fmt = v => Number.isSafeInteger(v) && v >= 0 ? v.toLocaleString('en-US') : 'Unavailable';
    function currentSubscription (root, c) {
        const nodes = [ el('strong', c.plan), line('Status', c.status), line('Period ends', date(c.currentPeriodEndUtc)) ];
        const actions = el('div', null, 'd-flex flex-wrap gap-2'); actions.append(nav('View plans', 'subscription-plans'));
        if (c.isProvisioned === true && normalizePlan(c.status) === 'active' && normalizePlan(c.plan) !== 'free' && Number.isFinite(Date.parse(c.currentPeriodEndUtc))) {
            const scheduled = c.cancelAtPeriodEnd === true;
            if (scheduled) nodes.push(el('p', 'Cancellation scheduled. Your paid access continues until ' + date(c.currentPeriodEndUtc) + '. After that, Free plan allowances apply. Your data is retained.'));
            const action = btn(scheduled ? 'Reactivate subscription' : 'Cancel subscription', () => renewalDialog(root, c)); action.dataset.lifecycleAction = '1'; actions.append(action);
        }
        nodes.push(actions); return card('Current plan', ...nodes);
    }
    function renewalDialog (root, c) {
        if (previewBusy(root)) return;
        const reactivate = c.cancelAtPeriodEnd === true;
        const view = billingPreviewDialog(root, reactivate ? 'Reactivate subscription' : 'Cancel subscription', 'renewal');
        const { dialog, content, footer } = view;
        content.append(previewSection('Subscription details', [ 'Current plan', c.plan ], [ reactivate ? 'Next renewal' : 'Paid access ends', date(c.currentPeriodEndUtc) ]),
            el('p', reactivate ? 'Your existing subscription will continue and renew at its normal billing date. No immediate payment is requested.' : 'Your subscription will not renew. Paid access remains available until the end of the billing period. After verified cancellation, Free plan allowances apply. No data is deleted.', 'ap-billing-preview-note'));
        const cancel = previewAction('Keep current settings', () => dialog.close());
        const confirm = previewAction(reactivate ? 'Confirm reactivation' : 'Confirm cancellation', async () => {
            if (confirm.disabled) return;
            const status = root.querySelector('[data-billing-status]');
            const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value;
            if (!token) { status.textContent = 'Missing security token.'; return; }
            confirm.disabled = true; cancel.disabled = true; view.setSubmitting(true);
            try {
                const response = await fetch(management + (reactivate ? '/reactivate' : '/cancel'), { method: 'POST', credentials: 'same-origin', headers: { RequestVerificationToken: token } });
                if (response.status !== 202) throw Error('Subscription change not confirmed (' + response.status + '). Check the current subscription before retrying.');
                dialog.close(); beginSubscriptionSync(c.plan, reactivate ? 'reactivation' : 'cancellation', c.plan, !reactivate);
            } catch (e) { dialog.close(); status.textContent = e.message; }
        }, true);
        footer.append(cancel, confirm); view.open();
    }
    function usage (c) {
        return grid(...Object.entries(labels).map(([ code, label ]) => {
            const r = Array.isArray(c.resources) ? c.resources.find(x => x.code === code) : null;
            if (!r || !Number.isSafeInteger(r.used) || r.used < 0 || !(r.limit === null || Number.isSafeInteger(r.limit) && r.limit >= 0)) return card(label, el('p', 'Usage unavailable.'));
            const nodes = [ el('strong', fmt(r.used) + ' / ' + (r.limit === null ? 'Unlimited' : fmt(r.limit)), 'ap-billing-plan-price') ];
            if (r.limit !== null) { const p = el('progress'); p.max = Math.max(1, r.limit); p.value = r.limit === 0 ? (r.used > 0 ? 1 : 0) : Math.min(r.limit, r.used); p.setAttribute('aria-label', label + ' usage'); nodes.push(p); nodes.push(line('Remaining', fmt(r.remaining))); if (r.used > r.limit) nodes.push(el('p', 'Plan allowance exceeded.')); }
            else nodes.push(line('Remaining', 'Unlimited'));
            if (r.periodEndUtc && Number.isFinite(Date.parse(r.periodEndUtc))) nodes.push(line('Resets (UTC)', new Date(r.periodEndUtc).toISOString().slice(0, 10)));
            return card(label, ...nodes);
        }));
    }
    function plans (root, body, d) { const list = el('div', null, 'ap-billing-plan-grid'); for (const p of d.plans || []) { const current = d.current.isProvisioned && String(d.current.status).toLowerCase() === 'active' && [ p.name, p.code ].some(v => String(v).toLowerCase() === String(d.current.plan).toLowerCase()); const n = card(p.name, el('strong', money(p.monthlyPriceUsd), 'ap-billing-plan-price'), el('small', ' / month'), el('p', p.description)); n.classList.add('ap-billing-plan'); if (current) n.classList.add('is-current'); const features = el('ul', null, 'ap-billing-plan-features'); for (const l of p.limits || []) features.append(el('li', (labels[ l.code ] || l.code) + ': ' + (l.value === null ? 'Unlimited' : fmt(l.value)))); n.append(features); const allowed = !current && d.checkoutEnabled === true && p.monthlyPriceUsd > 0 && String(d.current.plan).toLowerCase() === 'free' && typeof window.askPearlsPaddleCheckout === 'function' && !!window.Paddle; const action = btn(current ? 'Current plan' : allowed ? 'Select plan' : 'Checkout unavailable', allowed ? async () => { if (previewBusy(root)) return; root.dataset.checkoutBusy = '1'; const buttons = list.querySelectorAll('button:not(:disabled)'); buttons.forEach(b => b.disabled = true); try { const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value; if (!token) throw Error('Missing security token'); await window.askPearlsPaddleCheckout(p.code, 'month', token); beginSubscriptionSync(p.code, 'checkout', p.name); } catch (e) { root.querySelector('[data-billing-status]').textContent = e.message; buttons.forEach(b => b.disabled = false); } finally { root.dataset.checkoutBusy = '0'; } } : null); const ranks = { free: 0, starter: 1, professional: 2, premium: 3 }; const from = String(d.current.plan).toLowerCase(), to = String(p.code).toLowerCase(); const canPreview = !current && d.current.isProvisioned && String(d.current.status).toLowerCase() === 'active' && ranks[ from ] > 0 && ranks[ to ] > ranks[ from ] && !d.current.cancelAtPeriodEnd; const canDowngrade = !current && d.current.isProvisioned && String(d.current.status).toLowerCase() === 'active' && ranks[ to ] > 0 && ranks[ from ] > ranks[ to ] && !d.current.cancelAtPeriodEnd; n.append(canPreview ? btn('Preview upgrade', () => previewUpgrade(root, to)) : canDowngrade ? btn('Preview downgrade', () => previewDowngrade(root, to, p.name)) : action); list.append(n); } body.append(list); if (!list.children.length) body.append(el('p', 'No plans configured.')); }
    // Shared, theme-aware preview dialog. Only the body scrolls; actions remain visible.
    function billingPreviewDialog (root, title, kind) {
        const dialog = el('dialog', null, 'ap-billing-preview');
        dialog.dataset.apBillingPreview = kind;
        if (kind === 'downgrade') dialog.dataset.apDowngradeDialog = '1';
        const heading = el('h2', title, 'ap-billing-preview-title'); heading.id = 'ap-billing-preview-title';
        dialog.setAttribute('aria-labelledby', heading.id);
        const header = el('header', null, 'ap-billing-preview-header'); header.append(heading);
        const content = el('div', null, 'ap-billing-preview-body');
        const footer = el('footer', null, 'ap-billing-preview-footer');
        const close = btn('×', () => dialog.close()); close.className = 'ap-billing-preview-close';
        close.setAttribute('aria-label', 'Close preview'); header.append(close);
        dialog.append(header, content, footer);
        let submitting = false;
        dialog.addEventListener('cancel', event => { if (submitting) event.preventDefault(); });
        dialog.addEventListener('close', () => { delete root.dataset.billingPreviewOpen; dialog.remove(); }, { once: true });
        return {
            dialog, content, footer, close,
            setSubmitting (value) { submitting = value; close.disabled = value; },
            open () { root.dataset.billingPreviewOpen = '1'; root.append(dialog); try { dialog.showModal(); } catch (error) { delete root.dataset.billingPreviewOpen; dialog.remove(); throw error; } }
        };
    }
    const previewBusy = root => !!pendingSync || root.dataset.busy === '1' || root.dataset.checkoutBusy === '1' || root.dataset.billingPreviewOpen === '1' || root.dataset.upgradeBusy === '1' || root.dataset.downgradeBusy === '1';
    const planName = value => ({ starter: 'Starter', professional: 'Professional', premium: 'Premium' })[ value ] || String(value || '');
    function previewSection (title, ...rows) {
        const section = el('section', null, 'ap-billing-preview-section');
        const list = el('dl', null, 'ap-billing-preview-details');
        for (const [ label, value, variant ] of rows) {
            const row = el('div', null, 'ap-billing-preview-row' + (variant ? ' ' + variant : ''));
            row.append(el('dt', label), el('dd', value ?? 'Unavailable')); list.append(row);
        }
        section.append(el('h3', title), list); return section;
    }
    function previewTotal (label, value) {
        const total = el('div', null, 'ap-billing-preview-total');
        total.append(el('span', label), el('strong', value)); return total;
    }
    function previewAction (label, onClick, primary = false) {
        const button = btn(label, onClick);
        button.className = 'ap-billing-preview-button' + (primary ? ' is-primary' : '');
        return button;
    }
    async function previewUpgrade (root, plan) {
        const status = root.querySelector('[data-billing-status]');
        if (previewBusy(root)) return;
        root.dataset.upgradeBusy = '1'; status.textContent = 'Retrieving Paddle upgrade preview…';
        try {
            const r = await fetch('/Account/Api/subscription-upgrade/preview/' + encodeURIComponent(plan), { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' } });
            if (!r.ok) throw Error('Upgrade preview unavailable (' + r.status + ').');
            const d = await r.json();
            if (!root.isConnected) return;
            if (d.previewOnly !== true || d.targetPlan !== plan) throw Error('Invalid preview.');
            const f = (v, c) => amount({ totalMinor: v, currency: c });
            const a = d.summary || {}, i = d.immediate || {}, n = d.next || {}, rec = d.recurring || {};
            const view = billingPreviewDialog(root, 'Upgrade to ' + planName(plan), 'upgrade');
            const { dialog, content, footer } = view;
            content.append(
                previewTotal('Amount due today', f(i.balanceMinor, i.currency)),
                previewSection('Payment breakdown',
                    [ 'New charges', f(a.chargeMinor, a.currency) ],
                    [ 'Prorated credit', f(a.creditMinor, a.currency) ],
                    [ 'Net change (' + (a.action || 'unknown') + ')', f(a.amountMinor, a.currency) ],
                    [ 'Tax (provider preview)', f(i.taxMinor, i.currency) ]),
                previewSection('Future payments',
                    [ 'Next payment', f(n.grandTotalMinor, n.currency) ],
                    [ 'Recurring payment', f(rec.grandTotalMinor, rec.currency) ],
                    [ 'Next billing date', date(d.nextBilledAt) ]),
                el('p', 'Confirm to charge the saved payment method. Your plan changes after verified payment.', 'ap-billing-preview-note')
            );
            const cancel = previewAction('Cancel', () => dialog.close());
            const confirm = previewAction('Confirm & Pay ' + f(i.balanceMinor, i.currency), async () => {
                if (confirm.disabled) return;
                const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value;
                if (!token) { status.textContent = 'Missing security token.'; return; }
                confirm.disabled = true; cancel.disabled = true; view.setSubmitting(true);
                try {
                    const response = await fetch('/Account/Api/subscription-upgrade/confirm/' + encodeURIComponent(plan), { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', RequestVerificationToken: token }, body: JSON.stringify({ amountMinor: i.balanceMinor, currency: i.currency }) });
                    if (response.status !== 202) throw Error('Upgrade not confirmed (' + response.status + '). Refresh and contact support if pending; do not repeat payment.');
                    dialog.close(); beginSubscriptionSync(plan, 'upgrade');
                } catch (e) { dialog.close(); status.textContent = e.message; }
            }, true);
            confirm.disabled = !(a.action === 'charge' && i.currency === 'USD' && Number.isSafeInteger(Number(i.balanceMinor)) && Number(i.balanceMinor) > 0);
            footer.append(cancel, confirm); view.open(); status.textContent = '';
        } catch (e) { status.textContent = e.message; } finally { root.dataset.upgradeBusy = '0'; }
    }
    async function previewDowngrade (root, plan, name) {
        const status = root.querySelector('[data-billing-status]');
        if (previewBusy(root)) return;
        root.dataset.downgradeBusy = '1'; status.textContent = 'Retrieving Sandbox downgrade preview…';
        try {
            const r = await fetch('/Account/Api/subscription-downgrade/preview/' + encodeURIComponent(plan), { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' } });
            const d = await r.json().catch(() => null);
            if (!r.ok) throw Error(d?.message || 'Downgrade preview unavailable (' + r.status + ').');
            if (!root.isConnected) return;
            if (d?.previewOnly !== true || d.targetPlan !== plan || !Array.isArray(d.resources)) throw Error('Invalid downgrade preview.');
            const view = billingPreviewDialog(root, 'Downgrade to ' + (name || planName(plan)), 'downgrade');
            const { dialog, content, footer } = view;
            const valid = d.canConfirm === true && d.billingMode === 'do_not_bill' && d.immediateAmountMinor === '0' && d.currency === 'USD' && typeof d.nextAmountMinor === 'string' && /^\d+$/.test(d.nextAmountMinor) && Number.isSafeInteger(Number(d.nextAmountMinor)) && Number.isFinite(Date.parse(d.nextBilledAt)) && typeof d.currentPlan === 'string';
            if (valid) content.append(previewTotal('Amount due today', amount({ totalMinor: '0', currency: d.currency })));
            content.append(previewSection('Current usage / new plan limit', ...d.resources.map(metric => [
                labels[ metric.code ] || metric.code,
                fmt(metric.used) + ' / ' + (metric.targetLimit == null ? 'Unlimited' : fmt(metric.targetLimit)) + (metric.fits === false ? ' — exceeds limit' : ''),
                metric.fits === false ? 'is-over-limit' : ''
            ])));
            const cancel = previewAction('Cancel', () => dialog.close());
            if (!valid) {
                content.append(el('p', d.message || 'Downgrade is currently unavailable.', 'ap-billing-preview-note is-warning'));
                footer.append(previewAction('Close', () => dialog.close()));
            } else {
                content.append(
                    previewSection('Future payments',
                        [ 'Next payment (provider preview)', amount({ totalMinor: d.nextAmountMinor, currency: d.currency }) ],
                        [ 'Next billing date', date(d.nextBilledAt) ]),
                    el('p', 'Lower plan limits take effect once the provider change is verified. There is no immediate charge, refund or unused-time credit. Existing widgets and history are retained.', 'ap-billing-preview-note')
                );
                const consent = el('input'); consent.type = 'checkbox';
                const consentLabel = el('label', null, 'ap-billing-preview-consent');
                consentLabel.append(consent, el('span', 'I accept the immediate lower limits and no prorated credit.'));
                const confirm = previewAction('Confirm downgrade', async () => {
                    if (confirm.disabled || !consent.checked) return;
                    const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value;
                    if (!token) { status.textContent = 'Missing security token.'; return; }
                    confirm.disabled = true; cancel.disabled = true; consent.disabled = true; view.setSubmitting(true);
                    try {
                        const response = await fetch('/Account/Api/subscription-downgrade/confirm/' + encodeURIComponent(plan), { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', RequestVerificationToken: token }, body: JSON.stringify({ nextAmountMinor: d.nextAmountMinor, currency: d.currency, nextBilledAt: d.nextBilledAt, currentPlan: d.currentPlan, acceptImmediateAccessAndNoCredit: true }) });
                        if (response.status !== 202) throw Error('Downgrade not confirmed (' + response.status + '). Refresh and contact support if pending; do not repeat the request.');
                        dialog.close(); beginSubscriptionSync(plan, 'downgrade', name);
                    } catch (e) { dialog.close(); status.textContent = e.message; }
                }, true);
                confirm.disabled = true; consent.addEventListener('change', () => { if (!consent.disabled) confirm.disabled = !consent.checked; });
                content.append(consentLabel); footer.append(cancel, confirm);
            }
            view.open(); status.textContent = '';
        } catch (e) { status.textContent = e.message; } finally { root.dataset.downgradeBusy = '0'; }
    }
    const management = '/Account/Api/billing-management';
    async function managementRequest (path, options = {}) { const r = await fetch(management + path, { credentials: 'same-origin', cache: 'no-store', ...options, headers: { Accept: 'application/json', ...options.headers } }); if (!r.ok) throw Error(r.status === 404 ? 'Billing information is unavailable for this account.' : `Billing request failed (${ r.status }).`); return r.json(); }
    function amount (t) { try { const f = new Intl.NumberFormat('en-US', { style: 'currency', currency: t.currency }); const digits = f.resolvedOptions().maximumFractionDigits; const n = Number(t.totalMinor); return t.totalMinor != null && t.totalMinor !== '' && Number.isSafeInteger(n) ? f.format(n / 10 ** digits) : 'Unavailable'; } catch { return 'Unavailable'; } }
    async function openDocument (root, button, path, portal = false) { const status = root.querySelector('[data-billing-status]'); const tab = window.open('about:blank', '_blank'); if (!tab) { status.textContent = 'Allow popups to open billing documents.'; return; } tab.opener = null; button.disabled = true; try { const token = root.querySelector('input[name="__RequestVerificationToken"]')?.value; if (portal && !token) throw Error('Missing security token.'); const result = await managementRequest(path, portal ? { method: 'POST', headers: { RequestVerificationToken: token } } : {}); const url = new URL(result.url); const host = url.hostname.toLowerCase(); if (url.protocol !== 'https:' || url.username || url.password || url.port || !(host === 'paddle.com' || host.endsWith('.paddle.com') || (!portal && host === 's3.us-east-1.amazonaws.com'))) throw Error('Invalid billing link.'); tab.location.replace(url.href); status.textContent = ''; } catch (e) { tab.close(); status.textContent = e.message; } finally { button.disabled = false; } }
    async function transactionTable (root, invoiceOnly) { const rows = await managementRequest('/transactions'); if (!Array.isArray(rows)) throw Error('Invalid transaction response.'); const items = rows.filter(t => t.status === 'completed' && (!invoiceOnly || t.invoiceNumber)); if (!items.length) return el('p', invoiceOnly ? 'No invoices available.' : 'No payments available.'); const wrap = el('div', null, 'table-responsive'); const table = el('table', null, 'table align-middle'); const head = el('thead'), tr = el('tr'); for (const label of [ 'Invoice', 'Date', 'Status', 'Total', 'Action' ]) { const th = el('th', label); th.scope = 'col'; tr.append(th); } head.append(tr); table.append(head); const tbody = el('tbody'); tbody.dataset.apBillingPageRows = invoiceOnly ? 'Invoices' : 'Payments'; for (const t of items) { const row = el('tr'); for (const value of [ t.invoiceNumber || '—', date(t.date), t.status || 'Unknown', amount(t) ]) row.append(el('td', value)); const cell = el('td'); const can = t.status === 'completed' && /^txn_[a-zA-Z0-9]{1,64}$/.test(t.id || ''); const action = btn('Download PDF', can ? () => openDocument(root, action, '/invoice/' + encodeURIComponent(t.id)) : null); cell.append(action); row.append(cell); tbody.append(row); } table.append(tbody); wrap.append(table); return wrap; }
    function subscriptionHistory (items) { const list = el('div'); list.dataset.apBillingHistoryRows = ''; for (const h of items) list.append(el('p', `${ h.plan } · ${ h.status } · ${ date(h.createdAtUtc) }`)); if (!items.length) list.append(el('p', 'No subscription history.', 'ap-history-empty')); return card('Subscription history', list); }
    function pageBillingLists (body) {
        const table = body.querySelector('[data-ap-billing-page-rows]'); if (table) window.AskPearlsListPager?.sync(table, { rows: ':scope > tr', anchor: table.closest('.table-responsive'), label: table.dataset.apBillingPageRows || 'Transactions' });
        const history = body.querySelector('[data-ap-billing-history-rows]'); if (history) window.AskPearlsListPager?.sync(history, { rows: ':scope > p:not(.ap-history-empty)', label: 'Subscriptions' });
    }
    // Wait for the authenticated server overview, never the checkout/confirm response.
    const SYNC_INTERVAL = 3000, SYNC_TIMEOUT = 120000, CHECKOUT_TIMEOUT = 300000, REQUEST_TIMEOUT = 12000;
    let pendingSync = null, syncRevision = 0;
    const renderedBilling = new WeakSet();
    const renderedOverview = new WeakMap();
    const loadGeneration = new WeakMap();
    const activeBillingRoots = () => Array.from(document.querySelectorAll('[data-billing-section]')).filter(root => root.isConnected && root.querySelector('[data-billing-content]') && root.querySelector('[data-billing-status]'));
    const normalizePlan = v => String(v ?? '').trim().toLowerCase();
    function verifiedTarget (data, pending) {
        const current = data?.current;
        return current?.isProvisioned === true && normalizePlan(current.status) === 'active' && pending.targets.includes(normalizePlan(current.plan)) && (pending.cancelAtPeriodEnd === undefined || current.cancelAtPeriodEnd === pending.cancelAtPeriodEnd);
    }
    function setSyncStatus (root, message, kind) {
        const status = root.querySelector('[data-billing-status]');
        if (!status) return;
        status.setAttribute('role', 'status'); status.setAttribute('aria-live', 'polite');
        if (status.textContent !== message) status.textContent = message;
        status.dataset.billingSyncState = kind;
    }
    function lockPlanActions (root) {
        root.querySelector('[data-billing-content]')?.querySelectorAll('button').forEach(button => { if (root.dataset.billingSection === 'subscription-plans' || button.dataset.lifecycleAction === '1') button.disabled = true; });
    }
    function waitingMessage (p) {
        return p.kind === 'checkout' ? 'Complete checkout. Checking automatically for your verified subscription…' : 'Your ' + p.kind + ' was submitted. Waiting for server verification…';
    }
    function setPendingStatus (p, message, kind) {
        for (const root of activeBillingRoots()) { lockPlanActions(root); setSyncStatus(root, message, kind); }
    }
    async function fetchOverview (signal) {
        const r = await fetch('/Account/Api/billing/overview', { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' }, ...(signal ? { signal } : {}) });
        if (!r.ok) { const e = Error('Request failed (' + r.status + ')'); e.status = r.status; throw e; }
        const d = await r.json(); if (!d?.current) throw Error('Subscription unavailable'); return d;
    }
    async function renderBilling (root, d) {
        if (!root.isConnected) return;
        const body = root.querySelector('[data-billing-content]'), c = d.current;
        if (!body) return;
        body.replaceChildren();
        switch (root.dataset.billingSection) {
            case 'subscription': body.append(currentSubscription(root, c), usage(c), subscriptionHistory(d.history || [])); break;
            case 'subscription-plans': plans(root, body, d); break;
            case 'subscription-usage': body.append(usage(c)); break;
            case 'billing-payments':
            case 'billing-invoices':
            case 'billing-settings': {
                const availability = await managementRequest('/availability');
                if (!root.isConnected) return;
                if (availability?.state === 'free_without_billing') {
                    // Guard against mismatched snapshots during an upgrade.
                    if (c.isProvisioned !== true || normalizePlan(c.plan) !== 'free' || normalizePlan(c.status) !== 'active')
                        throw Error('Subscription changed. Refresh billing information.');
                    const section = root.dataset.billingSection;
                    if (section === 'billing-payments') {
                        body.append(grid(card('Payment provider', el('p', 'No payment method required for the Free plan.')),
                            card('Subscription', line('Plan', c.plan), line('Period ends', date(c.currentPeriodEndUtc)))),
                            card('Payment history', el('p', 'No payments yet. You are currently on the Free plan.')));
                    } else if (section === 'billing-invoices') {
                        body.append(card('Invoices & receipts', el('p', 'No invoices yet. Your invoices and receipts will appear here after a payment.')));
                    } else {
                        body.append(card('Payment settings', el('p', 'Your Free plan does not require a payment method.'),
                            nav('View plans', 'subscription-plans')));
                    }
                    break;
                }
                if (availability?.state !== 'customer_linked')
                    throw Error('Billing availability could not be verified.');
                if (root.dataset.billingSection === 'billing-payments') {
                    const table = await transactionTable(root, false);
                    if (!root.isConnected) return;
                    body.append(grid(card('Payment provider', el('p', d.paymentStatus)), card('Subscription', line('Plan', c.plan), line('Period ends', date(c.currentPeriodEndUtc)))), card('Payment history', table));
                } else if (root.dataset.billingSection === 'billing-invoices') {
                    const table = await transactionTable(root, true);
                    if (!root.isConnected) return;
                    body.append(card('Invoices & receipts', table));
                } else {
                    const manage = btn('Manage billing in Paddle', () => openDocument(root, manage, '/portal', true));
                    body.append(card('Payment settings', el('p', 'Manage your payment methods and subscription through Paddle.'), manage));
                }
                break;
            }
        }
        pageBillingLists(body);
        renderedBilling.add(root);
        renderedOverview.set(root, overviewFingerprint(root, d));
    }
    function beginSubscriptionSync (plan, kind, name, cancelAtPeriodEnd) {
        if (pendingSync) return;
        const p = { targets: [ ...new Set([ normalizePlan(plan), normalizePlan(name || planName(plan)) ]) ], name: name || planName(plan), kind, cancelAtPeriodEnd, deadline: Date.now() + (kind === 'checkout' ? CHECKOUT_TIMEOUT : SYNC_TIMEOUT), timer: null, flight: null, paused: false };
        pendingSync = p; syncRevision++;
        setPendingStatus(p, waitingMessage(p), 'pending');
        scheduleSync(p, 0);
    }
    function scheduleSync (p, delay) {
        if (pendingSync !== p || p.paused) return;
        clearTimeout(p.timer); p.timer = setTimeout(() => { p.timer = null; void checkSubscriptionSync(p); }, delay);
    }
    function pauseSync (p, message) {
        p.paused = true; clearTimeout(p.timer); p.timer = null;
        setPendingStatus(p, message, 'pending');
    }
    function verifiedMessage (p) {
        if (p.kind === 'cancellation') return 'Your ' + p.name + ' cancellation is scheduled. Paid access continues until the end of the billing period.';
        if (p.kind === 'reactivation') return 'Your ' + p.name + ' subscription will renew normally. Cancellation has been removed.';
        return 'Your ' + p.name + ' subscription is now active.';
    }
    function checkSubscriptionSync (p) {
        if (pendingSync !== p) return Promise.resolve();
        if (p.flight) return p.flight;
        clearTimeout(p.timer); p.timer = null;
        const work = async () => {
            const controller = new AbortController();
            const timeout = setTimeout(() => controller.abort(), REQUEST_TIMEOUT);
            let d, authFailed = false;
            try { d = await fetchOverview(controller.signal); }
            catch (e) { authFailed = e.status === 401 || e.status === 403; }
            finally { clearTimeout(timeout); }
            if (pendingSync !== p) return;
            if (d && verifiedTarget(d, p)) {
                // The webhook has committed the requested active plan. Rebuild visible billing UI.
                pendingSync = null; syncRevision++; clearTimeout(p.timer);
                for (const root of activeBillingRoots()) {
                    try { await renderBilling(root, d); setSyncStatus(root, verifiedMessage(p), 'success'); }
                    catch (e) { setSyncStatus(root, verifiedMessage(p) + ' Some billing details could not be loaded.', 'success'); }
                }
                return;
            }
            if (d) {
                // A newly mounted section may need its current, still-verified data.
                for (const root of activeBillingRoots()) {
                    if (!renderedBilling.has(root)) {
                        try { await renderBilling(root, d); } catch (e) {/* retry on the next read */ }
                    }
                }
            }
            if (authFailed) { pauseSync(p, 'Sign in again to check your subscription. Do not repeat an unverified payment.'); return; }
            if (Date.now() >= p.deadline) { pauseSync(p, p.kind === 'checkout' ? 'Checkout verification has not arrived yet. Refresh to check again; do not start another payment until the status is known.' : 'Verification is taking longer than expected. Refresh to check again; do not repeat the payment or plan change.'); return; }
            setPendingStatus(p, d ? waitingMessage(p) : 'Unable to check right now. Retrying automatically…', 'pending');
        };
        p.flight = work().finally(() => { p.flight = null; if (pendingSync === p && !p.paused) scheduleSync(p, SYNC_INTERVAL); });
        return p.flight;
    }
    async function load (root) {
        if (root.dataset.busy === '1') return;
        if (pendingSync) {
            const p = pendingSync;
            if (p.paused) { p.paused = false; p.deadline = Date.now() + SYNC_TIMEOUT; }
            lockPlanActions(root); setSyncStatus(root, waitingMessage(p), 'pending');
            return checkSubscriptionSync(p);
        }
        root.dataset.busy = '1';
        loadGeneration.set(root, (loadGeneration.get(root) || 0) + 1);
        const revision = syncRevision;
        const status = root.querySelector('[data-billing-status]'), refresh = root.querySelector('[data-billing-refresh]');
        if (refresh) refresh.disabled = true;
        status.textContent = 'Loading account information…';
        try {
            const d = await fetchOverview();
            if (!root.isConnected) return;
            // Do not overwrite a newly submitted operation with an older response.
            if (pendingSync) { lockPlanActions(root); setSyncStatus(root, waitingMessage(pendingSync), 'pending'); return; }
            if (revision !== syncRevision) { if (!renderedBilling.has(root)) { root.dataset.busy = '0'; await load(root); } return; }
            await renderBilling(root, d);
            if (pendingSync) { lockPlanActions(root); setSyncStatus(root, waitingMessage(pendingSync), 'pending'); }
            else { status.textContent = ''; delete status.dataset.billingSyncState; }
        } catch (e) { if (revision === syncRevision && !pendingSync) status.textContent = 'Unable to load billing information. ' + e.message; }
        finally { root.dataset.busy = '0'; if (refresh) refresh.disabled = false; }
    }
    // Paddle can renew or modify a subscription independently of the current tab.
    // Read the same authenticated overview in the background; never submit a mutation.
    const PASSIVE_INTERVAL = 15000;
    const passiveSections = new Set(['subscription', 'subscription-plans', 'subscription-usage']);
    let passiveFlight = null;
    function overviewFingerprint (root, data) {
        switch (root.dataset.billingSection) {
            case 'subscription': return JSON.stringify([data.current, data.history || []]);
            case 'subscription-plans': return JSON.stringify([data.current, data.plans || [], data.checkoutEnabled]);
            case 'subscription-usage': return JSON.stringify(data.current);
            default: return null;
        }
    }
    function eligibleForPassiveRefresh (root) {
        return !document.hidden && root.isConnected && passiveSections.has(root.dataset.billingSection) &&
            renderedBilling.has(root) && !previewBusy(root);
    }
    function refreshPassiveBilling () {
        if (passiveFlight) return passiveFlight;
        const roots = activeBillingRoots().filter(eligibleForPassiveRefresh)
            .map(root => ({ root, generation: loadGeneration.get(root) || 0 }));
        if (!roots.length) return Promise.resolve();
        const revision = syncRevision;
        const controller = new AbortController();
        const timeout = setTimeout(() => controller.abort(), REQUEST_TIMEOUT);
        passiveFlight = (async () => {
            try {
                const data = await fetchOverview(controller.signal);
                if (revision !== syncRevision || pendingSync) return;
                for (const { root, generation } of roots) {
                    if (!eligibleForPassiveRefresh(root) || generation !== (loadGeneration.get(root) || 0)) continue;
                    const next = overviewFingerprint(root, data);
                    if (next === renderedOverview.get(root)) continue;
                    await renderBilling(root, data);
                    // Preserve messages from existing checkout / cancellation verification.
                    // No renewal-success claim is inferred just from a changed end date.
                }
            } catch (error) {
                // Keep the last verified display intact on transient/auth/network errors.
                // The next visible-page poll or manual refresh can recover.
            } finally { clearTimeout(timeout); passiveFlight = null; }
        })();
        return passiveFlight;
    }
    function startPassiveBilling () {
        setInterval(() => void refreshPassiveBilling(), PASSIVE_INTERVAL);
        window.addEventListener('focus', () => void refreshPassiveBilling());
        document.addEventListener('visibilitychange', () => {
            if (!document.hidden) void refreshPassiveBilling();
        });
    }
    const initialized = new WeakSet(); function scan () { document.querySelectorAll('[data-billing-section]').forEach(root => { if (initialized.has(root)) return; if (!root.querySelector('[data-billing-status]') || !root.querySelector('[data-billing-content]')) return; initialized.add(root); root.querySelector('[data-billing-refresh]')?.addEventListener('click', () => load(root)); load(root); }); } function start () { if (window.__askPearlsBillingObserver) return; window.__askPearlsBillingObserver = new MutationObserver(scan); window.__askPearlsBillingObserver.observe(document.body, { childList: true, subtree: true }); scan(); startPassiveBilling(); } if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start, { once: true }); else start();
})();




