(function () {
    "use strict";
    const root = document.querySelector('.ri-page[data-ap-page="recommendation-items"]');
    if (!root || root.dataset.initialized === "true") return;
    root.dataset.initialized = "true";
    const $ = id => root.querySelector("#" + id);
    const apiBase = "/Widget/Api";

    const storageKey = "askpearls.activeWidgetPublicKey";
    const select = $("riWidgetSelect"), tbody = $("riTableBody"), modal = $("riModal"), form = $("riForm");
    let widgets = [], items = [], versionNumber = "", selectedKey = "", editingId = null, busy = false;
    let loadSequence = 0, servedRequest = null;
    const antiforgeryToken = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value
        || document.querySelector('meta[name="request-verification-token"]')?.content
        || document.querySelector('meta[name="csrf-token"]')?.content || "";
    const headers = (write = false) => ({ Accept: "application/json", "Content-Type": "application/json", ...(write ? { "RequestVerificationToken": antiforgeryToken() } : {}) });
    const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[ c ]));
    const optionalText = value => String(value ?? "").trim() === "0" ? "" : String(value ?? "").trim();
    const validUrl = value => { try { const u = new URL(value); return /^https?:\/\//i.test(value) && !!u.hostname; } catch { return false; } };
    async function read (response) { const text = await response.text(); let data = {}; try { data = text ? JSON.parse(text) : {}; } catch { throw new Error("The API returned an unreadable response."); } if (!response.ok || data.success === false) throw new Error(data.message || `API request failed (HTTP ${ response.status }).`); return data; }
    function message (text, kind) { const node = $("riMessage"); node.textContent = text || ""; node.hidden = !text; node.className = "ri-message" + (kind ? " is-" + kind : ""); }
    function currentWidget () { return widgets.find(x => String(x.publicKey ?? x.PublicKey) === selectedKey); }
    function formatVersion (widget) {
        if (!widget) return "—"; const draft = widget.draftVersionNumber ?? widget.DraftVersionNumber; const live = widget.publishedVersionNumber ?? widget.PublishedVersionNumber; const current = widget.versionNumber ?? widget.VersionNumber;
        const status = String(widget.status ?? widget.Status ?? widget.widgetStatusCode ?? "").toLowerCase();
        const valid = x => x != null && /^[1-9]\d*$/.test(String(x));
        const liveText = valid(live) ? `Live v${ live }` : "";
        if (valid(draft)) return `Draft v${ draft }${ liveText ? ` · ${ liveText }` : "" }`;
        if (valid(live)) return liveText;
        if (valid(current)) return `${ status === "published" || status === "live" ? "Live" : "Draft" } v${ current }`;
        return "—";
    }
    function renderTable () {
        const query = $("riSearch").value.trim().toLowerCase(), filter = $("riStatusFilter").value;
        const shown = items.filter(x => (!query || [ x.name, x.key, x.description ].some(v => String(v || "").toLowerCase().includes(query))) && (filter === "all" || (filter === "active" ? x.active : !x.active)));
        $("riTotalCount").textContent = String(items.length); $("riActiveCount").textContent = String(items.filter(x => x.active).length);
        const paging = {rows: ":scope > tr:has([data-edit])", anchor: tbody.closest(".ri-table-wrap"), label: "Recommendations", context: JSON.stringify([selectedKey,query,filter])};
        if (!shown.length) { tbody.innerHTML = `<tr><td colspan="5" class="ri-empty">${ items.length ? "No recommendations match your search." : "No recommendations yet. Add the first recommendation item." }</td></tr>`; window.AskPearlsListPager?.sync(tbody,paging); return; }
        tbody.innerHTML = shown.map(x => `<tr><td><button type="button" class="ri-item-name ri-item-link" data-edit="${ esc(x.id) }">${ esc(x.name) }</button><span class="ri-item-sub">Recommendation outcome</span></td><td><code class="ri-key">${ esc(x.key) }</code></td><td>${ esc(optionalText(x.description) || "—") }</td><td class="ri-status-cell"><span class="ri-badge${ x.active ? "" : " inactive" }"><span class="ri-status-dot" aria-hidden="true"></span><span>${ x.active ? "Active" : "Inactive" }</span></span></td><td><div class="ri-row-actions"><button class="ri-button" type="button" data-edit="${ esc(x.id) }">Edit</button><button class="ri-button" type="button" data-toggle="${ esc(x.id) }">${ x.active ? "Deactivate" : "Activate" }</button></div></td></tr>`).join("");
        window.AskPearlsListPager?.sync(tbody,paging);
    }
    // Use the same event-based recommendation metric as Analytics & Activity.
    // This is a widget-wide last-30-days count, independent of draft edits.
    async function loadServedCount (key, sequence) {
        servedRequest?.abort();
        servedRequest = null;
        const target = $("riServedCount");
        target.textContent = "—";
        target.title = key ? "Loading recommendation displays…" : "Select a widget";
        if (!key) return;
        const controller = new AbortController();
        servedRequest = controller;
        try {
            // Size 10 is accepted by both the previous and updated Analytics API.
            // Only the aggregate is displayed here, not the returned activity page.
            const query = new URLSearchParams({ days: "30", widget: key, activityType: "all", activityPage: "1", activityPageSize: "10" });
            const data = await read(await fetch("/Analytics/Api/dashboard?" + query, {
                credentials: "same-origin", headers: { Accept: "application/json" },
                cache: "no-store", signal: controller.signal
            }));
            if (sequence !== loadSequence || key !== selectedKey || !root.isConnected) return;
            const widget = Array.isArray(data.widgets) && data.widgets.find(w => w.publicKey === key);
            const count = widget?.recommendations;
            if (!Number.isSafeInteger(count) || count < 0) throw new Error("Recommendation count unavailable.");
            target.textContent = count.toLocaleString();
            target.title = "Recommendation display events in the last 30 days";
        } catch (error) {
            if (sequence !== loadSequence || key !== selectedKey || !root.isConnected || error.name === "AbortError") return;
            target.textContent = "—";
            target.title = "Analytics unavailable. Reload or reselect the widget to try again.";
        } finally {
            if (servedRequest === controller) servedRequest = null;
        }
    }
    async function loadItems () {
        const widget = currentWidget();
        items = []; versionNumber = "";
        window.AskPearlsListPager?.suspend(tbody);
        AskPearlsWidgetVersion.update("riWidgetVersion", widget);
        $("riAddButton").disabled = !widget;
        const sequence = ++loadSequence;
        $("riUsedCount").textContent = "—"; $("riServedCount").textContent = "—";
        void loadServedCount(widget ? selectedKey : "", sequence);
        if (!widget) { renderTable(); return; }
        message("Loading recommendation items…");
        const data = await read(await fetch(`${ apiBase }/widgets/${ encodeURIComponent(selectedKey) }/draft/recommendations`, { headers: headers() }));
        if (sequence !== loadSequence) return;
        versionNumber = data.selectedVersionNumber || data.versionNumber || "";
        // The immutable identifier is the stable UI identity. The server
        // returns one canonical item per key even for legacy duplicate rows.
        items = (data.items || []).map((x, i) => ({ id: String(x.key ?? x.Key ?? x.id ?? x.Id ?? `rec-${ i }`), name: x.name ?? x.Name ?? "", key: x.key ?? x.Key ?? "", description: x.description ?? x.Description ?? "", imageUrl: x.imageUrl ?? x.ImageUrl ?? "", url: x.url ?? x.Url ?? "", ctaText: x.ctaText ?? x.CtaText ?? "", active: x.active ?? x.Active ?? true }));
        $("riUsedCount").textContent = String(data.usedInRulesCount ?? 0);
        const live = widget.publishedVersionNumber ?? widget.PublishedVersionNumber;
        AskPearlsWidgetVersion.update("riWidgetVersion", widget);
        renderTable();
        message(data.usedLiveFallback
            ? `The draft has no saved recommendation items yet. Showing ${ items.length } item${ items.length === 1 ? "" : "s" } from the live version.`
            : items.length
                ? `Loaded ${ items.length } recommendation item${ items.length === 1 ? "" : "s" } from the ${ data.status || "selected" } version.`
                : "No recommendation items are saved for this widget yet. Add an item and save it to the draft.");
    }
    async function loadWidgets () {
        select.disabled = true;
        select.innerHTML = '<option value="">Loading widgets…</option>';
        try {
            const data = await read(await fetch(`${ apiBase }/widgets`, { headers: headers(), credentials: "same-origin" }));
            widgets = data.widgets ?? data.items ?? [];
            select.innerHTML = '<option value="">-- Select a widget --</option>' +
                widgets.map(w => `<option value="${ esc(w.publicKey ?? w.PublicKey) }">${ esc(w.name ?? w.Name ?? "Untitled widget") }</option>`).join("");
            selectedKey = "";
            select.value = "";
            select.disabled = !widgets.length;
            $("riWidgetVersion").textContent = "—";
            $("riAddButton").disabled = true;
            renderTable();
            message(widgets.length ? "Select a widget to manage its recommendation items." : "No widgets available. Create a widget first.");
        } catch (error) {
            selectedKey = ""; widgets = []; items = [];
            select.innerHTML = '<option value="">Could not load widgets</option>';
            select.disabled = true;
            $("riWidgetVersion").textContent = "—";
            $("riAddButton").disabled = true;
            message(error.message + (error.message.includes("401") ? " Sign in again, then reload this page." : ""), "error");
            renderTable();
        }
    }
    async function saveSnapshot (nextItems) {
        if (!selectedKey) throw new Error("Select a widget first.");
        if (busy) return;
        busy = true; $("riSave").disabled = true; select.disabled = true; $("riAddButton").disabled = true;
        try {
            const data = await read(await fetch(`${ apiBase }/widgets/${ encodeURIComponent(selectedKey) }/draft/recommendations`, { method: "PUT", headers: headers(true), credentials: "same-origin", body: JSON.stringify({ items: nextItems.map(x => ({ name: x.name, key: x.key, description: x.description || "", imageUrl: x.imageUrl || null, url: x.url || null, ctaText: x.ctaText || null, active: !!x.active })) }) }));
            versionNumber = data.versionNumber || versionNumber;
            // Re-read canonical IDs and values returned by the DAL after a successful save.
            await loadItems();
            $("riTotalCount").textContent = String(items.length); $("riActiveCount").textContent = String(items.filter(x => x.active).length);
            $("riUsedCount").textContent = String(data.usedInRulesCount ?? $("riUsedCount").textContent ?? 0);
            renderTable();
            const widget = currentWidget(); if (widget) { widget.draftVersionNumber = versionNumber; widget.hasDraft = true; }
            AskPearlsWidgetVersion.update("riWidgetVersion", widget);
            message(`Draft v${ versionNumber } saved. The live version is unchanged until you publish it.`, "success");
        } finally { busy = false; $("riSave").disabled = false; select.disabled = !widgets.length; $("riAddButton").disabled = !selectedKey; }
    }
    function openModal (item) {
        editingId = item?.id ?? null; $("riModalTitle").textContent = item ? "Edit Recommendation" : "Add Recommendation";
        $("riName").value = item?.name || ""; $("riKey").value = item?.key || ""; $("riDescription").value = optionalText(item?.description);
        $("riKey").readOnly = !!item;
        $("riKey").title = item ? "The identifier cannot be changed after creation." : "";
        $("riSave").textContent = item ? "Update Recommendation" : "Save Recommendation";
        $("riImageUrl").value = optionalText(item?.imageUrl); $("riUrl").value = optionalText(item?.url); $("riCtaText").value = optionalText(item?.ctaText); $("riActive").checked = item ? !!item.active : true;
        for (const id of ["riDescription", "riImageUrl", "riUrl", "riCtaText"]) {
            $(id).required = !item;
            root.querySelector(`[data-required-for="${id}"]`).hidden = !!item;
        }
        $("riFormError").textContent = ""; modal.hidden = false; $("riName").focus();
    }
    function closeModal () { modal.hidden = true; editingId = null; $("riKey").readOnly = false; }
    $("riAddButton").addEventListener("click", () => { if (!selectedKey) { message("Select a widget first.", "error"); return; } openModal(null); }); $("riClose").addEventListener("click", closeModal); $("riCancel").addEventListener("click", closeModal);
    modal.addEventListener("click", e => { if (e.target === modal) closeModal(); });
    form.addEventListener("submit", async e => {
        e.preventDefault(); $("riFormError").textContent = "";
        const existing = editingId === null ? null : items.find(x => x.id === editingId);
        if (editingId !== null && !existing) { $("riFormError").textContent = "The selected recommendation no longer exists. Reload and try again."; return; }
        const item = {
            id: existing?.id || `new-${ Date.now() }`, name: $("riName").value.trim(),
            key: existing ? existing.key : $("riKey").value.trim(),
            description: $("riDescription").value.trim(), imageUrl: $("riImageUrl").value.trim(),
            url: $("riUrl").value.trim(), ctaText: $("riCtaText").value.trim(), active: $("riActive").checked
        };
        for (const field of ["description", "imageUrl", "url", "ctaText"]) item[field] = optionalText(item[field]);
        if (!item.name || item.name === "0" || (!existing && ![item.description, item.imageUrl, item.url, item.ctaText].every(Boolean))) {
            $("riFormError").textContent = "Enter all required recommendation fields."; return;
        }
        if ([item.imageUrl, item.url].some(v => v && !validUrl(v))) {
            $("riFormError").textContent = "Enter valid HTTP or HTTPS URLs."; return;
        }
        if (items.some(x => x.id !== item.id && x.key.toLowerCase() === item.key.toLowerCase())) {
            $("riFormError").textContent = "This identifier already exists in the selected widget."; return;
        }
        const next = existing ? items.map(x => x.id === existing.id ? item : x) : [ ...items, item ];
        try { await saveSnapshot(next); closeModal(); } catch (error) { $("riFormError").textContent = error.message; }
    });
    tbody.addEventListener("click", async e => {
        const edit = e.target.closest("[data-edit]"), toggle = e.target.closest("[data-toggle]");
        if (busy) return;
        if (edit) { const item = items.find(x => x.id === edit.dataset.edit); if (item) openModal(item); }
        if (toggle) { const id = toggle.dataset.toggle; const next = items.map(x => x.id === id ? { ...x, active: !x.active } : x); try { await saveSnapshot(next); } catch (error) { message(error.message, "error"); } }
    });
    $("riSearch").addEventListener("input", renderTable); $("riStatusFilter").addEventListener("change", renderTable);
    select.addEventListener("change", async () => {
        selectedKey = select.value;
        if (selectedKey) localStorage.setItem(storageKey, selectedKey);
        else localStorage.removeItem(storageKey);
        const sequence = loadSequence + 1;
        try { await loadItems(); } catch (error) { if (sequence !== loadSequence || !root.isConnected) return; message(error.message, "error"); items = []; renderTable(); }
    });
    root.querySelector("#riCreateWidget")?.addEventListener("click", () => {
        localStorage.setItem("askpearls.widgetBuilderMode", "create");
        localStorage.removeItem(storageKey);
    });
    loadWidgets();
})();

