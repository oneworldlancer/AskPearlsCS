
(function () {
    "use strict";

    const root = document.querySelector(
        ".page-widget-builder[data-ap-page='widget-builder']"
    );

    if (!root || root.dataset.wbInitialized === "true") return;
    root.dataset.wbInitialized = "true";

    const $ = id => root.querySelector("#" + id);

    const el = {
        message: $("wbApiMessage"),
        apiNote: $("wbApiNote"),
        indicator: $("wbDraftIndicator"),
        save: $("wbSaveButton"),
        saveBottom: $("wbSaveBottomButton"),
        previewButton: $("wbPreviewButton"),
        pageTitle: $("wbPageTitle"),
        pageDescription: $("wbPageDescription"),
        select: $("wbWidgetSelect"),
        createButton: $("wbCreateWidgetButton"),
        version: $("wbWidgetVersion"),
        name: $("wbWidgetName"),
        type: $("wbWidgetType"),
        website: $("wbWebsite"),
        title: $("wbWidgetTitle"),
        description: $("wbWidgetDescription"),
        primary: $("wbPrimaryColor"),
        colorValue: $("wbColorValue"),
        buttonText: $("wbButtonText"),
        corners: $("wbCornerStyle"),
        position: $("wbWidgetPosition"),
        showTitle: $("wbShowTitle"),
        showDescription: $("wbShowDescription"),
        showIntroduction: $("wbShowIntroduction"),
        previous: $("wbPreviousButton"),
        next: $("wbNextButton"),
        previewStage: $("wbPreviewStage"),
        previewWidget: $("wbPreviewWidget"),
        previewTitle: $("wbPreviewTitle"),
        previewDescription: $("wbPreviewDescription"),
        previewPrimary: $("wbPreviewPrimary"),
        previewAssistantIcon: $("wbPreviewAssistantIcon"),
        previewHeaderTitle: $("wbPreviewHeaderTitle"),
        previewCompanyName: $("wbPreviewCompanyName"),
        previewCompanyLogo: $("wbPreviewCompanyLogo"),
        previewFooter: $("wbPreviewFooter")
    };

    // Keep existing controls below the workspace in normal flow, preserving IDs and handlers.
    // Do not overlay the live preview or wizard fields while scrolling.
    const bottomActions = document.createElement("div");
    bottomActions.className = "ap-bottom-save-actions";
    bottomActions.style.cssText = 'position:static;display:flex;align-items:center;justify-content:flex-end;flex-wrap:wrap;gap:10px;padding:12px 16px;margin-top:20px;border:1px solid var(--ap-border,var(--bs-border-color,#dce9e2));border-radius:12px;background:var(--ap-card-bg,var(--bs-body-bg,#fff));box-shadow:0 -4px 16px rgba(0,0,0,.08);';
    [el.indicator, el.previewButton, el.save].filter(Boolean).forEach(node => bottomActions.appendChild(node));
    if (el.saveBottom) el.saveBottom.hidden = true;
    root.appendChild(bottomActions);

    const API_ROOT = "/Widget/Api";
    const STORAGE_KEY = "askpearls.activeWidgetPublicKey";
    const STORAGE_MODE = "askpearls.widgetBuilderMode";

    const route = new URLSearchParams(window.location.search);
    const routeMode = (
        route.get("mode") || route.get("action") || ""
    ).toLowerCase();

    const routeKey =
        route.get("publicKey") ||
        route.get("widgetPublicKey") ||
        route.get("widget") || "";

    const steps = [ "basics", "appearance", "behavior" ];

    const state = {
        widgets: [],
        key: "",
        creating: false,
        busy: false,
        dirty: false,
        savedSnapshot: null,
        configurationReady: false,
        step: 0,
        loadedDesign: null
    };

    const tabs = Array.from(root.querySelectorAll("[data-wb-tab]"));
    const panels = Array.from(root.querySelectorAll("[data-wb-panel]"));

    // =====================================================
    // UTILITIES
    // =====================================================

    function value (element, fallback = "") {
        if (!element) return fallback;
        if (element.type === "checkbox") return element.checked;
        return typeof element.value === "string"
            ? element.value.trim() : fallback;
    }

    function setValue (element, newValue) {
        if (!element || newValue === undefined || newValue === null) return;
        if (element.type === "checkbox") {
            element.checked = Boolean(newValue);
        } else {
            element.value = String(newValue);
        }
    }

    function field (object, camel, pascal) {
        if (!object) return undefined;
        return object[ camel ] !== undefined
            ? object[ camel ] : object[ pascal ];
    }

    function storageGet (key) {
        try {
            return localStorage.getItem(key) || "";
        } catch {
            return "";
        }
    }

    function storageSet (key, val) {
        try {
            if (val) localStorage.setItem(key, val);
            else localStorage.removeItem(key);
        } catch {
            // Storage is optional.
        }
    }

    function message (text, error = false) {
        if (!el.message) return;
        el.message.textContent = text || "";
        el.message.hidden = !text;
        el.message.classList.toggle("is-error", error);
        el.message.classList.toggle(
            "is-success", Boolean(text) && !error
        );
    }

    function setIndicator (text, saved = false) {
        if (!el.indicator) return;
        el.indicator.textContent = text;
        el.indicator.classList.toggle("is-saved", saved);
    }

    function updateSaveButton () {
        updateActionBar();
        [ el.save, el.saveBottom ].filter(Boolean).forEach(button => {
            button.disabled = state.busy || !state.dirty ||
                (!state.creating && (!state.key || !state.configurationReady));
            button.setAttribute("aria-busy", String(state.busy));

            const icon = button.querySelector("i");
            button.replaceChildren();
            if (icon) button.appendChild(icon);

            button.append(document.createTextNode(
                state.busy ? " Saving..." : " Save Draft"
            ));
        });
    }

    let actionBar = null;
    let widgetQuota = null;
    let justCreated = false;
    let previousKey = "";
    let quotaRequest = 0;

    function quotaReached () {
        return widgetQuota?.limit != null && Number(widgetQuota.used) >= Number(widgetQuota.limit);
    }

    function updateActionBar () {
        const mode = state.creating ? "creating" : quotaReached() ? "limit" :
            state.dirty ? "dirty" : justCreated ? "saved" : state.key ? "selected" : "empty";
        actionBar?.render(mode, state.busy);
    }

    async function refreshActionQuota () {
        const request = ++quotaRequest;
        try {
            const quota = await window.AskPearlsWidgetActionBar?.getWidgetQuota();
            if (root.isConnected && request === quotaRequest && quota) {
                widgetQuota = quota;
                updateActionBar();
            }
        } catch (error) {
            console.warn("Widget action quota refresh failed:", error);
        }
    }

    async function allowDiscard () {
        if (!state.dirty) return true;
        const action = await window.AskPearlsUI.confirm({title:"Unsaved widget changes",message:"Save your draft before continuing, or discard your changes.",actions:[{id:"save",label:"Save Draft & Continue"},{id:"discard",label:"Discard Changes"},{id:"cancel",label:"Keep Editing"}]});
        if (action === "save") { await saveDraft(); return !state.dirty && !state.busy; }
        return action === "discard";
    }
    root.askPearlsCanLeave = async () => !state.busy && await allowDiscard();

    async function handleWidgetAction (mode) {
        if (state.busy) return;
        if (mode !== "creating" && mode !== "limit" && !await window.AskPearlsUI.guardWidget()) return;
        if (mode === "limit") {
            await window.loadPortalSection("subscription-plans");
            return;
        }
        if (!await allowDiscard()) return;
        if (!root.isConnected || state.busy) return;
        if (mode === "creating") {
            if (!state.creating) return; // Save & Continue already completed creation.
            const key = previousKey;
            previousKey = "";
            justCreated = false;
            selectionMode();
            if (key) await selectWidget(key);
            return;
        }
        if (!await window.AskPearlsUI.guardWidget() || !root.isConnected) return;
        previousKey = state.key;
        justCreated = false;
        createMode();
        root.scrollIntoView({ behavior: "smooth", block: "start" });
    }

    const lockedInputs = new Map();

    function setBusy (busy) {
        if (busy) {
            root.querySelectorAll("input, select, textarea, button[data-wb-tab]").forEach(input => {
                if (input.type === "hidden" || input === el.select) return;
                if (!lockedInputs.has(input)) lockedInputs.set(input, input.disabled);
                input.disabled = true;
            });
        } else {
            lockedInputs.forEach((disabled, input) => { input.disabled = disabled; });
            lockedInputs.clear();
        }
        state.busy = Boolean(busy);
        applyBrandingLocks();
        updateSaveButton();

        if (el.select) {
            el.select.disabled =
                state.busy ||
                state.creating ||
                state.widgets.length === 0;
        }
    }

    function antiForgeryToken () {
        return root.querySelector(
            'input[name="__RequestVerificationToken"]'
        )?.value || document.querySelector(
            'input[name="__RequestVerificationToken"]'
        )?.value || "";
    }

    function apiError (data, fallback) {
        if (!data) return fallback;
        if (typeof data === "string") return data || fallback;

        if (data.errors && typeof data.errors === "object") {
            const errors = Object.values(data.errors).flat().filter(Boolean);
            if (errors.length) return errors.join(" ");
        }

        return data.message || data.detail ||
            data.title || data.error || fallback;
    }

    // =====================================================
    // PORTAL API
    // =====================================================

    async function portalRequest (path, options = {}) {
        const method = (options.method || "GET").toUpperCase();

        const headers = new Headers({
            Accept: "application/json",
            "X-Requested-With": "XMLHttpRequest"
        });

        if (![ "GET", "HEAD" ].includes(method)) {
            const token = antiForgeryToken();

            if (!token) {
                throw new Error(
                    "Anti-forgery token is missing. Refresh the Portal page."
                );
            }

            headers.set("RequestVerificationToken", token);
        }

        if (options.body !== undefined) {
            headers.set("Content-Type", "application/json");
        }

        const response = await fetch(
            API_ROOT + "/" + path.replace(/^\/+/, ""),
            {
                method,
                credentials: "same-origin",
                cache: "no-store",
                redirect: "manual",
                headers,
                body: options.body === undefined
                    ? undefined : JSON.stringify(options.body)
            }
        );

        if (
            response.type === "opaqueredirect" ||
            (response.status >= 300 && response.status < 400)
        ) {
            throw new Error(
                "Your session may have expired. Please sign in again."
            );
        }

        if (response.status === 401) {
            throw new Error("Your login session has expired.");
        }

        if (response.status === 403) {
            throw new Error("Access denied to this widget.");
        }

        const contentType = (
            response.headers.get("content-type") || ""
        ).toLowerCase();

        const raw = await response.text();
        let data = null;

        if (raw) {
            if (!contentType.includes("json")) {
                throw new Error(
                    "Expected JSON, received " +
                    (contentType || "unknown content type")
                );
            }

            try {
                data = JSON.parse(raw);
            } catch {
                throw new Error("The API returned invalid JSON.");
            }
        }

        if (!response.ok || data?.success === false) {
            const error = new Error(apiError(
                data, "API request failed: HTTP " + response.status
            ));
            error.status = response.status;
            error.body = data;
            error.code = data?.code || null;
            throw error;
        }

        return data;
    }

    function normalizeWidgets (result) {
        if (Array.isArray(result)) return result;

        const list =
            result?.widgets ??
            result?.data?.widgets ??
            result?.data ??
            result?.items;

        if (Array.isArray(list)) return list;

        throw new Error("The API returned an invalid widget list.");
    }

    function publicKey (widget) {
        return String(
            field(widget, "publicKey", "PublicKey") ||
            field(widget, "widgetPublicKey", "WidgetPublicKey") ||
            ""
        );
    }

    function widgetName (widget) {
        return String(
            field(widget, "name", "Name") ||
            field(widget, "widgetName", "WidgetName") ||
            "Untitled Widget"
        );
    }

    // =====================================================
    // GLOBAL WIDGET VERSION HELPER
    // =====================================================

    function updateWidgetVersion (widget) {
        if (!el.version) return;

        if (!widget) {
            el.version.textContent = "—";
            return;
        }

        if (!window.AskPearlsWidgetVersion?.update) {
            console.error(
                "app_widget_version_helper.js must load before Widget Builder."
            );
            return;
        }

        window.AskPearlsWidgetVersion.update(
            "wbWidgetVersion",
            widget
        );
    }

    function selectedWidget () {
        return state.widgets.find(
            item => publicKey(item) === state.key
        ) || null;
    }

    function syncDraftVersion (widget, version) {
        if (
            !widget ||
            version === undefined ||
            version === null ||
            version === ""
        ) return;

        widget.draftVersionNumber = version;
        widget.hasDraft = true;
    }

    // =====================================================
    // WIDGET SELECTOR
    // =====================================================

    function renderWidgetOptions () {
        if (!el.select) return;

        el.select.replaceChildren();

        if (state.creating) {
            el.select.add(new Option("NEW Widget", ""));
            el.select.value = "";
            el.select.disabled = true;
            return;
        }

        el.select.add(new Option("-- Select a widget --", ""));

        state.widgets.forEach(widget => {
            const key = publicKey(widget);
            if (!key) return;
            el.select.add(new Option(widgetName(widget), key));
        });

        const exists = state.widgets.some(
            widget => publicKey(widget) === state.key
        );

        el.select.value = exists ? state.key : "";
        el.select.disabled = state.busy || state.widgets.length === 0;
    }

    // =====================================================
    // THEME AND DESIGN
    // =====================================================

    function theme () {
        return root.querySelector(
            'input[name="wbTheme"]:checked'
        )?.value || "light";
    }

    function setTheme (newTheme) {
        const selected = [ "light", "dark", "custom" ].includes(newTheme)
            ? newTheme : "light";

        const radio = root.querySelector(
            'input[name="wbTheme"][value="' + selected + '"]'
        );

        if (radio) radio.checked = true;
    }

    // Custom palette controls are scoped to this builder instance.
    function installCustomColors () {
        if (!el.primary || el.customColors) return;
        const group = document.createElement("div");
        group.style.cssText = "margin:16px 0;display:grid;gap:12px";
        group.hidden = true;
        for (const [key, labelText, initial] of [
            ["customBackground", "Background color", "#ffffff"],
            ["customText", "Text color", "#16352b"]
        ]) {
            const label = document.createElement("label");
            label.style.cssText = "display:flex;align-items:center;gap:12px;flex-wrap:wrap";
            const title = document.createElement("span");
            title.textContent = labelText;
            title.style.flexBasis = "100%";
            const input = document.createElement("input");
            input.type = "color";
            input.value = initial;
            input.style.cssText = "width:56px;height:42px;cursor:pointer";
            const hex = document.createElement("span");
            label.append(title, input, hex);
            group.append(label);
            el[key] = input;
            el[key + "Hex"] = hex;
        }
        const panel = el.primary.closest("[data-wb-panel]");
        let anchor = el.buttonText;
        if (panel && anchor && panel.contains(anchor)) {
            while (anchor.parentElement !== panel && anchor.parentElement) {
                anchor = anchor.parentElement;
            }
            panel.insertBefore(group, anchor);
        } else {
            el.primary.parentElement.insertAdjacentElement("afterend", group);
        }
        el.customColors = group;
    }

    function setCustomColors (source) {
        for (const [key, camel, pascal, fallback] of [
            ["customBackground", "background", "Background", "#ffffff"],
            ["customText", "text", "Text", "#16352b"]
        ]) {
            const color = field(source || {}, camel, pascal);
            setValue(el[key], /^#[0-9a-f]{6}$/i.test(color || "") ? color : fallback);
        }
    }

    const brandingKeys = ["brandName", "headerTitle", "logoUrl", "brandIcon", "footer", "hideAskPearlsBranding"];
    let brandingAllowed = false;
    let brandingReady = false;
    const optional = v => typeof v === "string" && v.trim() !== "0" ? v.trim() : "";
    const brandingDefaults = {brandName:"", headerTitle:"AskPearls Assistant", logoUrl:"", brandIcon:"stars", footer:"Powered by AskPearls", hideAskPearlsBranding:false};
    function installBranding () {
        const panel = el.primary?.closest("[data-wb-panel]");
        if (!panel || el.font) return;

        function createField (key, labelText, type, choices, max) {
            const field = document.createElement("div");
            const label = document.createElement("label");
            const input = document.createElement(type === "select" ? "select" : "input");

            input.id = "wbBranding_" + key;
            label.htmlFor = input.id;
            label.textContent = labelText;

            if (type === "checkbox") {
                field.className = "form-check mb-0";
                input.type = "checkbox";
                input.className = "form-check-input";
                label.className = "form-check-label";
                field.append(input, label);
            } else {
                field.className = "mb-3";
                label.className = "form-label fw-semibold";
                input.className = type === "select" ? "form-select" : "form-control";

                if (type === "select") {
                    choices.forEach(([v, t]) => input.add(new Option(t, v)));
                } else {
                    input.type = type;
                }

                if (max) input.maxLength = max;
                field.append(label, input);
            }

            el[key] = input;
            input.addEventListener("input", markDirty);
            input.addEventListener("change", markDirty);
            return field;
        }

        // Font is a standard appearance setting on every plan.
        const fontField = createField("font", "Font", "select", [
            ["system", "System"],
            ["Inter, Arial, sans-serif", "Inter"],
            ["Arial, sans-serif", "Arial"],
            ["Georgia, serif", "Georgia"],
            ["Verdana, sans-serif", "Verdana"]
        ]);

        const fontNote = document.createElement("div");
        fontNote.id = "wbFontNote";
        fontNote.className = "small text-muted mt-1";
        fontNote.textContent = "Available on all plans.";
        fontField.append(fontNote);
        el.font.setAttribute("aria-describedby", fontNote.id);

        // Keep paid branding visually distinct from standard appearance.
        const group = document.createElement("div");
        group.className = "border rounded-3 p-3 mt-4 mb-3";
        group.style.minWidth = "0";
        group.setAttribute("role", "group");
        group.setAttribute("aria-labelledby", "wbBrandingHeading");
        group.setAttribute("aria-describedby", "wbBrandingNote");

        const headingRow = document.createElement("div");
        headingRow.className = "d-flex align-items-center flex-wrap gap-2 mb-2";

        const heading = document.createElement("h3");
        heading.id = "wbBrandingHeading";
        heading.className = "h6 fw-bold mb-0";
        heading.textContent = "Widget Branding";

        const planBadge = document.createElement("span");
        planBadge.className = "badge rounded-pill text-bg-secondary text-wrap";
        planBadge.textContent = "Professional & Premium";

        headingRow.append(heading, planBadge);
        group.append(headingRow);

        const note = document.createElement("p");
        note.id = "wbBrandingNote";
        note.className = "small text-muted mb-3";
        group.append(note);
        el.brandingNote = note;

        for (const [key, labelText, type, choices, max] of [
            ["brandName", "Company name", "text", null, 100],
            ["headerTitle", "Assistant header title", "text", null, 80],
            ["logoUrl", "Company logo (HTTPS URL)", "url", null, 2048],
            ["brandIcon", "Assistant icon", "select", [
                ["stars", "Stars"], ["building", "Building"],
                ["chat", "Chat"], ["robot", "Robot"]
            ]],
            ["footer", "Custom footer text", "text", null, 80],
            ["hideAskPearlsBranding", "Remove Powered by AskPearls", "checkbox"]
        ]) {
            group.append(createField(key, labelText, type, choices, max));
        }

        panel.append(fontField, group);
        resetBranding(null);
        applyBrandingLocks();
    }
    function resetBranding(source) {
        for (const key of brandingKeys) {
            const v=field(source,key,key[0].toUpperCase()+key.slice(1));
            setValue(el[key], key === "hideAskPearlsBranding" ? v === true : optional(v) || (v === undefined ? brandingDefaults[key] : key === "headerTitle" || key === "brandIcon" ? brandingDefaults[key] : ""));
        }
        const font=field(source,"font","Font");
        setValue(el.font, Array.from(el.font?.options || []).some(o=>o.value===font) ? font : "Inter, Arial, sans-serif");
    }
    function applyBrandingLocks() {
        for (const key of brandingKeys) if(el[key]) el[key].disabled=state.busy || !brandingAllowed;
        if (el.brandingNote) el.brandingNote.textContent = !brandingReady ? "Branding permissions unavailable. Reopen the builder to retry." : brandingAllowed ? "Included in your plan. Customize your assistant identity and footer." : "Upgrade to Professional or Premium to customize branding. Powered by AskPearls is required on your plan.";
    }
    async function refreshBrandingPermissions() {
        brandingReady=false; brandingAllowed=false; applyBrandingLocks();
        try {
            const p=await portalRequest("widgets/branding-permissions");
            brandingAllowed=["companyName","companyLogo","customAssistantIcon","customFooterText","removeAskPearlsBranding"].every(k=>p[k]===true);
            brandingReady=true;
        } catch(error) { console.warn("Branding permissions unavailable",error); }
        applyBrandingLocks(); updatePreview();
    }
    function resolveWidgetPalette(s) {
        return s.theme === "dark" ? {background:"#15231E", text:"#E7F0EC"}
            : s.theme === "light" ? {background:"#FFFFFF", text:"#17212B"}
            : {background:s.background, text:s.text};
    }
    function currentSettings () {
        const selectedTheme = theme();
        const background = value(el.customBackground, "#ffffff");
        const text = value(el.customText, "#17212B");

        return {
            ...(state.loadedDesign || {}),
            primary: value(el.primary, "#16a085"),
            background,
            text,
            font: value(el.font, "Inter, Arial, sans-serif") || "Inter, Arial, sans-serif",
            fontSize: field(state.loadedDesign || {}, "fontSize", "FontSize") ?? 16,
            radius: field(state.loadedDesign || {}, "radius", "Radius") ?? 16,
            shadow: field(state.loadedDesign || {}, "shadow", "Shadow") ?? true,
            width: field(state.loadedDesign || {}, "width", "Width") ?? 420,
            position: value(el.position, "bottom-right"),
            buttonShape: value(el.corners, "rounded") === "soft"
                ? "rounded" : value(el.corners, "rounded"),
            heading: value(el.title),
            description: value(el.description),
            buttonText: value(el.buttonText, "Get Started"),
            ...brandingDefaults,
            ...(brandingAllowed ? Object.fromEntries(brandingKeys.map(k=>[k, k === "hideAskPearlsBranding" ? value(el[k],false) : optional(value(el[k],brandingDefaults[k]))])) : {}),
            logoDataUrl: field(state.loadedDesign || {}, "logoDataUrl", "LogoDataUrl") || "",
            theme: selectedTheme,
            showTitle: value(el.showTitle, true),
            showDescription: value(el.showDescription, true),
            showIntroduction: value(el.showIntroduction, true)
        };
    }

    function updatePreview () {
        const raw = currentSettings();
        const settings = {...raw, ...resolveWidgetPalette(raw)};
        if (el.customColors) {
            el.customColors.hidden = settings.theme !== "custom";
            el.customColors.style.display = settings.theme === "custom" ? "grid" : "none";
            el.customBackgroundHex.textContent = el.customBackground.value;
            el.customTextHex.textContent = el.customText.value;
        }

        if (el.previewTitle) {
            el.previewTitle.textContent =
                settings.heading || "Your widget title";
            el.previewTitle.hidden = !settings.showTitle;
        }

        if (el.previewDescription) {
            el.previewDescription.textContent =
                optional(settings.description);
            el.previewDescription.hidden = !settings.showDescription || !optional(settings.description);
        }

        if (el.previewPrimary) {
            el.previewPrimary.textContent =
                settings.buttonText || "Get Started";
            el.previewPrimary.style.backgroundColor = settings.primary;
            el.previewPrimary.style.borderColor = settings.primary;
        }

        if (el.colorValue) {
            el.colorValue.textContent = settings.primary;
        }

        if (el.previewHeaderTitle) {
            el.previewHeaderTitle.textContent =
                settings.headerTitle || "AskPearls Assistant";
        }

        if (el.previewCompanyName) {
            el.previewCompanyName.textContent =
                settings.brandName &&
                    settings.brandName !== settings.headerTitle
                    ? settings.brandName : "";
        }

        if (el.previewAssistantIcon) {
            const icon = document.createElement("i");
            const icons = {
                building: "building",
                chat: "chat-dots",
                robot: "robot"
            };

            icon.className =
                "bi bi-" + (icons[ settings.brandIcon ] || "stars");

            el.previewAssistantIcon.replaceChildren(icon);
        }

        if (el.previewCompanyLogo) {
            const holder = el.previewCompanyLogo;
            holder.replaceChildren();

            if (
                settings.logoUrl &&
                /^https:\/\//i.test(settings.logoUrl)
            ) {
                const img = document.createElement("img");
                img.src = settings.logoUrl;
                img.alt = (settings.brandName || "Company") + " logo";
                img.referrerPolicy = "no-referrer";

                img.onerror = () => {
                    holder.replaceChildren();
                    holder.hidden = true;
                };

                holder.append(img);
                holder.hidden = false;
            } else {
                holder.hidden = true;
            }
        }

        if (el.previewFooter) {
            const footer = optional(settings.footer);
            el.previewFooter.textContent = [footer !== "Powered by AskPearls" ? footer : "", settings.hideAskPearlsBranding ? "" : "Powered by AskPearls"].filter(Boolean).join(" · ");
            el.previewFooter.hidden = !el.previewFooter.textContent;
        }

        // Explicit child colors prevent the Portal theme from overriding
        // the visitor-facing widget preview palette.
        [el.previewTitle, el.previewDescription, el.previewHeaderTitle,
            el.previewCompanyName, el.previewFooter].forEach(node => {
            if (node) node.style.setProperty("color", settings.text, "important");
        });

        if (el.previewWidget) {
            el.previewWidget.style.setProperty(
                "--wb-primary", settings.primary
            );

            el.previewWidget.style.setProperty(
                "background-color",
                settings.background || "#ffffff",
                "important"
            );

            el.previewWidget.style.setProperty(
                "color",
                settings.text || "#17212B",
                "important"
            );

            el.previewWidget.style.fontFamily = settings.font === "system" ? "system-ui, sans-serif" : settings.font;
            el.previewWidget.dataset.theme = settings.theme;
            el.previewWidget.dataset.corners = settings.buttonShape;
            el.previewWidget.dataset.position = settings.position;
        }
    }

    function snapshot () {
        const design = currentSettings();
        const ordered = Object.fromEntries(Object.keys(design).sort().map(key => [key, design[key]]));
        return JSON.stringify({
            name: value(el.name), type: value(el.type, "decision"),
            website: normalizedWebsite(), configuration: ordered
        });
    }

    function markDirty () {
        state.dirty = state.creating || (state.configurationReady &&
            snapshot() !== state.savedSnapshot);
        setIndicator(state.dirty ? "Unsaved changes" :
            state.configurationReady ? "Draft saved" : "Select a widget",
            !state.dirty && state.configurationReady);
        updatePreview();
        updateSaveButton();
    }

    function markSaved () {
        state.savedSnapshot = snapshot();
        state.configurationReady = true;
        state.dirty = false;
        setIndicator("Draft saved", true);
        updateSaveButton();
    }

    // =====================================================
    // WIZARD STEPS
    // =====================================================

    function setStep (index) {
        state.step = Math.max(
            0, Math.min(index, steps.length - 1)
        );

        const activeStep = steps[ state.step ];

        tabs.forEach(button => {
            const active = button.dataset.wbTab === activeStep;
            button.classList.toggle("active", active);
            button.setAttribute(
                "aria-current", active ? "step" : "false"
            );
        });

        panels.forEach(panel => {
            const active = panel.dataset.wbPanel === activeStep;
            panel.classList.toggle("active", active);
            panel.hidden = !active;
        });

        if (el.previous) {
            el.previous.disabled = state.step === 0;
        }

        if (el.next) {
            el.next.hidden = state.step === steps.length - 1;
        }
    }

    // =====================================================
    // RESET / SELECTION / CREATE MODES
    // =====================================================

    function resetFields () {
        setValue(el.name, "");
        setValue(el.type, "decision");
        setValue(el.website, "");
        setValue(el.title, "");
        setValue(el.description, "");
        setValue(el.buttonText, "Get Started");
        setValue(el.primary, "#16a085");
        setValue(el.corners, "rounded");
        setValue(el.position, "bottom-right");
        setValue(el.showTitle, true);
        setValue(el.showDescription, true);
        setValue(el.showIntroduction, true);

        resetBranding(null);
        setCustomColors(null);
        setTheme("light");
        updatePreview();
    }

    function selectionMode () {
        justCreated = false;
        storageSet(STORAGE_KEY, "");
        state.creating = false;
        state.key = "";
        state.loadedDesign = null;
        state.savedSnapshot = null;
        state.configurationReady = false;
        state.dirty = false;

        resetFields();

        if (el.pageTitle) {
            el.pageTitle.textContent = "Widget Builder";
        }

        if (el.pageDescription) {
            el.pageDescription.textContent =
                "Create and customize your DecisionOS experience.";
        }

        updateWidgetVersion(null);

        if (el.apiNote) {
            el.apiNote.textContent =
                "Choose an existing widget to edit, " +
                "or click + to create a new widget.";
        }

        setStep(0);
        state.dirty = false;
        setIndicator("Select a widget", false);
        updateSaveButton();
        message("");
        renderWidgetOptions();
    }

    function createMode () {
        storageSet(STORAGE_MODE, "");

        state.creating = true;
        state.key = "";
        state.loadedDesign = null;
        state.savedSnapshot = null;
        state.configurationReady = false;
        state.dirty = false;

        storageSet(STORAGE_KEY, "");

        resetFields();
        renderWidgetOptions();

        if (el.pageTitle) {
            el.pageTitle.textContent = "Create a new widget";
        }

        if (el.pageDescription) {
            el.pageDescription.textContent =
                "Set up your widget details, appearance, and behavior.";
        }

        if (el.version) {
            el.version.textContent = "New";
        }

        if (el.apiNote) {
            el.apiNote.textContent =
                "Create a widget by entering its details " +
                "and clicking Save Draft.";
        }

        setStep(0);
        markDirty();

        message("Enter your widget details to create a new widget.");
    }

    // =====================================================
    // APPLY SAVED CONFIGURATION
    // =====================================================

    function applySettings (result) {
        if (!result) return;

        const source =
            result.configuration ??
            result.design ??
            result.data ??
            result;

        if (!source) return;

        state.loadedDesign = { ...source };
        setCustomColors(source);
        resetBranding(source);

        const mappings = [
            [ "primary", "primary", "Primary" ],
            [ "title", "heading", "Heading" ],
            [ "description", "description", "Description" ],
            [ "buttonText", "buttonText", "ButtonText" ],
            [ "position", "position", "Position" ],
            [ "corners", "buttonShape", "ButtonShape" ],
            [ "showTitle", "showTitle", "ShowTitle" ],
            [ "showDescription", "showDescription", "ShowDescription" ],
            [ "showIntroduction", "showIntroduction", "ShowIntroduction" ]
        ];

        mappings.forEach(([ elementName, camel, pascal ]) => {
            const setting = field(source, camel, pascal);

            if (setting !== undefined && setting !== null) {
                setValue(el[ elementName ], setting);
            }
        });

        const savedTheme = field(source, "theme", "Theme");
        if (savedTheme) setTheme(savedTheme);

        updatePreview();
    }

    function applyWidget (widget) {
        if (!widget) return;

        const key = publicKey(widget);

        if (!key) {
            throw new Error("Widget public key is missing.");
        }

        state.key = key;
        state.creating = false;

        storageSet(STORAGE_KEY, key);

        setValue(el.name, widgetName(widget));

        const widgetType = field(widget, "type", "Type");
        if (widgetType) setValue(el.type, widgetType);

        const website =
            field(widget, "websiteAddress", "WebsiteAddress") ||
            field(widget, "targetWebsite", "TargetWebsite");

        if (website) setValue(el.website, website);

        const title = field(widget, "title", "Title");
        if (title !== undefined) setValue(el.title, title);

        const description = field(
            widget, "description", "Description"
        );

        if (description !== undefined) {
            setValue(el.description, description);
        }

        if (el.pageTitle) {
            el.pageTitle.textContent = "Widget Builder";
        }

        updateWidgetVersion(widget);
        renderWidgetOptions();
        updatePreview();
    }

    // =====================================================
    // LOAD CONFIGURATION
    // =====================================================

    async function loadConfiguration (key) {
        const result = await portalRequest(
            "widgets/" + encodeURIComponent(key) +
            "/draft/configuration"
        );

        applySettings(result);

        const version = field(
            result, "versionNumber", "VersionNumber"
        );

        const widget = selectedWidget();

        // Configuration GET can fall back to the published version.
        // Only an explicitly identified draft may update draft metadata.
        const status = String(field(result, "status", "Status") ?? "").trim().toLowerCase();
        if (status === "draft") {
            syncDraftVersion(widget, version);
        }
        updateWidgetVersion(widget);

        markSaved();
    }

    async function loadWidgets () {
        const result = await portalRequest("widgets");
        state.widgets = normalizeWidgets(result);
        renderWidgetOptions();
    }

    async function selectWidget (key) {
        if (state.busy) return;
        justCreated = false;

        if (!key) {
            selectionMode();
            return;
        }

        const widget = state.widgets.find(
            item => publicKey(item) === key
        );

        if (!widget) {
            message("Selected widget was not found.", true);
            return;
        }

        setBusy(true);
        message("Loading widget...");

        state.loadedDesign = null;
        state.savedSnapshot = null;
        state.configurationReady = false;
        state.dirty = false;
        setStep(0);
        resetFields();

        try {
            applyWidget(widget);
            await loadConfiguration(key);
            message("");
        } catch (error) {
            message(
                error.message ||
                "Could not load widget configuration.",
                true
            );
        } finally {
            setBusy(false);
            renderWidgetOptions();
        }
    }

    // =====================================================
    // WEBSITE VALIDATION
    // =====================================================

    function normalizedWebsite () {
        const input = value(el.website);
        if (!input) return "";

        return /^https?:\/\//i.test(input)
            ? input : "https://" + input;
    }

    function validate () {
        const name = value(el.name);
        const type = value(el.type, "decision");
        const title = value(el.title);
        const description = value(el.description);

        if (!brandingReady) return "Branding permissions could not be verified. Reopen the builder and retry.";
        if (!brandingAllowed && state.loadedDesign && (optional(state.loadedDesign.brandName) || optional(state.loadedDesign.logoUrl) || optional(state.loadedDesign.logoDataUrl) || !["", "AskPearls Assistant"].includes(optional(state.loadedDesign.headerTitle)) || !["", "stars"].includes(optional(state.loadedDesign.brandIcon)) || !["", "Powered by AskPearls"].includes(optional(state.loadedDesign.footer)) || state.loadedDesign.hideAskPearlsBranding === true)) return "This draft contains saved premium branding. Upgrade to edit it without losing branding settings.";
        const settings=currentSettings();
        if (settings.logoUrl) { try { const u=new URL(settings.logoUrl); if(u.protocol!=="https:" || u.username || u.password) throw new Error(); } catch { return "Enter a valid HTTPS company logo URL."; } }
        if (!name) return "Enter an internal widget name.";

        if (name.length > 100) {
            return "Widget name must be 100 characters or fewer.";
        }

        if (type !== "decision") {
            return "Unsupported widget type.";
        }

        const website = normalizedWebsite();

        if (!website) return "Enter the target website.";

        try {
            const url = new URL(website);

            if (![ "http:", "https:" ].includes(url.protocol)) {
                throw new Error();
            }

            if (
                !url.hostname.includes(".") &&
                url.hostname !== "localhost"
            ) {
                throw new Error();
            }

            if (website.length > 250) {
                return "Website URL must be 250 characters or fewer.";
            }
        } catch {
            return "Enter a valid website URL.";
        }

        if (!title) {
            return "Enter a visitor-facing widget title.";
        }

        if (title.length > 120) {
            return "Widget title must be 120 characters or fewer.";
        }

        if (description.length > 500) {
            return "Description must be 500 characters or fewer.";
        }

        return "";
    }

    // =====================================================
    // RESOLVE TARGET WEBSITE
    // =====================================================

    async function resolveWebsite () {
        const address = normalizedWebsite();
        const result = await portalRequest("widgets/websites");

        const websites =
            result?.websites ??
            result?.data?.websites ??
            result?.data ??
            [];

        if (!Array.isArray(websites)) {
            throw new Error(
                "The websites API returned an invalid list."
            );
        }

        function normalizeAddress (input) {
            try {
                const url = new URL(input);

                return (
                    url.origin +
                    url.pathname.replace(/\/+$/, "")
                ).toLowerCase();
            } catch {
                return "";
            }
        }

        const target = normalizeAddress(address);

        const existing = websites.find(site => {
            const siteAddress =
                field(site, "address", "Address") ||
                field(site, "websiteAddress", "WebsiteAddress") ||
                "";

            return normalizeAddress(siteAddress) === target;
        });

        const token = existing
            ? String(
                field(
                    existing,
                    "websiteTokenId",
                    "WebsiteTokenId"
                ) || ""
            )
            : "";

        return {
            websiteTokenId: token,
            websiteName: existing
                ? (
                    field(existing, "name", "Name") ||
                    new URL(address).hostname
                )
                : new URL(address).hostname,
            websiteAddress: address
        };
    }

    // =====================================================
    // API SAVE PAYLOADS
    // =====================================================

    async function createPayload () {
        const website = await resolveWebsite();

        return {
            name: value(el.name),
            type: value(el.type, "decision"),
            websiteTokenId: website.websiteTokenId,
            websiteName: website.websiteName,
            websiteAddress: website.websiteAddress,
            title: value(el.title),
            description: value(el.description),
            configuration: currentSettings()
        };
    }

    async function saveWidgetBasics (key) {
        const website = await resolveWebsite();

        return portalRequest(
            "widgets/" + encodeURIComponent(key) + "/basics",
            {
                method: "PUT",
                body: {
                    name: value(el.name),
                    title: value(el.title),
                    description: value(el.description),
                    websiteTokenId: website.websiteTokenId,
                    websiteName: website.websiteName,
                    websiteAddress: website.websiteAddress
                }
            }
        );
    }

    async function saveDesign (key) {
        return portalRequest(
            "widgets/" + encodeURIComponent(key) +
            "/draft/configuration",
            {
                method: "PUT",
                body: currentSettings()
            }
        );
    }

    // =====================================================
    // SAVE DRAFT
    // =====================================================

    async function saveDraft () {
        if (state.busy || (!state.creating && (!state.key || !state.configurationReady))) return;
        markDirty();
        if (!state.dirty) return;

        const validationError = validate();

        if (validationError) {
            message(validationError, true);
            return;
        }

        setBusy(true);
        message("Saving widget draft...");

        let createdKey = "";
        let saveResult = null;

        try {
            // =================================================
            // CREATE NEW WIDGET — INITIAL DRAFT VERSION 1
            // =================================================

            if (state.creating) {
                const payload = await createPayload();

                const result = await portalRequest(
                    "widgets",
                    {
                        method: "POST",
                        body: payload
                    }
                );

                const created =
                    result?.widget ??
                    result?.data?.widget ??
                    result?.data ??
                    result;

                createdKey = publicKey(created);

                if (!createdKey) {
                    throw new Error(
                        "Widget creation returned no public key. " +
                        "Check the API response before retrying."
                    );
                }

                state.key = createdKey;
                state.creating = false;

                const quota = result?.quota || created?.quota;

                if (quota) {
                    ++quotaRequest;
                    widgetQuota = quota;
                    window.AskPearlsEntitlements
                        ?.publishQuotaUpdate(quota);
                }

                storageSet(STORAGE_KEY, createdKey);
                storageSet(STORAGE_MODE, "");

                // Creation already persists basics and
                // configuration atomically as version 1.

                saveResult = created;
            }

            // =================================================
            // UPDATE EXISTING WIDGET
            // =================================================

            else {
                if (!state.key) {
                    throw new Error(
                        "No widget is selected for saving."
                    );
                }

                // Save widget basics.

                const basicsResult =
                    await saveWidgetBasics(state.key);

                const savedWebsiteTokenId = field(
                    basicsResult,
                    "websiteTokenId",
                    "WebsiteTokenId"
                );

                console.debug(
                    "Saved Target Website token:",
                    savedWebsiteTokenId
                );

                // Save configuration and get the new version.

                saveResult = await saveDesign(state.key);
            }

            // =================================================
            // SYNCHRONIZE SAVED STATE
            // =================================================

            state.loadedDesign = currentSettings();

            markSaved();

            if (createdKey && el.pageTitle) {
                el.pageTitle.textContent = "Widget Builder";
            }

            if (createdKey && el.apiNote) {
                el.apiNote.textContent =
                    "Edit your widget details and click " +
                    "Save Draft to save changes.";
            }

            const savedVersion =
                field(
                    saveResult,
                    "versionNumber",
                    "VersionNumber"
                ) ??
                field(
                    saveResult?.data,
                    "versionNumber",
                    "VersionNumber"
                );

            // Update immediately from the successful save.

            syncDraftVersion(
                selectedWidget(),
                savedVersion
            );

            updateWidgetVersion(selectedWidget());

            // =================================================
            // REFRESH WIDGET LIST
            // =================================================

            try {
                await loadWidgets();
            } catch (refreshError) {
                console.warn(
                    "Widget saved, but list refresh failed:",
                    refreshError
                );
            }

            // Preserve the saved draft version even when
            // the widget list is stale or unavailable.

            let savedWidget = selectedWidget();

            if (!savedWidget && state.key) {
                savedWidget = {
                    publicKey: state.key,
                    name: value(el.name),

                    ...(createdKey
                        ? {
                            status: "draft",
                            publishedVersionNumber: "0",
                            hasPublishedVersion: false
                        }
                        : {})
                };

                state.widgets.push(savedWidget);
            }

            if (createdKey) justCreated = true;
            savedWidget.name = value(el.name);
            syncDraftVersion(
                savedWidget,
                savedVersion
            );

            updateWidgetVersion(savedWidget);

            renderWidgetOptions();

            message(
                createdKey
                    ? "Widget created and draft saved successfully."
                    : "Widget draft saved successfully."
            );

            window.AskPearlsUI.toast.success({title:"Draft saved",message:"Your widget draft was saved successfully."});
            void refreshActionQuota();

            requestAnimationFrame(() => {
                if (!root.isConnected) return;
                for (let node = root.parentElement; node; node = node.parentElement) {
                    if (/(auto|scroll|overlay)/.test(getComputedStyle(node).overflowY) && node.scrollHeight > node.clientHeight) {
                        node.scrollTo({ top: 0, behavior: 'smooth' });
                    }
                }
                root.scrollIntoView({ behavior: 'smooth', block: 'start' });
            });

        } catch (error) {

            console.error(
                "AskPearls Widget Builder save error:",
                error
            );

            state.dirty = true;

            // =================================================
            // SUBSCRIPTION ENTITLEMENT ERROR
            // =================================================

            const quota =
                window.AskPearlsEntitlements
                    ?.getQuotaError(error) ||
                error.body;

            if (
                !createdKey &&
                quota?.code === "PLAN_WIDGET_LIMIT_REACHED"
            ) {
                ++quotaRequest;
                widgetQuota = quota;
                setIndicator(
                    "Widget limit reached",
                    false
                );

                message(
                    quota.message ||
                    "Your subscription widget limit has been " +
                    "reached. Upgrade your subscription to " +
                    "create additional widgets.",
                    true
                );

                window.AskPearlsEntitlements
                    ?.publishQuotaError(error);
                void window.AskPearlsUI.guardWidget();

                return;
            }

            // =================================================
            // GENERAL SAVE ERROR
            // =================================================

            if (createdKey) {
                state.configurationReady = false;
                setIndicator(
                    "Widget created; refresh required",
                    false
                );

                message(
                    "Widget was created, but the page could " +
                    "not finish updating. Reload the widget " +
                    "before making further changes. " +
                    (error.message || ""),
                    true
                );
            } else {
                setIndicator(
                    "Unsaved changes",
                    false
                );

                message(
                    error.message ||
                    "Could not save the widget.",
                    true
                );
            }

        } finally {
            setBusy(false);
            renderWidgetOptions();
        }
    }

    // =====================================================
    // EVENTS
    // =====================================================

    function bindEvents () {
        tabs.forEach(button => {
            button.addEventListener("click", () => {
                const index = steps.indexOf(
                    button.dataset.wbTab
                );

                if (index >= 0) setStep(index);
            });
        });

        el.previous?.addEventListener(
            "click",
            () => setStep(state.step - 1)
        );

        el.next?.addEventListener(
            "click",
            () => setStep(state.step + 1)
        );

        el.save?.addEventListener("click", saveDraft);
        el.saveBottom?.addEventListener("click", saveDraft);

        el.select?.addEventListener(
            "change",
            async () => {
                const key = el.select.value;
                if (!await allowDiscard()) { renderWidgetOptions(); return; }
                void selectWidget(key);
            }
        );

        el.createButton?.addEventListener("click", () => {
            void handleWidgetAction(quotaReached() ? "limit" : "selected");
        });

        const inputs = [
            el.name,
            el.type,
            el.website,
            el.title,
            el.description,
            el.primary,
            el.customBackground,
            el.customText,
            el.buttonText,
            el.corners,
            el.position,
            el.showTitle,
            el.showDescription,
            el.showIntroduction
        ];

        inputs.filter(Boolean).forEach(input => {
            input.addEventListener("input", markDirty);
            input.addEventListener("change", markDirty);
        });

        root.querySelectorAll(
            'input[name="wbTheme"]'
        ).forEach(radio => {
            radio.addEventListener("change", markDirty);
        });

        el.previewButton?.addEventListener(
            "click",
            () => {
                el.previewStage?.scrollIntoView({
                    behavior: "smooth",
                    block: "nearest"
                });
            }
        );
    }

    // =====================================================
    // INITIALIZATION
    // =====================================================

    async function initialize () {
        actionBar = window.AskPearlsWidgetActionBar?.mount(root, handleWidgetAction);
        void refreshActionQuota();
        installCustomColors();
        installBranding();
        await refreshBrandingPermissions();
        bindEvents();
        setStep(0);
        updatePreview();
        updateSaveButton();

        try {
            const legacyMode = storageGet(STORAGE_MODE);
            const legacyKey = storageGet(STORAGE_KEY);

            storageSet(STORAGE_MODE, "");

            const explicitCreate =
                routeMode === "create" ||
                route.get("new") === "1" ||
                (
                    !routeMode &&
                    !routeKey &&
                    legacyMode === "create"
                );

            const explicitEdit =
                routeMode === "edit" ||
                Boolean(routeKey) ||
                (
                    !routeMode &&
                    legacyMode === "edit"
                );

            setBusy(true);
            try { await loadWidgets(); } finally { setBusy(false); }

            if (explicitCreate) {
                if (!await window.AskPearlsUI.guardWidget()) { selectionMode(); return; }
                createMode();
                return;
            }

            if (explicitEdit) {
                const requestedKey = routeKey || legacyKey;

                if (!requestedKey) {
                    selectionMode();

                    message(
                        "No widget was specified for editing.",
                        true
                    );

                    return;
                }

                const match = state.widgets.find(
                    widget => publicKey(widget) === requestedKey
                );

                if (!match) {
                    selectionMode();

                    message(
                        "The requested widget was not found or is unavailable.",
                        true
                    );

                    return;
                }

                await selectWidget(requestedKey);
                return;
            }

            // Sidebar navigation requires manual selection.
            selectionMode();

        } catch (error) {
            message(
                error.message ||
                "Could not initialize Widget Builder.",
                true
            );

            console.error(
                "AskPearls Widget Builder initialization error:",
                error
            );
        }
    }

    if (document.readyState === "loading") {
        document.addEventListener(
            "DOMContentLoaded",
            initialize,
            { once: true }
        );
    } else {
        initialize();
    }

})();
