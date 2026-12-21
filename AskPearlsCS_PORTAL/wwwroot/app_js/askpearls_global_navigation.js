// Notification navigation: one registry, stable event codes, no title or ActionUrl routing.
const apNotificationRoutes = (() => {
    const routes = Object.create(null);
    const normalize = value => String(value ?? "").trim().replace(/([a-z0-9])([A-Z])/g, "$1_$2").toLowerCase()
        .replace(/[.\s_-]+/g, "_").replace(/^(?:askpearls_|ap_)?notification_|^(?:askpearls_|ap_)/, "");
    const add = (section, label, widget, codes) => {
        const route = Object.freeze({ section, label, widget });
        for (const code of codes) routes[normalize(code)] = route;
        return route;
    };
    const inventory = add("widgets", "View Widget", true, [
        "widget_created", "new_widget_created", "widget_create", "widget_added", "widget_new",
        "widget_deleted", "widget_removed", "widget_archived"
    ]);
    add("widget-builder", "Open Widget Builder", true, [
        "widget_draft_saved", "draft_saved", "widget_saved", "widget_updated", "widget_draft_updated",
        "widget_basics_updated", "widget_configuration_saved", "widget_draft_save", "widget_save"
    ]);
    add("questions", "View Questions & Answers", true, [
        "widget_questions_updated", "questions_updated", "questions_saved", "widget_questions_saved",
        "widget_answers_updated", "answers_updated", "widget_question_updated"
    ]);
    add("recommendation-items", "View Recommendation Items", true, [
        "widget_recommendations_updated", "recommendations_updated", "recommendation_items_updated",
        "recommendation_item_created", "recommendation_item_updated", "recommendation_items_saved"
    ]);
    add("decision-rules", "View Decision Rules", true, [
        "widget_rules_updated", "decision_rules_updated", "decision_rules_saved",
        "widget_decision_rules_saved", "widget_rules_saved", "rules_updated"
    ]);
    add("scoring-preview", "View Scoring & Preview", true, [
        "widget_scoring_updated", "scoring_updated", "scoring_saved", "widget_scoring_saved"
    ]);
    add("design-customize", "Open Widget Design", true, [
        "widget_design_updated", "widget_design_saved", "design_updated", "design_saved", "widget_branding_updated", "widget_design_save"
    ]);
    add("publish-embed", "View Publish & Embed", true, [
        "widget_published", "widget_republished", "widget_unpublished", "widget_publish",
        "widget_ready",
        "widget_domain_added", "widget_domain_verified", "widget_domain_removed"
    ]);
    const analytics = add("analytics", "View Analytics", true, [
        "widget_interaction", "new_widget_interaction", "widget_new_interaction", "widget_interaction_started", "widget_session_started",
        "widget_session_created", "widget_started", "session_started", "session_completed",
        "widget_session_completed", "recommendation_session_completed", "recommendation_clicked",
        "recommendation_displayed", "recommendation_generated", "widget_activity_report", "widget_activity",
        "widget_recommendation_clicked", "widget_performance"
    ]);
    // The weekly summary covers the whole account, not one widget.
    add("analytics", "View Analytics", false, ["weekly_activity_report"]);
    const subscription = add("subscription", "View Subscription", false, [
        "subscription_activated", "subscription_created", "subscription_updated", "subscription_upgraded",
        "subscription_downgraded", "subscription_cancelled", "subscription_canceled", "subscription_renewed",
        "subscription_expired", "subscription_changed", "billing_information", "subscription_plan_changed", "subscription_upgrade", "subscription_activate"
    ]);
    add("subscription-usage", "View Usage & Limits", false, [
        "widget_limit_reached", "domain_limit_reached", "monthly_limit_reached", "usage_limit_reached",
        "subscription_limit_reached", "limit_reached", "quota_exceeded", "quota_limit_reached"
    ]);
    add("billing-payments", "View Payments", false, [
        "payment_successful", "payment_succeeded", "payment_completed", "payment_received", "payment_refunded", "payment_success"
    ]);
    add("billing-settings", "Manage Payment Settings", false, [
        "payment_failed", "payment_declined", "payment_method_updated", "payment_method_expired",
        "payment_method_required", "billing_settings_updated"
    ]);
    add("billing-invoices", "View Invoices", false, [
        "invoice_created", "invoice_issued", "invoice_available", "invoice_paid", "invoice_generated", "receipt_available", "invoice_ready", "invoice_download_ready"
    ]);
    const security = add("account-settings", "Review Account Security", false, [
        "security_alert", "account_security_alert", "password_changed", "new_login", "suspicious_login",
        "account_login", "login_detected", "two_factor_updated", "email_changed"
    ]);
    const account = add("account-settings", "View Account Settings", false, [
        "account_updated", "profile_updated", "account_created", "account_settings_updated",
        "account_setup_completed", "notification_settings_updated"
    ]);
    add("dashboard", "Go to Dashboard", false, ["account_welcome"]);
    // Informational announcements have no genuine destination.
    const noAction = new Set(["general_announcement", "announcement", "product_update", "system_announcement",
        "new_feature_available", "product_announcement"]);
    const fallbacks = Object.freeze({ widget: inventory, activity: analytics, billing: subscription,
        subscription, security, account, invoice: routes.invoice_created, payment: routes.payment_completed });
    const publicKey = value => {
        const key = String(value ?? "").trim();
        return /^pk_[a-fA-F0-9]{32}$/.test(key) ? key : "";
    };
    function resolve(notification) {
        const code = normalize(notification?.code);
        if (noAction.has(code)) return null;
        const category = normalize(notification?.type);
        const route = routes[code] || (Object.hasOwn(fallbacks, category) ? fallbacks[category] : null);
        if (!route) return null;
        const widgetPublicKey = route.widget ? publicKey(notification?.widgetPublicKey) : "";
        const label = route === inventory && !widgetPublicKey ? "View Widgets" : route.label;
        return { section: route.section, label, widgetPublicKey };
    }
    return Object.freeze({ resolve, publicKey });
})();
window.AskPearlsNotificationNavigation = apNotificationRoutes;

