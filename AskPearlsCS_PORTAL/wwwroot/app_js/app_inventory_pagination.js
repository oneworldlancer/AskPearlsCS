(function () {
    "use strict";

    // Each page explicitly calls sync after its own list renderer.
    // This file is safe to load from both the layout and AJAX partials.
    if (window.AskPearlsListPager) return;
    const sizes = [5, 10, 25, 50, 100];
    const states = new WeakMap();
    const display = new WeakMap();
    const fmt = n => n.toLocaleString();
    const hiddenClass = "ap-page-row-hidden";

    function element(tag, cls, text) {
        const n = document.createElement(tag);
        if (cls) n.className = cls;
        if (text !== undefined) n.textContent = text;
        return n;
    }
    // The CSS class supplies normal styling. Inline display also prevents
    // off-page items becoming visible if a partial's stylesheet is absent.
    function hideRow(row, hide) {
        if (!row) return;
        if (hide) {
            if (!display.has(row)) {
                display.set(row, {
                    value: row.style.getPropertyValue("display"),
                    priority: row.style.getPropertyPriority("display")
                });
            }
            row.classList.add(hiddenClass);
            row.style.setProperty("display", "none", "important");
        } else if (display.has(row)) {
            const old = display.get(row);
            row.classList.remove(hiddenClass);
            if (old.value) row.style.setProperty("display", old.value, old.priority);
            else row.style.removeProperty("display");
            display.delete(row);
        }
    }
    function rows(state) {
        return Array.from(state.target.querySelectorAll(state.options.rows));
    }
    function render(state) {
        const items = rows(state);
        const total = items.length;
        const pages = Math.max(1, Math.ceil(total / state.size));
        state.page = Math.max(1, Math.min(state.page, pages));
        const start = (state.page - 1) * state.size;
        const end = Math.min(start + state.size, total);
        items.forEach((row, index) => {
            const outside = index < start || index >= end;
            hideRow(row, outside);
            if (state.options.relatedNext)
                hideRow(row.nextElementSibling?.matches(state.options.relatedNext) ? row.nextElementSibling : null, outside);
            if (state.options.relatedPrevious)
                hideRow(row.previousElementSibling?.matches(state.options.relatedPrevious) ? row.previousElementSibling : null, outside || index === start);
        });
        state.pages = pages;
        state.nav.hidden = total === 0 || state.suspended;
        state.range.textContent = total ? "Showing " + fmt(start + 1) + "–" + fmt(end) + " of " + fmt(total) : "No items";
        state.pageLabel.textContent = total ? "Page " + fmt(state.page) + " of " + fmt(pages) : "Page 0 of 0";
        state.first.disabled = state.prev.disabled = state.page === 1;
        state.next.disabled = state.last.disabled = state.page >= pages;
    }
    function create(target, options) {
        const state = {target, options, page:1, size:options.size || 10, pages:1, context:null, selected:null, suspended:false};
        // Outer nav must remain hideable even if Bootstrap uses d-flex !important.
        const nav = element("nav", "ap-list-pager-shell");
        nav.setAttribute("aria-label", options.label + " pagination");
        const layout = element("div", "ap-inventory-pager d-flex flex-wrap align-items-center justify-content-between gap-2 border-top mt-2 pt-2 small");
        const label = element("label", "ap-inventory-page-size d-flex flex-wrap align-items-center gap-2 mb-0");
        const select = element("select", "form-select form-select-sm w-auto");
        select.setAttribute("aria-label", options.label + " per page");
        sizes.forEach(size => {
            const opt = element("option", "", String(size));
            opt.value = String(size);
            select.append(opt);
        });
        select.value = String(state.size);
        label.append(element("span", "", options.label + " per page"), select);
        const range=element("span", "ap-inventory-range");
        range.setAttribute("aria-live","polite");
        const controls=element("div", "ap-inventory-page-controls d-flex flex-wrap align-items-center gap-2");
        const pageLabel=element("span", "ap-inventory-page-label");
        const button = (label, icon, fallback, page) => {
            const btn = element("button","btn btn-outline-secondary btn-sm ap-inventory-page-button");
            btn.type="button";btn.title=label;btn.setAttribute("aria-label",label);
            // Text glyphs work even if the icon font is not loaded.
            btn.textContent=fallback;
            btn.addEventListener("click",()=>{state.page=page();render(state);});
            return btn;
        };
        const first=button("First page","bi-chevron-double-left","«",()=>1);
        const prev=button("Previous page","bi-chevron-left","‹",()=>state.page-1);
        const next=button("Next page","bi-chevron-right","›",()=>state.page+1);
        const last=button("Last page","bi-chevron-double-right","»",()=>state.pages);
        controls.append(first,prev,pageLabel,next,last);
        layout.append(label,range,controls);nav.append(layout);
        Object.assign(state,{nav,range,pageLabel,first,prev,next,last,select});
        select.addEventListener("change",()=>{const value=Number(select.value);if(!sizes.includes(value))return;state.size=value;state.page=1;render(state);});
        // Native HTML validation still validates off-page controls. Reveal the
        // first invalid row before the browser tries to focus it.
        let invalidPending=false;
        target.addEventListener("invalid",event=>{
            if(invalidPending)return;
            const row=rows(state).find(r=>r.contains(event.target));
            if(!row)return;
            invalidPending=true;reveal(target,row);
            queueMicrotask(()=>{invalidPending=false;});
        },true);
        states.set(target,state);
        return state;
    }
    function sync(target,options) {
        if(!target)return;
        let state=states.get(target);
        if(!state)state=create(target,options);
        state.options=options;
        const context=String(options.context??"");
        if(state.context!==context || options.reset){state.page=1;state.selected=null;state.context=context;}
        if(options.selected){
            const items=rows(state);
            const index=items.findIndex(r=>r.matches(options.selected));
            const item=index>=0?items[index]:null;
            const key=item?(item.dataset.selectQuestion??item.id??String(index)):null;
            if(key!==state.selected && index>=0)state.page=Math.floor(index/state.size)+1;
            state.selected=key;
        }
        const anchor=options.anchor||(target.tagName === "TBODY" ? target.closest("table") : target)||target;
        // Keep footer out of the actual list so forms and row counters remain valid.
        if(anchor.nextElementSibling!==state.nav)anchor.after(state.nav);
        state.suspended=false;
        render(state);
    }
    function suspend(target) {
        const state=states.get(target);
        if(state){state.suspended=true;state.nav.hidden=true;}
    }
    function reveal(target,node) {
        const state=states.get(target);
        if(!state)return;
        const index=rows(state).findIndex(r=>r===node||r.contains(node));
        if(index<0)return;
        state.page=Math.floor(index/state.size)+1;render(state);
    }
    function reset(target) {
        const state=states.get(target);
        if(state){state.page=1;state.selected=null;render(state);}
    }
    window.AskPearlsListPager={sync,suspend,reveal,reset};
    // Kept for compatibility with older layouts checking this guard.
    window.askPearlsInventoryPagination=true;
})();
