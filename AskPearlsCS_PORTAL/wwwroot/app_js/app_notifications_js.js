(function (w) {
 'use strict';
 let pending;
 function confirm(options) {
  if (pending) return Promise.resolve('cancel');
  return new Promise(resolve => {
   const previous = document.activeElement;
   const d = document.createElement('dialog'); d.className='ap-ui-dialog';
   const title=document.createElement('h2'); title.id='ap-ui-dialog-title'; title.textContent=options.title;
   const msg=document.createElement('p'); msg.textContent=options.message;
   const actions=document.createElement('div'); actions.className='ap-ui-actions';
   d.setAttribute('aria-labelledby',title.id); d.append(title,msg,actions);
   function finish(id) { if (!pending) return; pending=null; d.close(); d.remove(); previous?.focus(); resolve(id); }
   pending=d;
   for(const a of options.actions || [{id:'ok',label:'OK'}]) {
    const b=document.createElement('button'); b.type='button'; b.className='ap-ui-button '+(a.id==='save'||a.id==='upgrade'||a.id==='ok'?'ap-ui-primary':a.id==='discard'?'ap-ui-danger':''); b.textContent=a.label; b.onclick=()=>finish(a.id); actions.append(b);
   }
   d.addEventListener('cancel',e=>{e.preventDefault();finish('cancel');});
   document.body.append(d); d.showModal(); (actions.lastElementChild||d).focus();
  });
 }
 function toast(type,options) {
  if(typeof options==='string') options={message:options};
  let host=document.getElementById('ap-ui-toasts'); if(!host){host=document.createElement('div');host.id='ap-ui-toasts';document.body.append(host);}
  const t=document.createElement('div');t.className='ap-ui-toast ap-ui-'+type;t.setAttribute('role',type==='error'?'alert':'status');
  const h=document.createElement('strong');h.textContent=options.title||({success:'Success',error:'Something went wrong',warning:'Attention',info:'Information'}[type]);
  const p=document.createElement('p');p.textContent=options.message||'';t.append(h,p);
  const a=document.createElement('div');a.className='ap-ui-actions';
  for(const item of options.actions||[]){const b=document.createElement('button');b.type='button';b.className='ap-ui-button';b.textContent=item.label;b.onclick=()=>{t.remove();item.run?.();};a.append(b);}
  const close=document.createElement('button');close.type='button';close.className='ap-ui-button';close.textContent='Dismiss';close.onclick=()=>t.remove();a.append(close);t.append(a);host.append(t);
  if(!options.actions?.length && type!=='error')setTimeout(()=>t.remove(),6000);
 }
 async function limitReached(q){return confirm({title:'Widget limit reached',message:`Your ${q.plan||'current'} plan allows ${q.limit} widgets. You are using ${q.used}. Upgrade your plan to create more widgets.`,actions:[{id:'upgrade',label:'View Plans & Pricing'},{id:'cancel',label:'Close'}]});}
 let checking=false;
 async function guardWidget(){if(checking)return false;checking=true;try{const q=await w.AskPearlsWidgetActionBar.getWidgetQuota();if(!q||!Number.isFinite(Number(q.used))||!(q.limit===null||Number.isFinite(Number(q.limit))))throw Error('Usage unavailable');if(w.AskPearlsEntitlements.canCreate(q))return true;const action=await limitReached(q);if(action==='upgrade'){const link=[...document.querySelectorAll('#askPearlsSidebar [data-page]')].find(e=>/Plans\s*&\s*Pricing/i.test(e.textContent));if(link)link.click();else toast('info','Open Subscription & Billing → Plans & Pricing.');}return false;}catch(e){toast('error',{title:'Unable to check widget allowance',message:'Please try again before creating a widget.'});return false;}finally{checking=false;}}
 w.AskPearlsUI=Object.freeze({confirm,limitReached,guardWidget,toast:Object.freeze(Object.fromEntries(['success','error','warning','info'].map(k=>[k,o=>toast(k,o)])))});
})(window);
