(() => {
'use strict';
const el=(tag,text,cls)=>{const n=document.createElement(tag);if(text!=null)n.textContent=text;if(cls)n.className=cls;return n;};
const card=(title,...nodes)=>{const n=el('article',null,'ap-card ap-billing-card');n.append(el('h3',title,'ap-card-title'),...nodes);return n;};
const grid=(...nodes)=>{const n=el('div',null,'ap-billing-grid');n.append(...nodes);return n;};
const date=v=>v&&Number.isFinite(Date.parse(v))?new Date(v).toLocaleDateString():'Not scheduled';
const money=v=>v==null?'Not configured':new Intl.NumberFormat('en-US',{style:'currency',currency:'USD'}).format(v);
const btn=(label,fn)=>{const n=el('button',label,'btn btn-outline-secondary');n.type='button';n.disabled=!fn;if(fn)n.addEventListener('click',fn);return n;};
const nav=(label,page)=>btn(label,()=>window.loadPortalSection?.(page));
const line=(label,value)=>el('p',label+': '+(value??'Unavailable'));
function usage(c){const nodes=[line('Widgets',`${c.widgetsCreated??'—'} / ${c.widgetLimit??'Unlimited'}`)];if(c.widgetLimit>0){const p=el('progress');p.max=c.widgetLimit;p.value=Math.min(p.max,Math.max(0,c.widgetsCreated||0));nodes.push(p);}nodes.push(line('Remaining',c.widgetsRemaining??'Unlimited'));return card('Widget usage',...nodes);}
function plans(root,body,d){const list=el('div',null,'ap-billing-plan-grid');for(const p of d.plans||[]){const current=d.current.isProvisioned&&String(d.current.status).toLowerCase()==='active'&&[p.name,p.code].some(v=>String(v).toLowerCase()===String(d.current.plan).toLowerCase());const n=card(p.name,el('strong',money(p.monthlyPriceUsd),'ap-billing-plan-price'),el('small',' / month'),el('p',p.description));n.classList.add('ap-billing-plan');if(current)n.classList.add('is-current');const features=el('ul',null,'ap-billing-plan-features');for(const l of p.limits||[])features.append(el('li',String(l.code).replace(/[_-]/g,' ')+': '+(l.value??'Unlimited')));n.append(features);const allowed=!current&&d.checkoutEnabled===true&&p.monthlyPriceUsd>0&&String(d.current.plan).toLowerCase()==='free'&&typeof window.askPearlsPaddleCheckout==='function'&&!!window.Paddle;const action=btn(current?'Current plan':allowed?'Select plan':'Checkout unavailable',allowed?async()=>{const buttons=list.querySelectorAll('button:not(:disabled)');buttons.forEach(b=>b.disabled=true);try{const token=root.querySelector('input[name="__RequestVerificationToken"]')?.value;if(!token)throw Error('Missing security token');await window.askPearlsPaddleCheckout(p.code,'month',token);root.querySelector('[data-billing-status]').textContent='Checkout opened. Refresh after payment confirmation. Your plan changes only after server verification.';}catch(e){root.querySelector('[data-billing-status]').textContent=e.message;buttons.forEach(b=>b.disabled=false);}}:null);const ranks={free:0,starter:1,professional:2,premium:3};const from=String(d.current.plan).toLowerCase(),to=String(p.code).toLowerCase();const canPreview=!current&&d.current.isProvisioned&&String(d.current.status).toLowerCase()==='active'&&ranks[from]>0&&ranks[to]>ranks[from];n.append(canPreview?btn('Preview upgrade',()=>previewUpgrade(root,to)):action);list.append(n);}body.append(list);if(!list.children.length)body.append(el('p','No plans configured.'));}

async function previewUpgrade(root,plan){
 const status=root.querySelector('[data-billing-status]');
 if(root.dataset.upgradeBusy==='1')return;
 root.dataset.upgradeBusy='1';status.textContent='Retrieving Paddle upgrade preview…';
 try{
  const r=await fetch('/Account/Api/subscription-upgrade/preview/'+encodeURIComponent(plan),{credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'}});
  if(!r.ok)throw Error('Upgrade preview unavailable ('+r.status+').');
  const d=await r.json();if(d.previewOnly!==true||d.targetPlan!==plan)throw Error('Invalid preview.');
  const f=(v,c)=>amount({totalMinor:v,currency:c});const a=d.summary||{},i=d.immediate||{},n=d.next||{},rec=d.recurring||{};
  const dialog=el('dialog',null,'ap-card ap-billing-card');dialog.style.cssText='max-width:min(520px,90vw);width:100%;color:inherit;background:var(--bs-body-bg,#12251e);border:1px solid #16866f;padding:24px;border-radius:16px;';
  dialog.append(el('h3','Upgrade preview: '+plan),line('New charges',f(a.chargeMinor,a.currency)),line('Prorated credit',f(a.creditMinor,a.currency)),line('Net change ('+(a.action||'unknown')+')',f(a.amountMinor,a.currency)),line('Immediate transaction balance',f(i.balanceMinor,i.currency)),line('Tax',f(i.taxMinor,i.currency)),line('Next payment',f(n.grandTotalMinor,n.currency)),line('Recurring payment',f(rec.grandTotalMinor,rec.currency)),line('Next billing date',date(d.nextBilledAt)),el('p','Confirm to charge the saved payment method. Your plan changes after verified payment.'));
  const confirm=btn('Confirm & Pay '+f(i.balanceMinor,i.currency),async()=>{
   const token=root.querySelector('input[name="__RequestVerificationToken"]')?.value;
   if(!token){status.textContent='Missing security token.';return;}
   confirm.disabled=true;
   try{
    const response=await fetch('/Account/Api/subscription-upgrade/confirm/'+encodeURIComponent(plan),{method:'POST',credentials:'same-origin',headers:{'Content-Type':'application/json',RequestVerificationToken:token},body:JSON.stringify({amountMinor:i.balanceMinor,currency:i.currency})});
    if(response.status!==202)throw Error('Upgrade not confirmed ('+response.status+'). Refresh and contact support if pending; do not repeat payment.');
    dialog.close();status.textContent='Upgrade submitted. Awaiting verified payment. Refresh shortly.';
   }catch(e){dialog.close();status.textContent=e.message;}
  });
  confirm.disabled=!(a.action==='charge'&&i.currency==='USD'&&Number(i.balanceMinor)>0);
  dialog.append(btn('Cancel',()=>dialog.close()),confirm);dialog.addEventListener('close',()=>dialog.remove(),{once:true});root.append(dialog);dialog.showModal();status.textContent='';
 }catch(e){status.textContent=e.message;}finally{root.dataset.upgradeBusy='0';}
}

const management='/Account/Api/billing-management';
async function managementRequest(path,options={}){
 const r=await fetch(management+path,{credentials:'same-origin',cache:'no-store',...options,headers:{Accept:'application/json',...options.headers}});
 if(!r.ok)throw Error(r.status===404?'No billing record is available for this account.':`Billing request failed (${r.status}).`);
 return r.json();
}
function amount(t){
 try{const f=new Intl.NumberFormat('en-US',{style:'currency',currency:t.currency});const digits=f.resolvedOptions().maximumFractionDigits;const n=Number(t.totalMinor);return t.totalMinor!=null&&t.totalMinor!==''&&Number.isSafeInteger(n)?f.format(n/10**digits):'Unavailable';}catch{return 'Unavailable';}
}
async function openDocument(root,button,path,portal=false){
 const status=root.querySelector('[data-billing-status]');
 const tab=window.open('about:blank','_blank');
 if(!tab){status.textContent='Allow popups to open billing documents.';return;}
 tab.opener=null;button.disabled=true;
 try{
 const token=root.querySelector('input[name="__RequestVerificationToken"]')?.value;
 if(portal&&!token)throw Error('Missing security token.');
 const result=await managementRequest(path,portal?{method:'POST',headers:{RequestVerificationToken:token}}:{});
 const url=new URL(result.url);const host=url.hostname.toLowerCase();
 if(url.protocol!=='https:'||url.username||url.password||url.port||!(host==='paddle.com'||host.endsWith('.paddle.com')||(!portal&&host==='s3.us-east-1.amazonaws.com')))throw Error('Invalid billing link.');
 tab.location.replace(url.href);status.textContent='';
 }catch(e){tab.close();status.textContent=e.message;}finally{button.disabled=false;}
}
async function transactionTable(root,invoiceOnly){
 const rows=await managementRequest('/transactions');if(!Array.isArray(rows))throw Error('Invalid transaction response.');
 const items=rows.filter(t=>t.status==='completed'&&(!invoiceOnly||t.invoiceNumber));
 if(!items.length)return el('p',invoiceOnly?'No invoices available.':'No payments available.');
 const wrap=el('div',null,'table-responsive');const table=el('table',null,'table align-middle');const head=el('thead'),tr=el('tr');
 for(const label of ['Invoice','Date','Status','Total','Action']){const th=el('th',label);th.scope='col';tr.append(th);}head.append(tr);table.append(head);
 const tbody=el('tbody');for(const t of items){const row=el('tr');for(const value of [t.invoiceNumber||'—',date(t.date),t.status||'Unknown',amount(t)])row.append(el('td',value));const cell=el('td');const can=t.status==='completed'&&/^txn_[a-zA-Z0-9]{1,64}$/.test(t.id||'');const action=btn('Download PDF',can?()=>openDocument(root,action,'/invoice/'+encodeURIComponent(t.id)):null);cell.append(action);row.append(cell);tbody.append(row);}table.append(tbody);wrap.append(table);return wrap;
}

async function load(root){if(root.dataset.busy==='1')return;root.dataset.busy='1';const status=root.querySelector('[data-billing-status]'),body=root.querySelector('[data-billing-content]'),refresh=root.querySelector('[data-billing-refresh]');if(refresh)refresh.disabled=true;status.textContent='Loading account information…';try{const r=await fetch('/Account/Api/billing/overview',{credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'}});if(!r.ok)throw Error('Request failed ('+r.status+')');const d=await r.json();if(!root.isConnected)return;const c=d.current;if(!c)throw Error('Subscription unavailable');body.replaceChildren();status.textContent='';switch(root.dataset.billingSection){case 'subscription':body.append(grid(card('Current plan',el('strong',c.plan),line('Status',c.status),line('Period ends',date(c.currentPeriodEndUtc)),nav('View plans','subscription-plans')),usage(c)),card('Subscription history',...(d.history||[]).map(h=>el('p',`${h.plan} · ${h.status} · ${date(h.createdAtUtc)}`))));break;case 'subscription-plans':plans(root,body,d);break;case 'subscription-usage':body.append(grid(usage(c)),card('Additional allowances',el('p','Live domain and session counters are not available from the current API.')));break;case 'billing-payments':body.append(grid(card('Payment provider',el('p',d.paymentStatus)),card('Subscription',line('Plan',c.plan),line('Period ends',date(c.currentPeriodEndUtc)))),card('Payment history',await transactionTable(root,false)));break;case 'billing-invoices':body.append(card('Invoices & receipts',await transactionTable(root,true)));break;case 'billing-settings':{const manage=btn('Open secure billing portal',()=>openDocument(root,manage,'/portal',true));body.append(card('Payment settings',el('p','Manage your payment methods and subscription through Paddle.'),manage));}break;}}catch(e){status.textContent='Unable to load billing information. '+e.message;}finally{root.dataset.busy='0';if(refresh)refresh.disabled=false;}}
const initialized = new WeakSet();
function scan(){
 document.querySelectorAll('[data-billing-section]').forEach(root=>{
  if(initialized.has(root))return;
  if(!root.querySelector('[data-billing-status]')||!root.querySelector('[data-billing-content]'))return;
  initialized.add(root);
  root.querySelector('[data-billing-refresh]')?.addEventListener('click',()=>load(root));
  load(root);
 });
}
function start(){
 if(window.__askPearlsBillingObserver)return;
 window.__askPearlsBillingObserver=new MutationObserver(scan);
 window.__askPearlsBillingObserver.observe(document.body,{childList:true,subtree:true});
 scan();
}
if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',start,{once:true});else start();
})();
