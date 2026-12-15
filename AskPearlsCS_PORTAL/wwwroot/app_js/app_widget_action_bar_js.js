(function (window) {
    'use strict';
    const modes = {
        empty: ['Start building your next widget', 'Select an existing widget or create a new one.', 'Create New Widget', 'bi-plus-lg'],
        selected: ['Build another decision experience', 'Keep working on this widget or create a new one.', 'Create New Widget', 'bi-plus-lg'],
        dirty: ['You have unsaved changes', 'Save your draft before starting another widget, or discard your changes.', 'Create New Widget', 'bi-plus-lg'],
        creating: ['Creating a new widget', 'Complete your widget details and save the draft, or cancel creation.', 'Cancel Creation', 'bi-x-lg'],
        saved: ['Your widget draft is saved', 'Continue editing this widget or start building another one.', 'Create Another Widget', 'bi-plus-lg'],
        limit: ['Widget limit reached', 'Manage your existing widgets or upgrade your subscription to create more.', 'Upgrade Plan', 'bi-arrow-up-circle']
    };
    function mount(root, onAction) {
        const bar = root.querySelector('[data-widget-action-bar]');
        if (!bar) return null;
        const button = bar.querySelector('[data-widget-action-button]');
        let mode = 'empty';
        function render(next, busy) {
            mode = modes[next] ? next : 'empty';
            const [title, description, label, icon] = modes[mode];
            bar.querySelector('[data-widget-action-title]').textContent = title;
            bar.querySelector('[data-widget-action-description]').textContent = description;
            button.querySelector('span').textContent = label;
            button.querySelector('i').className = 'bi ' + icon;
            button.disabled = Boolean(busy);
        }
        button.addEventListener('click', () => { if (!button.disabled) onAction(mode); });
        return { render };
    }
    async function getWidgetQuota() {
        const response = await fetch('/Account/Api/billing/overview', {
            credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' }
        });
        if (!response.ok) throw new Error('Subscription usage unavailable');
        const data = await response.json();
        const quota = data.current?.resources?.find(item => item.code === 'widgets');
        if (!quota || quota.limit === undefined || quota.used == null) return null;
        return quota;
    }
    window.AskPearlsWidgetActionBar = Object.freeze({ mount, getWidgetQuota });
})(window);
