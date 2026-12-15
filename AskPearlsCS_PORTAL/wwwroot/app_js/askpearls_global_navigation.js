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
function loadPortalSection (section, options = {}) {
    if (!section) return;
    if (apSectionRequest && apSectionRequest.readyState !== 4) {
        apSectionRequest.abort();
    }
    apSectionRequest = $.ajax({
        url: "/Dashboard/LoadSection",
        type: "GET",
        data: { section },
        success: function (html) {
            if (section === "widget-builder" && options.create === true) {
                localStorage.setItem("askpearls.widgetBuilderMode", "create");
                localStorage.removeItem("askpearls.activeWidgetPublicKey");
            }
            $("#apMainContent").html(html);
            setActiveSidebarItem(section);
            $("#apMainContent").stop(true).scrollTop(0);
            if (section === "notifications") {
                window.AskPearlsNotifications?.loadPage?.();
            }
        },
        error: function (xhr, status) {
            if (status === "abort") return;
            console.error("Section loading failed:", section, xhr.status, xhr.responseText);
            alert("Unable to load this Dashboard section. Check the browser console.");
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
