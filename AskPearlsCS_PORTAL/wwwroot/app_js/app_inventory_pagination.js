(function () {
    "use strict";
    if (window.askPearlsInventoryPagination) return;

    // Only explicitly registered, repeatable inventory/result lists.
    // Each existing renderer owns its data, actions, filtering and empty states.
    const definitions = [
        { target: "#dashboardRecentList", rows: "tbody > tr.dashboard-recent-row", label: "Widgets", size: 5 },
        { target: "#widgetInventoryList", rows: ":scope > .widget-table-row", label: "Widgets", context: ["#widgetSearch", "#widgetStatusFilter"] },
        { target: "#questionList", rows: ":scope > [data-select-question]", label: "Questions", context: ["#qnaWidgetSelect"], selected: ".active" },
        { target: "#questionOverview .field:has(> .option-display)", rows: ":scope > .option-display", label: "Answers" },
        { target: "#riTableBody", rows: ":scope > tr:has([data-edit])", anchor: ".ri-table-wrap", label: "Recommendations", context: ["#riWidgetSelect", "#riSearch", "#riStatusFilter"] },
        { target: "[data-dr-rows]", rows: ":scope > tr:has([data-dr-action])", anchor: ".dr-table-wrap", label: "Rules", context: ["#drWidgetSelect", "[data-dr-search]", "[data-dr-filter]"] },
        { target: "#peDomainList", rows: ":scope > .pe-domain-row", label: "Domains", context: ["#peWidgetSelect"], domainPanels: true },
        { target: "#spRanking", rows: ":scope > .sp-result", label: "Recommendations", context: ["#spWidgetSelect"] },
        { target: "#spBreakdown", rows: ":scope > tr", anchor: ".table-responsive", label: "Answers", context: ["#spWidgetSelect"] },
        { target: "#anWidgetTableBody", rows: ":scope > tr", anchor: ".an-table-scroll", label: "Widgets", context: ["#anDateRange", "#anWidget", "#anActivityType"] },
        { target: "[data-ap-billing-page-rows]", rows: ":scope > tr", anchor: ".table-responsive", label: "Transactions" },
        { target: "[data-ap-billing-history-rows]", rows: ":scope > p:not(.ap-history-empty)", label: "Subscriptions" }
    ];
    const states = new WeakMap();
    const owners = new WeakMap();
    const sizes = [5, 10, 25, 50, 100];
    const fmt = n => n.toLocaleString();
    const hiddenClass = "ap-page-row-hidden";
    const element = (tag, cls, text) => {
        const node = document.createElement(tag);
        if (cls) node.className = cls;
        if (text !== undefined) node.textContent = text;
        return node;
    };
    const set = (node, text) => {
        if (node.textContent !== text) node.textContent = text;
    };
    function setHidden(node, value) {
        if (node.hidden !== value) node.hidden = value;
    }

    function createState(target, definition) {
        const state = { page: 1, size: definition.size || 10, context: null, selected: null };
        const nav = element("nav", "ap-inventory-pager");
        nav.setAttribute("aria-label", definition.label + " pagination");

        const label = element("label", "ap-inventory-page-size");
        const labelText = element("span", "", definition.label + " per page");
        const select = element("select", "form-select form-select-sm");
        sizes.forEach(size => {
            const option = element("option", "", String(size));
            option.value = String(size);
            select.append(option);
        });
        select.value = String(state.size);
        label.append(labelText, select);
        const range = element("span", "ap-inventory-range");
        range.setAttribute("aria-live", "polite");
        const controls = element("div", "ap-inventory-page-controls");
        const page = element("span", "ap-inventory-page-label");
        const button = (name, icon, selectPage) => {
            const btn = element("button", "btn btn-outline-secondary btn-sm ap-inventory-page-button");
            btn.type = "button";
            btn.title = name;
            btn.setAttribute("aria-label", name);
            const i = element("i", "bi " + icon);
            i.setAttribute("aria-hidden", "true");
            btn.append(i);
            btn.addEventListener("click", () => {
                state.page = selectPage();
                update(target, definition, state);
            });
            return btn;
        };
        const first = button("First page", "bi-chevron-double-left", () => 1);
        const prev = button("Previous page", "bi-chevron-left", () => state.page - 1);
        const next = button("Next page", "bi-chevron-right", () => state.page + 1);
        const last = button("Last page", "bi-chevron-double-right", () => state.pages);
        controls.append(first, prev, page, next, last);
        nav.append(label, range, controls);
        Object.assign(state, { nav, range, pageLabel: page, first, prev, next, last });
        select.addEventListener("change", () => {
            const size = Number(select.value);
            if (!sizes.includes(size)) return;
            state.size = size;
            state.page = 1;
            update(target, definition, state);
        });
        states.set(target, state);
        owners.set(nav, target);
        return state;
    }

    function update(target, definition, state) {
        if (!target.isConnected) return;
        const scope = target.closest("[data-ap-page], .analytics-page") || document;
        const context = JSON.stringify((definition.context || []).map(selector =>
            scope.querySelector(selector)?.value ?? ""));
        if (state.context !== context) {
            state.page = 1;
            state.selected = null;
            state.context = context;
        }
        const rows = Array.from(target.querySelectorAll(definition.rows));
        const total = rows.length;
        state.pages = Math.max(1, Math.ceil(total / state.size));
        if (definition.selected) {
            const index = rows.findIndex(row => row.matches(definition.selected));
            const key = index < 0 ? null : rows[index].dataset.selectQuestion;
            if (key !== state.selected && index >= 0)
                state.page = Math.floor(index / state.size) + 1;
            state.selected = key;
        }
        state.page = Math.max(1, Math.min(state.page, state.pages));
        const start = (state.page - 1) * state.size;
        const end = Math.min(start + state.size, total);
        rows.forEach((row, index) => {
            const outside = index < start || index >= end;
            row.classList.toggle(hiddenClass, outside);
            if (definition.domainPanels) {
                const panel = row.nextElementSibling;
                if (panel?.matches("[data-pe-dns-panel-for]"))
                    panel.classList.toggle(hiddenClass, outside);
            }
        });
        const anchor = definition.anchor ? target.closest(definition.anchor) : target;
        if (!anchor) return;
        if (anchor.nextElementSibling !== state.nav) anchor.after(state.nav);
        setHidden(state.nav, total === 0 || !!target.closest("[hidden]"));
        set(state.range, total ? "Showing " + fmt(start + 1) + "–" + fmt(end) + " of " + fmt(total) : "No items");
        set(state.pageLabel, total ? "Page " + fmt(state.page) + " of " + fmt(state.pages) : "Page 0 of 0");
        state.first.disabled = state.prev.disabled = state.page <= 1;
        state.next.disabled = state.last.disabled = state.page >= state.pages;
    }

    function scan(main) {
        for (const nav of main.querySelectorAll(".ap-inventory-pager")) {
            if (!owners.get(nav)?.isConnected) nav.remove();
        }
        for (const definition of definitions) {
            for (const target of main.querySelectorAll(definition.target)) {
                // Empty lists need no new footer until their renderer supplies rows.
                if (!states.has(target) && !target.querySelector(definition.rows)) continue;
                update(target, definition, states.get(target) || createState(target, definition));
            }
        }
    }

    function start() {
        const main = document.getElementById("apMainContent");
        if (!main) return;
        let pending = false;
        const schedule = () => {
            if (pending) return;
            pending = true;
            requestAnimationFrame(() => { pending = false; scan(main); });
        };
        // SPA partial navigation and existing renderers replace child elements.
        // Hidden changes also cover loading/error states. We do not watch our
        // own CSS class changes and only write text/hidden when values differ.
        const observer = new MutationObserver(schedule);
        observer.observe(main, { childList: true, subtree: true, attributes: true, attributeFilter: ["hidden"] });
        main.addEventListener("input", schedule);
        main.addEventListener("change", schedule);
        scan(main);
    }
    window.askPearlsInventoryPagination = true;
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start, { once: true });
    else start();
})();
