(function () {
    "use strict";

    const root = document.querySelector('.page-widgets[data-ap-page="my-widgets"]');
    if (!root || root.dataset.widgetsInitialized === "true") return;
    root.dataset.widgetsInitialized = "true";

    // Same-origin authenticated Portal WidgetController proxy.
    // The Portal forwards the authenticated user's identity to the API.
    const apiBase = "/Widget/Api";
    const loading = root.querySelector("#widgetLoadingState");
    const error = root.querySelector("#widgetErrorState");
    const list = root.querySelector("#widgetInventoryList");
    const empty = root.querySelector("#widgetEmptyState");
    const select = root.querySelector("#activeWidgetSelect");
    const activeStatus = root.querySelector("#activeWidgetStatus");
    const activeVersion = root.querySelector("#activeWidgetVersion");
    const search = root.querySelector("#widgetSearch");
    const statusFilter = root.querySelector("#widgetStatusFilter");
    const counts = {
        all: root.querySelector("#widgetCountAll"),
        published: root.querySelector("#widgetCountPublished"),
        drafts: root.querySelector("#widgetCountDrafts")
    };
    let widgets = [];
    let selectedKey = "";

    function escapeHtml (value) {
        return String(value ?? "").replace(/[&<>"']/g, character => ({
            "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
        })[ character ]);
    }

    function value (item, camel, pascal) {
        return item[ camel ] ?? item[ pascal ];
    }

    function formatDate (raw) {
        if (!raw) return '<span class="widget-table-muted">—</span>';
        const date = new Date(raw);
        if (Number.isNaN(date.getTime())) return '<span class="widget-table-muted">—</span>';
        const absolute = new Intl.DateTimeFormat(undefined, { month: "short", day: "numeric", year: "numeric" }).format(date);
        const elapsed = Math.max(0, Date.now() - date.getTime());
        const minutes = Math.floor(elapsed / 60000);
        let relative = "just now";
        if (minutes >= 60) {
            const hours = Math.floor(minutes / 60);
            relative = hours < 24 ? `${ hours } ${ hours === 1 ? "hour" : "hours" } ago` : `${ Math.floor(hours / 24) } ${ Math.floor(hours / 24) === 1 ? "day" : "days" } ago`;
        } else if (minutes > 1) relative = `${ minutes } minutes ago`;
        return `<span>${ escapeHtml(absolute) }<small>${ escapeHtml(relative) }</small></span>`;
    }

    function isPositiveVersion (number) {
        const text = String(number ?? "").trim();
        return /^\d+$/.test(text) && Number(text) > 0;
    }

    function widgetStatus (widget) {
        // A pending draft is the current working status, even if an older version is live.
        if (widget.hasDraft) return "draft";
        if (widget.hasPublishedVersion) return "published";
        return "unpublished";
    }

    function versionLabel (widget) {
        const parts = [];
        if (widget.hasDraft && isPositiveVersion(widget.draftVersionNumber || widget.versionNumber))
            parts.push(`Draft v${ widget.draftVersionNumber || widget.versionNumber }`);
        if (widget.hasPublishedVersion && isPositiveVersion(widget.publishedVersionNumber))
            parts.push(`Live v${ widget.publishedVersionNumber }`);
        return parts.join(" · ") || "—";
    }

    function statusLabel (status) {
        return status === "published" ? "Published" : status === "draft" ? "Draft" : "Unpublished";
    }

    function render () {
        if (counts.all) counts.all.textContent = String(widgets.length);
        if (counts.published) counts.published.textContent = String(widgets.filter(widget => widget.hasPublishedVersion).length);
        if (counts.drafts) counts.drafts.textContent = String(widgets.filter(widget => widget.hasDraft).length);

        const current = widgets.find(widget => widget.publicKey === selectedKey);
        if (select) {
            select.innerHTML = widgets.length
                ? '<option value="">-- Select a widget --</option>' +
                widgets.map(widget => `<option value="${ escapeHtml(widget.publicKey) }">${ escapeHtml(widget.name) }</option>`).join("")
                : '<option value="">No widgets yet</option>';
            select.disabled = widgets.length === 0;
            // Never automatically select the first widget.
            select.value = current ? selectedKey : "";
        }
        const active = widgets.find(widget => widget.publicKey === selectedKey);

        if (activeVersion) {
            AskPearlsWidgetVersion.update("activeWidgetVersion", active);
        }

        if (activeStatus) {
            activeStatus.hidden = !active;
            activeStatus.classList.toggle("is-draft", active?.status === "draft");
            activeStatus.classList.toggle("is-unpublished", !!active && active.status !== "draft" && active.status !== "published");
            activeStatus.textContent = active ? statusLabel(active.status) : "";
        }

        const query = (search?.value || "").trim().toLowerCase();
        const filter = (statusFilter?.value || "all").toLowerCase();
        const filtered = widgets.filter(widget => {
            const matchesQuery = !query || [ widget.name, widget.description, widget.publicKey ]
                .some(part => String(part || "").toLowerCase().includes(query));
            return matchesQuery && (filter === "all" || (filter === "draft" ? widget.hasDraft : widget.hasPublishedVersion));
        });
        const tableHeading = '<div class="widget-table-heading" aria-hidden="true"><span>Name</span><span>Status</span><span>Version</span><span>Actions</span></div>';
        list.innerHTML = tableHeading + filtered.map(widget => {
            const isSelected = widget.publicKey === selectedKey;
            const publishDisabled = !widget.hasDraft;
            const description = widget.description || "Decision experience";
            // The table displays only the current working version (as on Dashboard).
            // Draft takes precedence over an older published version.
            const currentVersion = widget.hasDraft
                ? (isPositiveVersion(widget.draftVersionNumber) ? widget.draftVersionNumber : widget.versionNumber)
                : widget.hasPublishedVersion
                    ? widget.publishedVersionNumber
                    : widget.versionNumber;
            const versionText = isPositiveVersion(currentVersion)
                ? `v${ escapeHtml(String(currentVersion).trim()) }`
                : "—";
            const status = widgetStatus(widget);
            const statusBadge = status === "draft"
                ? '<span class="widget-status-badge is-draft">Draft</span>'
                : status === "published"
                    ? '<span class="widget-status-badge is-published">Published</span>'
                    : '<span class="widget-status-badge is-unpublished">Unpublished</span>';
            return `<div class="widget-table-row${ isSelected ? " is-selected" : "" }" data-widget-row="${ escapeHtml(widget.publicKey) }">
                <div class="widget-table-name"><span class="widget-row-icon" aria-hidden="true"><i class="bi bi-window-stack"></i></span><a class="widget-row-copy widget-workspace-link" href="#" data-page="widget-builder" data-widget-open="${ escapeHtml(widget.publicKey) }"><strong>${ escapeHtml(widget.name) }</strong><small>${ escapeHtml(description) }</small></a></div>
                <div class="widget-table-cell" data-label="Status"><div class="widget-status-version">${ statusBadge }</div></div>
                <div class="widget-table-cell widget-table-version-cell" data-label="Version"><span class="widget-table-version-value">${ versionText }</span></div>
                <div class="widget-table-actions" data-label="Actions">
                    <a class="btn btn-outline-success btn-sm${ publishDisabled ? " disabled" : "" }" href="#" ${ publishDisabled ? 'aria-disabled="true" tabindex="-1" title="This widget has no unpublished draft"' : `data-page="publish-embed" data-widget-public-key="${ escapeHtml(widget.publicKey) }"` }><i class="bi bi-send me-1" aria-hidden="true"></i>Publish</a>
                    <div class="dropdown"><button class="btn btn-icon btn-sm" type="button" data-bs-toggle="dropdown" aria-expanded="false" aria-label="More actions for ${ escapeHtml(widget.name) }"><i class="bi bi-three-dots" aria-hidden="true"></i></button><ul class="dropdown-menu dropdown-menu-end"><li><button class="dropdown-item" type="button" data-copy-widget-key="${ escapeHtml(widget.publicKey) }">Copy widget key</button></li></ul></div>
                </div>
            </div>`;
        }).join("");

        const hasWidgets = filtered.length > 0;
        list.hidden = !hasWidgets;
        empty.hidden = hasWidgets;
        window.AskPearlsListPager?.sync(list, {
            rows: ":scope > .widget-table-row", label: "Widgets",
            context: JSON.stringify([query, filter])
        });
        if (!hasWidgets && widgets.length > 0) {
            const title = empty.querySelector("h3");
            const message = empty.querySelector("#widgetEmptyMessage");
            if (title) title.textContent = "No matching widgets";
            if (message) message.textContent = "No widgets match your search or selected status. Update the filters and try again.";
            const createLink = empty.querySelector(".ap-widget-builder-link");
            if (createLink) createLink.hidden = true;
        } else {
            const title = empty.querySelector("h3");
            const message = empty.querySelector("#widgetEmptyMessage");
            if (title) title.textContent = "No widgets to display yet";
            if (message) message.textContent = "Create your first widget to start building a guided decision experience for your visitors.";
            const createLink = empty.querySelector(".ap-widget-builder-link");
            if (createLink) createLink.hidden = false;
        }
    }

    async function loadWidgets () {
        loading.hidden = false;
        error.hidden = true;
        list.hidden = true;
        window.AskPearlsListPager?.suspend(list);
        empty.hidden = true;
        try {
            const response = await fetch(`${ apiBase }/widgets`, {
                method: "GET",
                credentials: "same-origin",
                cache: "no-store",
                redirect: "manual",
                headers: {
                    "Accept": "application/json",
                    "X-Requested-With": "XMLHttpRequest"
                }
            });
            if (response.type === "opaqueredirect" || response.status === 401 || response.status === 403) {
                throw new Error("Your Portal session has expired. Please sign in again.");
            }
            const contentType = response.headers.get("content-type") || "";
            if (!contentType.includes("json")) {
                throw new Error("The Portal returned an unexpected response. Check your login and Widget API configuration.");
            }
            const body = await response.json();
            if (!response.ok || body?.success === false) {
                throw new Error(body?.message || body?.detail || body?.title || `Widget inventory failed (HTTP ${ response.status }).`);
            }
            const payload = body?.data ?? body?.result ?? body;
            const records = Array.isArray(payload) ? payload :
                Array.isArray(payload?.widgets) ? payload.widgets :
                    Array.isArray(payload?.items) ? payload.items : [];
            if (!Array.isArray(payload) && !Array.isArray(payload?.widgets) &&
                !Array.isArray(payload?.items)) {
                throw new Error("Unexpected widget list response format from Portal API.");
            }
            widgets = records.map(item => ({
                publicKey: String(value(item, "publicKey", "PublicKey") || ""),
                name: String(value(item, "name", "Name") || "Untitled widget"),
                description: String(value(item, "description", "Description") || ""),
                status: String(value(item, "status", "Status") || "draft").toLowerCase(),
                versionNumber: String(value(item, "versionNumber", "VersionNumber") || ""),
                draftVersionNumber: String(value(item, "draftVersionNumber", "DraftVersionNumber") || ""),
                publishedVersionNumber: String(value(item, "publishedVersionNumber", "PublishedVersionNumber") || ""),
                hasDraft: Boolean(value(item, "hasDraft", "HasDraft") ?? String(value(item, "status", "Status") || "").toLowerCase() === "draft"),
                hasPublishedVersion: Boolean(value(item, "hasPublishedVersion", "HasPublishedVersion") ?? String(value(item, "status", "Status") || "").toLowerCase() === "published"),
                updatedAt: value(item, "updatedAt", "UpdatedAtUtc") || value(item, "updatedAtUtc", "UpdatedAtUtc"),
                questionCount: value(item, "questionCount", "QuestionCount"),
                recommendationCount: value(item, "recommendationCount", "RecommendationCount")
            })).filter(widget => widget.publicKey).map(widget => {
                widget.hasPublishedVersion = isPositiveVersion(widget.publishedVersionNumber) &&
                    widget.hasPublishedVersion;
                widget.hasDraft = widget.hasDraft &&
                    isPositiveVersion(widget.draftVersionNumber || widget.versionNumber);
                widget.status = widgetStatus(widget);
                return widget;
            });
            // On every fresh visit to My Widgets, start with no selection.
            // Keep the shared activeWidgetPublicKey storage intact for other pages;
            // only a deliberate selection here will update it.
            selectedKey = "";
            const help = root.querySelector("#activeWidgetMessage");
            if (help) help.textContent = widgets.length
                ? "Choose the widget you want to manage."
                : "No widgets yet. Create your first widget below.";
            loading.hidden = true;
            render();
        } catch (exception) {
            loading.hidden = true;
            error.hidden = false;
            widgets = [];
            if (select) {
                select.innerHTML = '<option value="">Unable to load widgets</option>';
                select.disabled = true;
            }
            if (activeVersion) activeVersion.textContent = "—";
            for (const counter of Object.values(counts)) {
                if (counter) counter.textContent = "—";
            }
            const help = root.querySelector("#activeWidgetMessage");
            if (help) help.textContent = "Widget list could not be loaded.";
            const message = error.querySelector("span");
            if (message) message.textContent = exception.message || "We couldn't load your widgets.";
            console.error("My Widgets: Portal request failed", exception);
        }
    }

    select?.addEventListener("change", () => {
        selectedKey = select.value;
        if (selectedKey) {
            try { window.localStorage.setItem("askpearls.activeWidgetPublicKey", selectedKey); } catch { }
        }
        // A deliberate selector change must reveal the selected row even when
        // it is on another pagination page. Keep normal browsing unchanged.
        const active = widgets.find(widget => widget.publicKey === selectedKey);
        if (active) {
            const query = (search?.value || "").trim().toLowerCase();
            const filter = (statusFilter?.value || "all").toLowerCase();
            if (search && query && ![active.name, active.description, active.publicKey]
                .some(part => String(part || "").toLowerCase().includes(query))) {
                search.value = "";
            }
            if (statusFilter && filter !== "all" &&
                !(filter === "draft" ? active.hasDraft : active.hasPublishedVersion)) {
                statusFilter.value = "all";
            }
        }
        render();
        if (!active) return;
        const row = Array.from(list.querySelectorAll(":scope > .widget-table-row"))
            .find(item => item.dataset.widgetRow === selectedKey);
        if (row) {
            window.AskPearlsListPager?.reveal(list, row);
            const reduceMotion = window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;
            row.scrollIntoView({ behavior: reduceMotion ? "auto" : "smooth", block: "nearest" });
        }
    });
    search?.addEventListener("input", render);
    statusFilter?.addEventListener("change", render);
    list?.addEventListener("click", event => {
        const createLink = event.target.closest(".ap-widget-builder-link");
        if (createLink) {
            window.localStorage.setItem("askpearls.widgetBuilderMode", "create");
            return;
        }
        const openLink = event.target.closest("[data-widget-open]");
        if (openLink) {
            window.localStorage.setItem("askpearls.widgetBuilderMode", "edit");
            selectedKey = openLink.dataset.widgetOpen;
            window.localStorage.setItem("askpearls.activeWidgetPublicKey", selectedKey);
            return;
        }
        const row = event.target.closest("[data-widget-row]");
        if (row && !event.target.closest("a,button")) {
            window.localStorage.setItem("askpearls.widgetBuilderMode", "edit");
            selectedKey = row.dataset.widgetRow;
            window.localStorage.setItem("askpearls.activeWidgetPublicKey", selectedKey);
            render();
        }
        const copyButton = event.target.closest("[data-copy-widget-key]");
        if (copyButton) navigator.clipboard?.writeText(copyButton.dataset.copyWidgetKey);
    });
    root.querySelector("#widgetRetry")?.addEventListener("click", loadWidgets);
    root.addEventListener("click", event => {
        if (event.target.closest(".ap-widget-builder-link")) {
            window.localStorage.setItem("askpearls.widgetBuilderMode", "create");
        }
    });
    loadWidgets();
})();


