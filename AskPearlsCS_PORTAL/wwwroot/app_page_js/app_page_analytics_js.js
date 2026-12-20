(function () {
    'use strict';
    const root = document.querySelector('.analytics-page');
    if (!root || root.dataset.anInitialized === 'true') return;
    root.dataset.anInitialized = 'true';
    const $ = id => root.querySelector('#' + id);
    const num = v => Number.isFinite(Number(v)) ? Math.max(0, Number(v)) : 0;
    const fmt = v => num(v).toLocaleString();
    const pct = (v, decimals=1) => num(v).toFixed(decimals) + '%';
    const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
    const width = (n,d) => d > 0 ? Math.min(100,100*num(n)/d) : 0;
    let data = null, sequence = 0, controller, toastTimer, activityPage = 1;
    function toast(message) {
        const el = $('anToast'); if (!el) return;
        el.textContent = message; el.classList.add('is-visible');
        clearTimeout(toastTimer); toastTimer = setTimeout(() => el.classList.remove('is-visible'),3000);
    }
    function changeText(id,value) { const el = $(id); if (el) el.textContent = value; }
    function trend(n,p) { n=num(n); p=num(p); if (!p) return n ? 'New' : '0%'; const d=(n-p)/p*100; return (d>=0?'↗ ':'↘ ')+Math.abs(d).toFixed(1)+'%'; }
    function kpis() {
        const t=data.totals,p=data.previous;
        for (const [id,key] of [['anViews','views'],['anInteractions','interactions'],['anRecommendations','recommendations'],['anCompletion','completionRate'],['anCtaClicks','ctaClicks'],['anRecommendationCtr','recommendationCtr']]) {
            changeText(id,key==='completionRate'?pct(t[key]):key==='recommendationCtr'?pct(t[key],2):fmt(t[key]));
            const el=$(id)?.closest('.an-kpi-card')?.querySelector('.an-kpi-foot span:first-child');
            if(el) el.textContent=trend(t[key],p[key]);
        }
    }
    function widgets() {
        const body=$('anWidgetTableBody'); body.replaceChildren();
        for(const w of data.widgets) {
            const tr=document.createElement('tr');
            tr.innerHTML=`<td><div class="an-widget-name"><span class="an-widget-avatar"><i class="bi bi-grid"></i></span><span><strong>${esc(w.name)}</strong><small>${esc(w.publicKey)}</small></span></div></td><td>${fmt(w.views)}</td><td>${fmt(w.interactions)}</td><td class="an-completion-cell"><div class="an-progress-row"><div class="an-progress-track"><div class="an-progress-fill" style="width:${Math.min(100,num(w.completionRate))}%"></div></div><strong>${pct(w.completionRate)}</strong></div></td><td>${fmt(w.recommendations)}</td><td>${fmt(w.ctaClicks)}</td><td>${pct(w.recommendationCtr,2)}</td><td><span class="an-status ${String(w.status).toLowerCase()==='published'?'':'is-draft'}">${esc(w.status)}</span></td>`;
            body.appendChild(tr);
        }
        changeText('anWidgetCount',data.widgets.length+' widget'+(data.widgets.length===1?'':'s'));
        $('anWidgetEmpty').hidden=data.widgets.length>0;
        window.AskPearlsListPager?.sync(body,{rows:':scope > tr',anchor:body.closest('.an-table-scroll'),label:'Widgets',context:JSON.stringify([$('anDateRange').value,$('anWidget').value,$('anActivityType').value])});
    }
    function localTime(value) {
        let s=String(value??''); if(!s) return '—';
        if(!/(Z|[+-]\d{2}:?\d{2})$/i.test(s)) s+='Z';
        const d=new Date(s); return Number.isNaN(d.getTime())?'—':d.toLocaleString();
    }
    function activities() {
        const list=$('anActivityList'); list.replaceChildren();
        const icons={started:'bi-play-circle',completed:'bi-check-circle',recommended:'bi-stars',published:'bi-cloud-check',interaction:'bi-cursor',system:'bi-gear'};
        for(const e of data.activities) {
            const row=document.createElement('div'); row.className='an-activity-row';
            const type=Object.hasOwn(icons,e.type)?e.type:'system';
            row.innerHTML=`<span class="an-activity-icon an-event-${type}"><i class="bi ${icons[type]}"></i></span><div class="an-activity-copy"><strong>${esc(e.title)}</strong><p>${esc(e.detail)}</p></div><div class="an-activity-meta"><time datetime="${esc(e.occurredAtUtc)}">${esc(localTime(e.occurredAtUtc))}</time><span class="an-activity-type">${esc(e.type)}</span></div>`;
            list.appendChild(row);
        }
        const total=num(data.activityTotalCount), pages=num(data.activityTotalPages);
        activityPage=num(data.activityPage)||1;
        const start=total?(activityPage-1)*num(data.activityPageSize)+1:0;
        const end=total?start+data.activities.length-1:0;
        changeText('anActivityCount',fmt(total)+' event'+(total===1?'':'s'));
        changeText('anActivityRange',total?'Showing '+fmt(start)+'–'+fmt(end)+' of '+fmt(total):'No events');
        changeText('anActivityPageLabel',pages?'Page '+activityPage+' of '+pages:'Page 0 of 0');
        $('anActivityFirst').disabled=$('anActivityPrev').disabled=activityPage<=1;
        $('anActivityNext').disabled=$('anActivityLast').disabled=activityPage>=pages;
        $('anActivityEmpty').hidden=data.activities.length>0;
    }
    function funnel() {
        const t=data.totals, host=$('anFunnel'); host.replaceChildren();
        const stages=[['Widget views',t.views,'one'],['Sessions created',t.started,'two'],['Completed',t.completed,'three'],['Recommendation shown',t.recommendations,'four'],['CTA clicks',t.ctaClicks,'five']];
        const base=Math.max(num(t.views),num(t.started),num(t.completed),num(t.recommendations),num(t.ctaClicks));
        for(const [label,n,cls] of stages) {
            const div=document.createElement('div'); div.className='an-funnel-row';
            div.innerHTML=`<div class="an-funnel-label"><span>${label}</span><strong>${fmt(n)}</strong></div><div class="an-funnel-track"><div class="an-funnel-fill an-fill-${cls}" style="width:${width(n,base)}%"></div></div>`;
            host.appendChild(div);
        }
        const note=document.createElement('p'); note.className='an-funnel-note'; note.textContent='Views and sessions created count recorded sessions. Completion rate uses recorded sessions. CTA clicks and recommendations count events, not unique visitors. CTR is clicks ÷ recommendation displays.'; host.appendChild(note);
    }
    function chart() {
        const svg=$('anPerformanceChart'); svg.replaceChildren();
        const rows=data.chart||[]; if(!rows.length)return;
        const NS='http://www.w3.org/2000/svg';
        const add=(tag,attrs,label)=>{const e=document.createElementNS(NS,tag);for(const [k,v] of Object.entries(attrs))e.setAttribute(k,v);if(label!==undefined)e.textContent=label;svg.appendChild(e);return e;};
        const W=680,H=260,L=64,R=30,T=16,B=34;
        svg.setAttribute('viewBox',`0 0 ${W} ${H}`);
        svg.setAttribute('aria-label','Recorded sessions and visitor interactions by UTC day');
        const peak=Math.max(1,...rows.flatMap(r=>[num(r.views),num(r.interactions)]));
        const raw=peak/4, magnitude=10**Math.floor(Math.log10(Math.max(1,raw)));
        const step=Math.max(1,Math.ceil(raw/magnitude)*magnitude), max=step*4;
        const x=i=>L+(W-L-R)*(rows.length===1?.5:i/(rows.length-1));
        const y=n=>T+(H-T-B)*(1-num(n)/max);
        for(let i=0;i<=4;i++) {const yy=y(i*step);add('line',{x1:L,x2:W-R,y1:yy,y2:yy,stroke:'var(--ap-border, #e2e8f0)','stroke-dasharray':'3 4'});add('text',{x:L-8,y:yy+4,'text-anchor':'end'},fmt(i*step));}
        for(const [key,color] of [['views','#0da88b'],['interactions','#6288df']]) {
            add('path',{d:rows.map((r,i)=>(i?'L':'M')+x(i).toFixed(1)+' '+y(r[key]).toFixed(1)).join(' '),stroke:color,fill:'none','stroke-width':3});
            rows.forEach((r,i)=>{const dot=add('circle',{cx:x(i),cy:y(r[key]),r:2.8,fill:color});const title=document.createElementNS(NS,'title');title.textContent=`${r.date} UTC: ${fmt(r[key])} ${key}`;dot.appendChild(title);});
        }
        const count=Math.min(rows.length,7); const indices=new Set(Array.from({length:count},(_,i)=>count===1?0:Math.round(i*(rows.length-1)/(count-1))));
        for(const i of indices)add('text',{x:x(i),y:H-8,'text-anchor':'middle'},String(rows[i].date).slice(5,10));
    }
    async function refresh() {
        const id=++sequence; controller?.abort(); controller=new AbortController(); data=null;
        window.AskPearlsListPager?.suspend($('anWidgetTableBody'));
        for(const id of ['anActivityFirst','anActivityPrev','anActivityNext','anActivityLast']) $(id).disabled=true;
        const exportBtn=$('anExportBtn'); if(exportBtn)exportBtn.disabled=true;
        const qs=new URLSearchParams({days:$('anDateRange').value,widget:$('anWidget').value,activityType:$('anActivityType').value,activityPage:String(activityPage),activityPageSize:$('anActivityPageSize').value});
        try {
            const res=await fetch('/Analytics/Api/dashboard?'+qs,{credentials:'same-origin',headers:{Accept:'application/json'},signal:controller.signal});
            if(!res.ok)throw Error('Unable to load analytics ('+res.status+').');
            const json=await res.json(); if(id!==sequence||!root.isConnected)return;
            if(!json.totals||!json.previous||!Array.isArray(json.widgets)||!Array.isArray(json.activities)||!Number.isInteger(json.activityTotalCount)||!Number.isInteger(json.activityPage)||!Number.isInteger(json.activityPageSize)||!Number.isInteger(json.activityTotalPages)||!Number.isFinite(json.totals.ctaClicks)||!Number.isFinite(json.totals.recommendationCtr))throw Error('Invalid analytics response.');
            data=json;
            const select=$('anWidget'); if(select.value==='all') {select.replaceChildren(new Option('All widgets','all'));for(const w of data.widgets)select.appendChild(new Option(w.name,w.publicKey));}
            root.querySelector('.an-demo-label')?.remove();root.querySelector('.an-funnel-note')?.remove();
            kpis();widgets();activities();funnel();chart();if(exportBtn)exportBtn.disabled=false;
        } catch(e) {if(id===sequence&&e.name!=='AbortError'){data=null;toast(e.message);}}
    }
    ['anDateRange','anWidget','anActivityType','anActivityPageSize'].forEach(id=>$(id)?.addEventListener('change',()=>{activityPage=1;refresh();}));
    $('anActivityFirst').addEventListener('click',()=>{if(data&&activityPage>1){activityPage=1;refresh();}});
    $('anActivityPrev').addEventListener('click',()=>{if(data&&activityPage>1){activityPage--;refresh();}});
    $('anActivityNext').addEventListener('click',()=>{if(data&&activityPage<data.activityTotalPages){activityPage++;refresh();}});
    $('anActivityLast').addEventListener('click',()=>{if(data&&activityPage<data.activityTotalPages){activityPage=data.activityTotalPages;refresh();}});
    $('anResetFilters')?.addEventListener('click',()=>{$('anDateRange').value='30';$('anWidget').value='all';$('anActivityType').value='all';$('anActivityPageSize').value='10';activityPage=1;refresh();});
    $('anExportBtn')?.addEventListener('click',()=>{
        if(!data)return toast('Analytics have not loaded.');
        const rows=[['Widget','Views','Interactions','Started sessions','Completed sessions','Completion rate (%)','Recommendations','CTA clicks','Recommendation CTR (%)','Status'],...data.widgets.map(w=>[w.name,w.views,w.interactions,w.started,w.completed,w.completionRate,w.recommendations,w.ctaClicks,w.recommendationCtr,w.status])];
        const cell=v=>{let s=String(v??'');if(typeof v==='string'&&/^[\s]*[=+\-@\t\r\n]/.test(s))s="'"+s;return '"'+s.replace(/"/g,'""')+'"';};
        const csv=rows.map(r=>r.map(cell).join(',')).join('\r\n');const url=URL.createObjectURL(new Blob(['\ufeff'+csv],{type:'text/csv;charset=utf-8'}));
        const a=document.createElement('a');a.href=url;a.download='askpearls-analytics.csv';a.click();setTimeout(()=>URL.revokeObjectURL(url),1000);
    });
    $('anWidget').replaceChildren(new Option('All widgets','all'));refresh();
})();

