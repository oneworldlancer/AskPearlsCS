(function () {
    "use strict";
    if (window.AskPearlsNotifications) return;
    const base = "/Account/Api/notifications";
    const $ = id => document.getElementById(id);
    const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;" }[ c ]));
    const date = s => { if (!s) return ""; const d = new Date(s); return Number.isNaN(d.getTime()) ? "" : d.toLocaleString(); };
    const icon = t => ({ security: "bi-shield-check", widget: "bi-grid", activity: "bi-graph-up", product: "bi-stars", billing: "bi-credit-card", account: "bi-person" })[ String(t || "").toLowerCase() ] || "bi-bell";
    let relatedDestination = null;
    function token () { return document.querySelector('.ap-notifications-page input[name="__RequestVerificationToken"]')?.value || document.querySelector('input[name="__RequestVerificationToken"]')?.value || ""; }
    async function request (path, method = "GET") {
        const headers = { Accept: "application/json" }; if (method !== "GET") { const t = token(); if (!t) throw Error("Security token unavailable. Refresh the page."); headers.RequestVerificationToken = t; }
        const r = await fetch(base + path, { method, headers, credentials: "same-origin", cache: "no-store" }); if (r.status === 204) return null; const b = await r.json().catch(() => ({})); if (!r.ok) throw Error(b.message || b.title || "Notification request failed (" + r.status + ")."); return b;
    }
    let filter = "all", page = 0, cache = [], count = 0, total = 0, loading = false, epoch = 0;
    let size = 5, countEpoch = 0, dropdownEpoch = 0, polling = false;
    // One authoritative unread count for every Portal notification surface.
    function applyUnreadCount (n) {
        count = n;
        const label = n > 99 ? "99+" : String(n);
        const bell = document.querySelector('.notification-dropdown');
        const badge = bell?.querySelector('.header-badge');
        if (badge) { badge.hidden = n === 0; badge.textContent = label; }
        const status = bell?.querySelector('.notification-header span');
        if (status) status.textContent = `${ n } unread`;
        document.querySelectorAll('[data-ap-notifications-count]').forEach(node => {
            node.hidden = n === 0; node.textContent = label;
        });
        const summary = $("apNotifSummary");
        if (summary) summary.textContent = `${ count } unread · ${ total } ${ filter === "all" ? "total" : "matching" }`;
        const markAllButton = $("apNotifMarkAll");
        if (markAllButton) markAllButton.disabled = n === 0;
    }
    async function readUnreadCount () {
        const seq = ++countEpoch;
        const data = await request('/unread-count');
        const n = Number(data?.count);
        if (!Number.isSafeInteger(n) || n < 0 || data?.count == null)
            throw Error("Invalid unread notification count.");
        // Older responses (including a poll started before a read operation)
        // cannot overwrite the newest request's result.
        if (seq === countEpoch) applyUnreadCount(n);
        return count;
    }
    function dropdownOpen () {
        return document.querySelector('.notification-dropdown button[data-bs-toggle="dropdown"]')?.getAttribute('aria-expanded') === 'true';
    }
    async function afterRead () {
        ++countEpoch;
        // Immediately refresh shared counters before reloading the history.
        await refreshBell({ syncList: false });
        if (document.querySelector('.ap-notifications-page')) await loadPage();
        if (dropdownOpen()) await refreshDropdown();
    }
    function showError (msg) { const e = $("apNotifError"); if (e) { e.hidden = !msg; e.textContent = msg || ""; } }
    function listRow (n) {
        const id = Number(n.id);
        if (!Number.isSafeInteger(id) || id <= 0) return "";
        return `<article class="ap-n-item ${ n.isRead ? "" : "unread" }"><div class="ap-n-icon"><i class="bi ${ icon(n.type) }"></i></div><div class="ap-n-body"><a href="#" class="ap-n-title" data-n-view="${ id }">${ esc(n.title || "Notification") }</a><div class="ap-n-message">${ esc(n.message || "") }</div><div class="ap-n-meta">${ esc(n.type || "General") } · ${ esc(date(n.createdAtUtc)) }</div><div class="ap-n-actions"><button type="button" class="ap-n-action" data-n-view="${ id }">View / Read message</button>${ !n.isRead ? `<button type="button" class="ap-n-action" data-n-read="${ id }">Mark as read</button>` : "" }</div></div></article>`;
    }
    async function viewNotification (id) {
        const n = cache.find(x => Number(x.id) === Number(id));
        if (!n) { showError("Notification not found. Refresh the list."); return; }
        const el = $("apNotificationReader");
        if (!el || !window.bootstrap?.Modal) { showError("Message viewer is unavailable. Ensure Bootstrap JavaScript is loaded."); return; }
        $("apNotificationReaderTitle").dataset.notificationTitle = n.title || "Notification";
        $("apNotificationReaderTitle").textContent = n.title || "Notification";
        $("apNotificationReaderMeta").textContent = `${ n.type || "General" } · ${ date(n.createdAtUtc) }`;
        $("apNotificationReaderMessage").textContent = n.message || n.text || "No additional message content.";
        const subject = $("apNotificationSupportSubject");
        if (subject) subject.value = "Regarding: " + (n.title || "Notification");
        showReaderView("read");
        const related = $("apNotificationReaderAction");
        relatedDestination = window.AskPearlsNotificationNavigation?.resolve(n) || null;
        related.hidden = !relatedDestination;
        related.disabled = true; // Enable only after Bootstrap finishes showing the modal.
        $("apNotificationReaderActionLabel").textContent = relatedDestination?.label || "";
        bootstrap.Modal.getOrCreateInstance(el).show();
        if (!n.isRead) {
            try {
                await request(`/${ Number(n.id) }/read`, "PUT");
                n.isRead = true;
                await afterRead();
            } catch (e) { showError(e.message); }
        }
    }

    function showReaderView (view) {
        const read = $("apNotificationReadPanel"), support = $("apNotificationSupportPanel");
        if (!read || !support) return;
        const contact = view === "support";
        read.hidden = contact;
        support.hidden = !contact;
        $("apNotificationReaderTitle").textContent = contact ? "Contact AskPearls Support" : ($("apNotificationReaderTitle").dataset.notificationTitle || "Notification");
        $("apNotificationReadFooter").hidden = contact;
        $("apNotificationSupportFooter").hidden = !contact;
        if (contact) $("apNotificationSupportSubject")?.focus();
    }
    function initReader () {
        const modal = $("apNotificationReader");
        if (!modal || modal.dataset.readerInitialized) return;
        modal.dataset.readerInitialized = "1";
        modal.addEventListener("click", e => {
            if (e.target.closest("[data-n-contact]")) { e.preventDefault(); showReaderView("support"); }
            if (e.target.closest("[data-n-back]")) { e.preventDefault(); showReaderView("read"); }
        });
        modal.querySelector("#apNotificationSupportForm")?.addEventListener("submit", e => {
            e.preventDefault();
            const status = $("apNotificationSupportStatus");
            if (status) status.textContent = "Email delivery is not configured yet. Your message has not been sent.";
        });
        modal.addEventListener("shown.bs.modal", () => {
            const related = $("apNotificationReaderAction");
            if (related) related.disabled = !relatedDestination;
        });
        modal.addEventListener("hidden.bs.modal", () => {
            relatedDestination = null;
            const related = $("apNotificationReaderAction");
            if (related) { related.hidden = true; related.disabled = true; }
            const status = $("apNotificationSupportStatus");
            if (status) status.textContent = "";
        });
    }

    function setPagingBusy(busy) {
        for (const id of ["apNotifFirst","apNotifPrev","apNotifNext","apNotifLast","apNotifSize"]) {
            const node = $(id); if (node) node.disabled = busy;
        }
    }

    function renderPage () {
        const list = $("apNotifList");
        if (!list) return;
        const shown = cache.filter(x => filter === "all" || (filter === "read" ? x.isRead : !x.isRead));
        total = shown.length;
        const pages = Math.max(1, Math.ceil(total / size));
        page = Math.max(0, Math.min(page, pages - 1));
        const slice = shown.slice(page * size, (page + 1) * size);
        list.innerHTML = slice.length ? slice.map(listRow).join("") : '<div class="ap-n-empty"><i class="bi bi-bell-slash"></i><p>No notifications in this view.</p></div>';
        $("apNotifSummary").textContent = `${ count } unread · ${ total } ${ filter === "all" ? "total" : "matching" }`;
        $("apNotifPageLabel").textContent = total ? `Page ${ page + 1 } of ${ pages }` : "Page 0 of 0";
        if ($("apNotifRange")) $("apNotifRange").textContent = total ? `Showing ${ page * size + 1 }–${ Math.min((page + 1) * size,total) } of ${ total }` : "No items";
        setPagingBusy(false);
        $("apNotifPrev").disabled = page === 0; $("apNotifNext").disabled = page + 1 >= pages;
        if ($("apNotifFirst")) $("apNotifFirst").disabled = page === 0;
        if ($("apNotifLast")) $("apNotifLast").disabled = page + 1 >= pages;
        $("apNotifMarkAll").disabled = count === 0;
    }

    async function loadPage ({ background = false } = {}) {
        const root = document.querySelector('.ap-notifications-page');
        if (!root) return;
        const seq = ++epoch;
        loading = true; showError(""); setPagingBusy(true);
        if (!background) $("apNotifList").innerHTML = '<div class="ap-n-empty">Loading notifications…</div>';
        try {
            // Existing API uses skip/take. Keep complete history in memory for read/unread filters.
            let all = [], offset = 0, known = Infinity; const batch = 100;
            while (offset < known) {
                const d = await request(`?skip=${ offset }&take=${ batch }`);
                if (seq !== epoch || !root.isConnected) return;
                const items = Array.isArray(d.items) ? d.items : [];
                known = Math.max(0, Number(d.totalCount) || 0);
                all.push(...items); offset += items.length;
                if (!items.length || items.length < batch) break;
            }
            await readUnreadCount();
            if (seq !== epoch || !root.isConnected) return;
            cache = all;
            renderPage();
        } catch (e) {
            if (seq === epoch && root.isConnected) {
                showError(e.message);
                if (background) { renderPage(); return; }
                $("apNotifList").innerHTML = '<div class="ap-n-empty">Could not load notifications.</div>';
                $("apNotifPageLabel").textContent = "Unavailable";
                if ($("apNotifRange")) $("apNotifRange").textContent = "";
            }
        } finally { if (seq === epoch) loading = false; }
    }
    async function markRead (id) { await request(`/${ id }/read`, "PUT"); await afterRead(); }
    async function markAll () { await request("/read-all", "PUT"); await afterRead(); }
    function initPage () {
        const root = document.querySelector('.ap-notifications-page'); if (!root || root.dataset.notificationsInitialized) return; root.dataset.notificationsInitialized = "1"; filter = "all"; page = 0; size = 5;
        root.querySelectorAll('[data-notification-filter]').forEach(b => b.addEventListener('click', () => { filter = b.dataset.notificationFilter; page = 0; root.querySelectorAll('[data-notification-filter]').forEach(x => { const active = x === b; x.classList.toggle('active', active); x.setAttribute('aria-pressed', String(active)); }); loadPage(); }));
        const go = next => { if (!loading) { page = next; renderPage(); } };
        $("apNotifFirst")?.addEventListener("click", () => go(0));
        $("apNotifPrev")?.addEventListener("click", () => go(page-1));
        $("apNotifNext")?.addEventListener("click", () => go(page+1));
        $("apNotifLast")?.addEventListener("click", () => go(Math.max(0,Math.ceil(total/size)-1)));
        $("apNotifSize")?.addEventListener("change", e => { const next=Number(e.target.value); if(!loading && [5,10,25,50,100].includes(next)){size=next;go(0);} });
        $("apNotifMarkAll")?.addEventListener("click", async () => { try { await markAll(); } catch (e) { showError(e.message); } });
        $("apNotifList")?.addEventListener("click", async e => { const b = e.target.closest('[data-n-read]'); if (!b) return; b.disabled = true; try { await markRead(b.dataset.nRead); } catch (err) { showError(err.message); b.disabled = false; } });
        $("apNotifList")?.addEventListener("click", e => { const b = e.target.closest('[data-n-view]'); if (b) { e.preventDefault(); viewNotification(b.dataset.nView); } });
        $("apNotificationReaderAction")?.addEventListener("click", e => {
            e.preventDefault();
            const destination = relatedDestination;
            const modal = $("apNotificationReader");
            if (!destination || !modal || typeof window.loadPortalSection !== "function") return;
            const instance = window.bootstrap?.Modal?.getInstance(modal);
            if (!instance) return;
            e.currentTarget.disabled = true;
            // Bootstrap must remove the backdrop and body scroll lock before
            // the SPA replaces the modal's DOM.
            modal.addEventListener("hidden.bs.modal", () => {
                window.loadPortalSection(destination.section, {
                    notification: true,
                    widgetPublicKey: destination.widgetPublicKey
                });
            }, { once: true });
            instance.hide();
        });
        initReader();
        loadPage();
    }
    async function refreshBell ({ syncList = true } = {}) {
        try {
            const before = count;
            await readUnreadCount();
            const root = document.querySelector('.ap-notifications-page');
            // Compare with loaded rows too, so an event arriving during a
            // paged history request is picked up on the next poll.
            if (syncList && root?.dataset.notificationsInitialized && !loading &&
                cache.filter(n => !n.isRead).length !== count)
                await loadPage({ background: true });
            if (syncList && before !== count && dropdownOpen()) await refreshDropdown();
        } catch (e) { console.warn('Notification badge unavailable', e); }
    }
    async function refreshDropdown () {
        const bell = document.querySelector('.notification-dropdown');
        const list = bell?.querySelector('.notification-list');
        if (!list) return;
        const seq = ++dropdownEpoch;
        try {
            const d = await request('?skip=0&take=6');
            if (seq !== dropdownEpoch) return;
            const items = Array.isArray(d.items) ? d.items : [];
            list.innerHTML = items.length ? items.map(n => `<button type="button" class="ap-notification-menu-item ${ n.isRead ? '' : 'unread' }" data-bell-read="${ Number(n.id) }"><strong>${ esc(n.title || 'Notification') }</strong><small>${ esc(n.message || '') }</small><time>${ esc(date(n.createdAtUtc)) }</time></button>`).join('') : '<div class="ap-n-empty">No notifications yet.</div>';
        } catch (e) {
            if (seq === dropdownEpoch) list.innerHTML = '<div class="ap-n-empty">Notifications unavailable.</div>';
        }
    }
    async function pollUnread () {
        if (document.hidden || polling) return;
        polling = true;
        try { await refreshBell(); } finally { polling = false; }
    }
    function openSection () { if (typeof window.loadPortalSection === 'function') window.loadPortalSection('notifications'); else { const link = document.querySelector('#askPearlsSidebar [data-page="notifications"]'); if (link) link.click(); else location.href = '/Dashboard'; } }
    function initBell () { const bell = document.querySelector('.notification-dropdown'); if (!bell || bell.dataset.notificationsInitialized) return; bell.dataset.notificationsInitialized = '1'; const btn = bell.querySelector('button[data-bs-toggle="dropdown"]'); btn?.addEventListener('click', () => { refreshDropdown(); refreshBell(); }); bell.querySelector('.notification-list')?.addEventListener('click', async e => { const b = e.target.closest('[data-bell-read]'); if (!b) return; try { await request(`/${ b.dataset.bellRead }/read`, 'PUT'); await afterRead(); openSection(); } catch (err) { console.error(err); } }); bell.querySelector('[data-notification-action="mark-all-read"]')?.addEventListener('click', async e => { e.preventDefault(); try { await request('/read-all', 'PUT'); await afterRead(); } catch (err) { console.error(err); } }); bell.querySelector('.notification-footer a')?.addEventListener('click', e => { e.preventDefault(); openSection(); }); } 
    function boot () {
        initBell(); initPage();
        const target = $('apMainContent');
        if (target) new MutationObserver(() => initPage()).observe(target, { childList: true, subtree: false });
        document.querySelectorAll('.mobile-header-menu a[data-ap-notifications-link]').forEach(a => a.addEventListener('click', e => { e.preventDefault(); openSection(); }));
        if (document.querySelector('.notification-dropdown') || document.querySelector('[data-ap-notifications-count]')) {
            pollUnread();
            setInterval(pollUnread, 15000);
            window.addEventListener('focus', pollUnread);
            document.addEventListener('visibilitychange', pollUnread);
        }
    }
    window.AskPearlsNotifications = { refreshBell, refreshDropdown, loadPage }; if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot); else boot();
})();