// Wait only for the destination's own, authenticated widget picker to finish
// loading. Never inject an option or issue a request using an unverified key.
const apNotificationWidgetSelectors = Object.freeze({
    "widgets": "activeWidgetSelect", "widget-builder": "wbWidgetSelect",
    "questions": "qnaWidgetSelect", "recommendation-items": "riWidgetSelect",
    "decision-rules": "drWidgetSelect", "scoring-preview": "spWidgetSelect",
    "design-customize": "dcWidgetSelect", "publish-embed": "peWidgetSelect",
    "analytics": "anWidget"
});
let apCancelNotificationSelection = null;
function apSelectNotificationWidget(section, requestedKey, host) {
    const key = apNotificationRoutes.publicKey(requestedKey);
    const selectorId = Object.hasOwn(apNotificationWidgetSelectors, section)
        ? apNotificationWidgetSelectors[section] : null;
    if (!key || !selectorId || !host) return;
    let finished = false, timer, observer;
    const cancel = () => {
        if (finished) return;
        finished = true;
        observer?.disconnect();
        clearTimeout(timer);
        host.removeEventListener("change", manual, true);
        host.removeEventListener("pointerdown", manual, true);
        host.removeEventListener("keydown", manual, true);
        if (apCancelNotificationSelection === cancel) apCancelNotificationSelection = null;
    };
    const unavailable = () => {
        cancel();
        // Some pages auto-select their sole widget. A missing notification
        // target must not leave a different widget selected by that default.
        const select = host.querySelector("#" + selectorId);
        const general = section === "analytics" ? "all" : "";
        if (select && !select.disabled && apNotificationRoutes.publicKey(select.value) &&
            Array.from(select.options).some(option => option.value === general && !option.disabled)) {
            select.value = general;
            select.dispatchEvent(new Event("change", { bubbles: true }));
        }
        window.AskPearlsUI?.toast?.info?.({
            title: "Related widget unavailable",
            message: "The widget is no longer available or could not be loaded. Showing the general section."
        });
    };
    function manual(event) {
        if (event.isTrusted && event.target?.closest?.("#" + selectorId)) cancel();
    }
    function apply() {
        if (finished || !host.isConnected) { cancel(); return; }
        const select = host.querySelector("#" + selectorId);
        if (!select || select.disabled) return;
        const options = Array.from(select.options);
        const match = options.find(option => option.value === key && !option.disabled);
        if (!match) {
            // A populated picker proves the requested widget isn't accessible;
            // an empty/loading picker is given time to complete.
            if (options.some(option => apNotificationRoutes.publicKey(option.value))) unavailable();
            return;
        }
        cancel();
        if (select.value !== match.value) {
            select.value = match.value;
            select.dispatchEvent(new Event("change", { bubbles: true }));
        }
    }
    apCancelNotificationSelection?.();
    apCancelNotificationSelection = cancel;
    host.addEventListener("change", manual, true);
    host.addEventListener("pointerdown", manual, true);
    host.addEventListener("keydown", manual, true);
    observer = new MutationObserver(apply);
    observer.observe(host, { childList: true, subtree: true, attributes: true, attributeFilter: ["disabled"] });
    timer = setTimeout(unavailable, 20000);
    apply();
}

