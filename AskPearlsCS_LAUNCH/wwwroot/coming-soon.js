const root=document.documentElement, theme=document.querySelector('#theme');
function apply(t){root.dataset.theme=t;theme.setAttribute('aria-label',`Switch to ${t==='dark'?'light':'dark'} theme`)}
try{apply(localStorage.getItem('askpearls-public-theme')==='light'?'light':'dark')}catch{apply('dark')}
theme.addEventListener('click',()=>{const t=root.dataset.theme==='dark'?'light':'dark';apply(t);try{localStorage.setItem('askpearls-public-theme',t)}catch{}});
const form=document.querySelector('#signup'), statusEl=document.querySelector('#status'), submit=document.querySelector('#submit');
form.addEventListener('submit',async e=>{e.preventDefault();if(submit.disabled || !form.reportValidity())return;submit.disabled=true;statusEl.className='';statusEl.textContent='Submitting…';try{const r=await fetch('/api/early-access',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({email:document.querySelector('#email').value.trim(),consent:document.querySelector('#consent').checked})});const data=await r.json().catch(()=>({}));if(!r.ok)throw new Error(r.status===429?'Too many attempts. Please try again later.':(data.message||'Unable to register right now. Please try again.'));statusEl.textContent='Thank you! Your early access request has been received.';form.reset();if (window.askPearlsUpdateCounter) window.askPearlsUpdateCounter(data); else document.dispatchEvent(new CustomEvent('askpearls:registered',{detail:data}))}catch(err){statusEl.className='error';statusEl.textContent=err.message}finally{submit.disabled=false}});

// Reload the current landing page, preserving its URL and query string.
document.querySelector('#brandHome').addEventListener('click', event => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    window.location.reload();
});
