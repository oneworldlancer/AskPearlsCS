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
    const avatarStates = new WeakMap();
    function normalizeGoogleAvatarUrl(value) {
        if (typeof value !== "string") return null;
        const text = value.trim();
        if (!text || text.length > 2048 || /[\s\u0000-\u001f\u007f\\]/u.test(text)) return null;
        try {
            const url = new URL(text);
            const host = url.hostname.toLowerCase();
            if (url.protocol !== "https:" || url.port || url.username || url.password || url.hash ||
                !(host === "googleusercontent.com" || host.endsWith(".googleusercontent.com"))) return null;
            return url.href.length <= 2048 ? url.href : null;
        } catch (_) { return null; }
    }
    function renderAvatar(node, value, fallback) {
        if (!node) return;
        const url = normalizeGoogleAvatarUrl(value);
        if (!url) {
            avatarStates.delete(node);
            node.textContent = fallback;
            return;
        }
        const old = avatarStates.get(node);
        if (old && old.url === url) {
            old.text.nodeValue = fallback;
            return;
        }
        const text = document.createTextNode(fallback);
        const state = { url, text };
        avatarStates.set(node, state);
        node.replaceChildren(text);
        const img = document.createElement("img");
        img.className = "ap-avatar-photo";
        img.alt = "";
        img.referrerPolicy = "no-referrer";
        img.decoding = "async";
        img.hidden = true;
        img.addEventListener("load", () => {
            if (avatarStates.get(node) !== state) return;
            img.hidden = false;
            node.replaceChildren(img);
        }, { once: true });
        img.addEventListener("error", () => {
            if (avatarStates.get(node) !== state) return;
            node.replaceChildren(text);
        }, { once: true });
        node.appendChild(img);
        img.src = url;
    }
    let revision = 0;
    function setProfile(profile) {
        if (!profile || typeof profile !== "object") return;
        ++revision;
        const text = initials(profile);
        document.querySelectorAll(selector).forEach(node => renderAvatar(node, profile.googleAvatarImageUrl, text));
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
    window.AskPearlsUserAvatar = Object.freeze({ setProfile, renderAvatar });
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", loadProfile, { once: true });
    else loadProfile();
})();
