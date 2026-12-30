/* Server-backed publishing readiness. The publish endpoint revalidates independently. */
(function () {
    'use strict';
    const root = document.querySelector('.publish-embed-page');
    if (!root || root.dataset.peGuardInitialized === 'true') return;
    const select = root.querySelector('#peWidgetSelect');
    const button = root.querySelector('#pePublishBtn');
    const reason = root.querySelector('#pePublishReason');
    const domains = root.querySelector('#peDomainList');
    if (!select || !button || !reason || !domains) return;
    root.dataset.peGuardInitialized = 'true';
    const list = document.createElement('ul');
    list.className = 'pe-readiness-errors';
    list.hidden = true;

    const retry = document.createElement('button');
    retry.type = 'button';
    retry.className = 'btn btn-sm btn-outline-secondary pe-readiness-retry';
    retry.textContent = 'Check publishing readiness';

    const readinessRow = document.createElement('div');
    readinessRow.className = 'pe-card pe-readiness-panel';

    const content = document.createElement('div');
    content.className = 'pe-readiness-content';
    content.setAttribute('role', 'status');
    content.setAttribute('aria-live', 'polite');
    content.setAttribute('aria-atomic', 'true');

    reason.insertAdjacentElement('beforebegin', readinessRow);
    reason.removeAttribute('role');
    reason.removeAttribute('aria-live');
    content.append(reason, list);
    readinessRow.append(content, retry);
    let sequence = 0, eligible = false, checkedKey = '', timer, controller;
    const canCheck = () => !!select.value && root.dataset.peSelectedKey === select.value && root.dataset.peHasDraft === 'true' && root.dataset.peBusy === 'false';
    function show(message, status, errors = []) {
        const allowed = status === 'passed';
        eligible = allowed;
        // Use explicit readiness states, not eligible=false (which also
        // describes loading and the no-selection state).
        readinessRow.dataset.readiness = status;
        root.dataset.peReadiness = status;
        root.dataset.peReadinessKey = select.value;
        reason.textContent = message;
        reason.dataset.eligible = String(allowed);
        list.replaceChildren();
        for (const error of errors) {
            const li = document.createElement('li');
            li.textContent = String(error);
            list.appendChild(li);
        }
        list.hidden = !errors.length;
        button.disabled = !allowed;
        button.setAttribute('aria-disabled', String(!allowed));
        button.title = message;
        retry.disabled = !canCheck();
        root.dispatchEvent(new Event('pe-readiness-change'));
    }
    function cancel() {
        ++sequence;
        controller?.abort();
        clearTimeout(timer);
        checkedKey = '';
    }
    function idle() {
        const busy = root.dataset.peBusy === 'true';
        if (!select.value) {
            show('Select a widget to check publishing readiness.', 'idle');
        } else if (busy || root.dataset.peSelectedKey !== select.value) {
            show('Updating widget status…', 'pending');
        } else if (root.dataset.peHasLive === 'true') {
            show('Your widget is live. No pending draft changes.', 'live');
        } else {
            show('Save a draft before publishing.', 'blocked');
        }
    }
    async function refresh() {
        cancel();
        if (!root.isConnected) return;
        if (!canCheck()) { idle(); return; }
        const key = select.value, id = sequence;
        show('Checking publishing requirements…', 'pending');
        retry.disabled = true;
        controller = new AbortController();
        try {
            const response = await fetch('/Widget/Api/widgets/' + encodeURIComponent(key) + '/publishing-readiness', {
                credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' }, signal: controller.signal
            });
            const data = await response.json();
            if (id !== sequence || select.value !== key || !root.isConnected || !canCheck()) return;
            checkedKey = key;
            const errors = Array.isArray(data.errors) ? data.errors : [];
            if (response.ok && data.success === true && data.ready === true && !errors.length) {
                show('All server publishing checks passed. Draft version ' + String(data.versionNumber ?? '') + ' is ready.', 'passed');
            } else if (errors.length || (response.ok && data.success === true && data.ready === false)) {
                show(errors.length ? 'Complete the following publishing requirements:' : (data.message || 'Publishing requirements are incomplete.'), 'blocked', errors);
            } else {
                show(data.message || 'Unable to verify publishing readiness. Please retry.', 'error');
            }
        } catch (error) {
            if (id === sequence && error.name !== 'AbortError' && root.isConnected && canCheck()) show('Unable to check publishing readiness. Please retry.', 'error');
        }
    }
    function invalidate() {
        cancel();
        if (!root.isConnected) return;
        if (!canCheck()) { idle(); return; }
        show('Publishing requirements changed. Checking again…', 'pending');
        timer = setTimeout(refresh, 200);
    }
    select.addEventListener('change', invalidate);
    retry.addEventListener('click', refresh);
    new MutationObserver(invalidate).observe(domains, {childList:true, subtree:true, characterData:true});
    new MutationObserver(invalidate).observe(select, {childList:true});
    new MutationObserver(invalidate).observe(root, {attributes:true, attributeFilter:['data-pe-selected-key','data-pe-has-draft','data-pe-has-live','data-pe-busy']});
    new MutationObserver(() => {
        if ((!eligible || checkedKey !== select.value || !canCheck()) && !button.disabled) button.disabled = true;
    }).observe(button, {attributes:true, attributeFilter:['disabled']});
    button.addEventListener('click', event => {
        if (!eligible || checkedKey !== select.value || !canCheck()) {
            event.preventDefault(); event.stopImmediatePropagation();
        }
    }, true);
    invalidate();
})();

