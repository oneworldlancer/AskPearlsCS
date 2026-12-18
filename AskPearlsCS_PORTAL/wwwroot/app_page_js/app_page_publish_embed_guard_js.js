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
    list.hidden = true;
    reason.insertAdjacentElement('afterend', list);
    reason.setAttribute('aria-live', 'polite');
    const retry = document.createElement('button');
    retry.type = 'button';
    retry.className = 'btn btn-sm btn-outline-secondary';
    retry.textContent = 'Check publishing readiness';

    const readinessRow = document.createElement('div');

    readinessRow.className =
        'd-flex align-items-center justify-content-between flex-wrap gap-3 mb-3';

    reason.insertAdjacentElement('beforebegin', readinessRow);

    reason.classList.add('mb-0', 'flex-grow-1');

    retry.classList.add('ms-auto', 'flex-shrink-0');

    readinessRow.appendChild(reason);
    readinessRow.appendChild(retry);

    readinessRow.insertAdjacentElement('afterend', list);

    let sequence = 0, eligible = false, checkedKey = '', timer, controller;
    function show(message, allowed, errors = []) {
        eligible = allowed;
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
    }
    async function refresh() {
        const key = select.value, id = ++sequence;
        controller?.abort();
        checkedKey = '';
        show(key ? 'Checking publishing requirements…' : 'Select a widget to check publishing readiness.', false);
        if (!key) return;
        controller = new AbortController();
        try {
            const response = await fetch('/Widget/Api/widgets/' + encodeURIComponent(key) + '/publishing-readiness', {
                credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' }, signal: controller.signal
            });
            const data = await response.json();
            if (id !== sequence || select.value !== key || !root.isConnected) return;
            checkedKey = key;
            if (response.ok && data.success === true && data.ready === true) {
                show('All server publishing checks passed. Draft version ' + String(data.versionNumber ?? '') + ' is ready.', true);
            } else {
                const errors = Array.isArray(data.errors) ? data.errors : [];
                show(errors.length ? 'Complete the following publishing requirements:' : (data.message || 'Unable to verify publishing readiness.'), false, errors);
            }
        } catch (error) {
            if (id === sequence && error.name !== 'AbortError') show('Unable to check publishing readiness. Please retry.', false);
        }
    }
    function invalidate() {
        ++sequence; controller?.abort(); checkedKey = '';
        show('Publishing requirements changed. Checking again…', false);
        clearTimeout(timer); timer = setTimeout(refresh, 200);
    }
    select.addEventListener('change', invalidate);
    retry.addEventListener('click', refresh);
    new MutationObserver(invalidate).observe(domains, {childList:true, subtree:true, characterData:true});
    new MutationObserver(invalidate).observe(select, {childList:true});
    new MutationObserver(() => {
        if ((!eligible || checkedKey !== select.value) && !button.disabled) button.disabled = true;
    }).observe(button, {attributes:true, attributeFilter:['disabled']});
    button.addEventListener('click', event => {
        if (!eligible || checkedKey !== select.value) {
            event.preventDefault(); event.stopImmediatePropagation();
        }
    }, true);
    void refresh();
})();
