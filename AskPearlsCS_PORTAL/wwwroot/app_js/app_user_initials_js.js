(function () {
    "use strict";
    if (window.AskPearlsUserAvatar) return;
    const selector = ".user-dropdown [data-ap-user-initials]";
    const clean = value => {
        const text = String(value ?? "").trim();
        return text === "0" ? "" : text;
    };
    const characters = value => typeof Intl.Segmenter === "function"
        ? Array.from(new Intl.Segmenter(undefined, { granularity: "grapheme" }).segment(value), x => x.segment)
        : Array.from(value);
    function initials(profile) {
        const first = clean(profile.firstName), last = clean(profile.lastName);
        const chars = first && last
            ? [characters(first)[0], characters(last)[0]]
            : characters(first || last || clean(profile.email).split("@")[0]).slice(0, 2);
        return chars.length === 2 ? chars.join("").toUpperCase() : "AP";
    }
    let revision = 0;
    function setProfile(profile) {
        if (!profile || typeof profile !== "object") return;
        ++revision;
        const text = initials(profile);
        document.querySelectorAll(selector).forEach(node => { node.textContent = text; });
    }
    async function loadProfile() {
        if (!document.querySelector(selector)) return;
        const currentRevision = revision;
        try {
            // Read only. The authenticated proxy returns the saved profile and
            // does not alter subscription or notification state.
            const response = await fetch("/Account/Api/settings", {
                method: "GET", headers: { Accept: "application/json" },
                credentials: "same-origin", cache: "no-store"
            });
            if (!response.ok) return;
            const data = await response.json();
            // An older initial GET must not overwrite a newer verified save.
            if (currentRevision === revision && data?.success === true && data.settings)
                setProfile(data.settings);
        } catch (_) { /* Claims-rendered initials remain as fallback. */ }
    }
    window.AskPearlsUserAvatar = Object.freeze({ setProfile });
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", loadProfile, { once: true });
    else loadProfile();
})();
