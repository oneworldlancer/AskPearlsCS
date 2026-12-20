
(function () {
    "use strict";

    function initAskPearlsSidebar () {

        const body = document.body;

        const sidebar =
            document.getElementById("askPearlsSidebar");

        const toggle =
            document.querySelector(
                "body > header.header .sidebar-toggle"
            );

        const backdrop =
            document.getElementById("apSidebarBackdrop");

        if (!sidebar || !toggle || !backdrop) {
            return;
        }

        // Prevent duplicate initialization.

        if (toggle.dataset.apSidebarInitialized === "true") {
            return;
        }

        toggle.dataset.apSidebarInitialized = "true";

        const compactQuery =
            window.matchMedia("(max-width: 1199.98px)");

        function isCompact () {
            return compactQuery.matches;
        }

        function isOpen () {

            if (isCompact()) {
                return body.classList.contains("sidebar-open");
            }

            return !body.classList.contains("sidebar-hidden");
        }

        function syncAccessibility () {

            const expanded = isOpen();

            toggle.setAttribute(
                "aria-controls",
                "askPearlsSidebar"
            );

            toggle.setAttribute(
                "aria-expanded",
                String(expanded)
            );

            toggle.setAttribute(
                "aria-label",
                expanded ? "Close left menu" : "Open left menu"
            );

            toggle.title =
                expanded ? "Close left menu" : "Open left menu";

            backdrop.setAttribute(
                "aria-hidden",
                String(!(isCompact() && expanded))
            );
        }

        function openSidebar () {

            if (isCompact()) {

                body.classList.remove("sidebar-hidden");
                body.classList.add("sidebar-open");

            } else {

                body.classList.remove("sidebar-open");
                body.classList.remove("sidebar-hidden");
            }

            syncAccessibility();
        }

        function closeSidebar () {

            if (isCompact()) {

                body.classList.remove("sidebar-open");

            } else {

                body.classList.remove("sidebar-open");
                body.classList.add("sidebar-hidden");
            }

            syncAccessibility();
        }

        function toggleSidebar () {

            if (isOpen()) {
                closeSidebar();
            } else {
                openSidebar();
            }
        }

        // Capture the toggle click before the older
        // template and inline sidebar handlers receive it.

        document.addEventListener("click", function (event) {

            if (!toggle.contains(event.target)) {
                return;
            }

            event.preventDefault();
            event.stopImmediatePropagation();

            toggleSidebar();

        }, true);

        // Close the compact sidebar by clicking the backdrop.

        backdrop.addEventListener("click", function () {

            if (isCompact()) {

                closeSidebar();
                toggle.focus();
            }
        });

        // Support keyboard dismissal.

        document.addEventListener("keydown", function (event) {

            if (
                event.key === "Escape" &&
                isCompact() &&
                isOpen()
            ) {
                closeSidebar();
                toggle.focus();
            }
        });

        // Close the mobile sidebar after page navigation.

        sidebar.addEventListener("click", function (event) {

            const link = event.target.closest(
                ".ap-nav-link[data-page]"
            );

            if (link && isCompact()) {
                closeSidebar();
            }
        });

        // Reset sidebar state when crossing the breakpoint.

        function handleBreakpointChange () {

            body.classList.remove("sidebar-open");
            body.classList.remove("sidebar-hidden");

            syncAccessibility();
        }

        if (compactQuery.addEventListener) {

            compactQuery.addEventListener(
                "change",
                handleBreakpointChange
            );

        } else {

            compactQuery.addListener(handleBreakpointChange);
        }

        // Keep ARIA state synchronized if another existing
        // Portal component closes the sidebar.

        const observer = new MutationObserver(
            syncAccessibility
        );

        observer.observe(body, {
            attributes: true,
            attributeFilter: [ "class" ]
        });

        syncAccessibility();
    }

    if (document.readyState === "loading") {

        document.addEventListener(
            "DOMContentLoaded",
            initAskPearlsSidebar
        );

    } else {

        initAskPearlsSidebar();
    }

})();
