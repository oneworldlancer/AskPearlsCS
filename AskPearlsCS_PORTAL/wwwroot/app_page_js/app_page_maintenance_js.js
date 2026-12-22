(function () {
    "use strict";
    const page = document.documentElement;
    const key = page.dataset.themeStorage;
    let saved = "";
    try { saved = localStorage.getItem(key) || ""; } catch (_) { }
    page.dataset.theme = saved === "dark" ? "dark" : "light";

    function initialize() {
        const toggle = document.querySelector("[data-theme-toggle]");
        function update() {
            if (!toggle) return;
            const next = page.dataset.theme === "dark" ? "light" : "dark";
            toggle.setAttribute("aria-label", "Switch to " + next + " theme");
            toggle.title = "Switch to " + next + " theme";
        }
        update();
        if (toggle) toggle.addEventListener("click", function () {
            page.dataset.theme = page.dataset.theme === "dark" ? "light" : "dark";
            try { localStorage.setItem(key, page.dataset.theme); } catch (_) { }
            update();
        });

        const dialog = document.getElementById("maintenance-info");
        if (!dialog || typeof dialog.showModal !== "function") return;
        const title = dialog.querySelector("#maintenance-info-title");
        const panels = Array.from(dialog.querySelectorAll("[data-maintenance-panel]"));
        const email = dialog.querySelector("#maintenance-support-email");
        const status = dialog.querySelector(".maintenance-copy-status");
        const copy = dialog.querySelector("[data-copy-support]");
        let opener = null;

        function openPanel(name, trigger) {
            const selected = panels.find(panel => panel.dataset.maintenancePanel === name);
            if (!selected) return;
            if (!dialog.open) opener = trigger;
            panels.forEach(panel => { panel.hidden = panel !== selected; });
            title.textContent = selected.dataset.title;
            status.textContent = "";
            if (!dialog.open) dialog.showModal();
            dialog.querySelector(".maintenance-dialog-close").focus();
        }

        document.querySelectorAll("[data-maintenance-support], [data-maintenance-open], .atelier-header [data-info-open='help'], .ap-footer [data-view]").forEach(trigger => {
            trigger.addEventListener("click", event => {
                const name = trigger.dataset.maintenanceOpen || trigger.dataset.view || "contact";
                if (!panels.some(panel => panel.dataset.maintenancePanel === name)) return;
                event.preventDefault();
                openPanel(name, trigger);
            });
        });
        dialog.addEventListener("close", () => {
            if (opener) opener.focus();
            opener = null;
        });
        copy.addEventListener("click", async () => {
            try {
                await navigator.clipboard.writeText(email.value);
                status.textContent = "Email address copied.";
            } catch (_) {
                email.focus();
                email.select();
                try {
                    if (document.execCommand("copy")) {
                        status.textContent = "Email address copied.";
                        return;
                    }
                } catch (_) { }
                status.textContent = "Email selected. Copy it using your browser or keyboard.";
            }
        });
    }

    if (document.readyState === "loading")
        document.addEventListener("DOMContentLoaded", initialize, { once: true });
    else initialize();
})();
