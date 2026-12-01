(() => {
'use strict';
let busy = false;
window.askPearlsPaddleCheckout = async function(planCode, billingInterval, antiforgeryToken) {
    if (busy) throw new Error('Checkout request already in progress.');
    if (!window.Paddle) throw new Error('Paddle.js is not loaded.');
    if (!antiforgeryToken || billingInterval !== 'month') throw new Error('Invalid checkout request.');
    busy = true;
    try {
        const response = await fetch('/Account/Api/paddle/checkout', {method:'POST',credentials:'same-origin',headers:{'Content-Type':'application/json','RequestVerificationToken':antiforgeryToken},body:JSON.stringify({planCode,billingInterval})});
        if (!response.ok) throw new Error('Checkout unavailable (' + response.status + '). An existing checkout may need reconciliation.');
        const data = await response.json();
        if (data.environment !== 'Sandbox' || !data.transactionId?.startsWith('txn_') || !data.clientSideToken?.startsWith('test_')) throw new Error('Invalid sandbox checkout response.');
        if (!window.askPearlsPaddleInitialized) {
            Paddle.Environment.set('sandbox');
            Paddle.Initialize({token:data.clientSideToken});
            window.askPearlsPaddleInitialized = true;
        }
        Paddle.Checkout.open({transactionId:data.transactionId});
    } finally { busy = false; }
};
})();