// Replace your existing setActiveSidebarItem / loadPortalSection / sidebar click block.
// Keep this inside the same script scope where your existing navigation is defined.
let apSectionRequest = null;
function setActiveSidebarItem (section) {
    const $links = $("#askPearlsSidebar .ap-nav-link");
    const $match = $links.filter(function () {
        return $(this).attr("data-page") === section;
    }).first();
    if (!$match.length) {
        console.warn("No sidebar item found for section:", section);
        return;
    }
    $links.removeClass("active").removeAttr("aria-current");
    $match.addClass("active").attr("aria-current", "page");
    // If the active item is inside a collapsed agent accordion, expand it.
    const collapse = $match.closest(".accordion-collapse")[ 0 ];
    if (collapse && window.bootstrap?.Collapse) {
        bootstrap.Collapse.getOrCreateInstance(collapse, { toggle: false }).show();
    }
}

async function loadPortalSection (section, options = {}) {

    if (!section) return;
    apCancelNotificationSelection?.();

    const isCreateRequest =
        section === "widget-builder" &&
        options.create === true;

    // Remove stale creation requests.
    if (localStorage.getItem("askpearls.widgetBuilderMode") === "create") {
        localStorage.removeItem("askpearls.widgetBuilderMode");
    }

    // Check quota before starting creation.
    if (isCreateRequest &&
        !await window.AskPearlsUI.guardWidget()) {
        return;
    }

    const builder = document.querySelector(
        '.page-widget-builder[data-ap-page="widget-builder"]'
    );

    // Protect unsaved widget changes.
    if (builder?.askPearlsCanLeave &&
        !await builder.askPearlsCanLeave()) {
        return;
    }

    // Recheck quota if saving the previous draft
    // may have consumed the remaining allowance.
    if (builder && isCreateRequest &&
        !await window.AskPearlsUI.guardWidget()) {
        return;
    }

    if (apSectionRequest &&
        apSectionRequest.readyState !== 4) {
        apSectionRequest.abort();
    }

    apSectionRequest = $.ajax({

        url: "/Dashboard/LoadSection",

        type: "GET",

        data: { section },

        success: function (html) {

            if (isCreateRequest) {

                localStorage.setItem(
                    "askpearls.widgetBuilderMode",
                    "create"
                );

                localStorage.removeItem(
                    "askpearls.activeWidgetPublicKey"
                );
            }

            // A notification navigation is never a request to create a widget
            // or reopen a previously edited widget.
            if (options.notification === true && section === "widget-builder") {
                localStorage.removeItem("askpearls.widgetBuilderMode");
            }
            $("#apMainContent").html(html);

            if (options.notification === true) {
                apSelectNotificationWidget(section, options.widgetPublicKey,
                    document.getElementById("apMainContent"));
            }

            setActiveSidebarItem(section);

            $("#apMainContent")
                .stop(true)
                .scrollTop(0);

            if (section === "notifications") {
                window.AskPearlsNotifications?.loadPage?.();
            }
        },

        error: function (xhr, status) {

            if (status === "abort") return;

            console.error(
                "Section loading failed:",
                section,
                xhr.status,
                xhr.responseText
            );

            window.AskPearlsUI.toast.error({
                title: "Unable to load section",
                message: "Please try again.",
                actions: [ {
                    label: "Retry",
                    run: () => loadPortalSection(section, options)
                } ]
            });
        }
    });
}

window.loadPortalSection = loadPortalSection;
const apNavigationSelector = '#askPearlsSidebar .ap-nav-link[data-page], #apMainContent [data-page], header.header [data-page][data-widget-builder-create]';
$(document).off("click.apPortalNav", apNavigationSelector)
    .on("click.apPortalNav", apNavigationSelector, function (e) {
        e.preventDefault();
        const section = $(this).attr("data-page");
        const create = section === "widget-builder" && this.hasAttribute("data-widget-builder-create");
        loadPortalSection(section, { create });
    });

