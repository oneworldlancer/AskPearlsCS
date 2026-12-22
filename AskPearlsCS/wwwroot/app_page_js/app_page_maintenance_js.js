(function () {
    "use strict";
    const page = document.documentElement;
    const key = page.dataset.themeStorage;
    let saved = "";
    try { saved = localStorage.getItem(key) || ""; } catch (_) { }
    page.dataset.theme = saved === "dark" ? "dark" : "light";

    function initialize() {
        const toggle = document.querySelector("[data-theme-toggle]");
        const supportLink = document.querySelector("[data-maintenance-support]");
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
        // Reuse the Portal shared header; support does not depend on the disabled portal.
        const help = document.querySelector(".atelier-header [data-info-open='help']");
        if (help && supportLink) help.addEventListener("click", function () {
            supportLink.click();
        });
    }

    if (document.readyState === "loading")
        document.addEventListener("DOMContentLoaded", initialize, { once: true });
    else initialize();
})();
