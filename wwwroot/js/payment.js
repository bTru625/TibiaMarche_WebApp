// W19: Stripe Payment Element on the order page (/Orders/{id}).
// The server makes the PaymentIntent from the ORDER's total (never from this page); we only get a client secret.
// The order is marked paid by the Stripe webhook, so after paying this page waits for the status to change.
document.addEventListener('DOMContentLoaded', async function () {
    const form = document.getElementById('payment-form');
    if (!form || typeof Stripe === 'undefined') {
        return;
    }
    const orderId = form.dataset.orderId;
    const message = document.getElementById('payment-message');
    const button = document.getElementById('pay-button');
    const orderPath = '/Orders/' + orderId;

    function show(text, isError) {
        message.textContent = text;
        message.className = 'mt-2 ' + (isError ? 'text-danger' : 'tm-muted');
    }

    // Back from Stripe's redirect (3-D Secure etc.): wait for the webhook to mark the order paid, reloading every 2 s.
    const params = new URLSearchParams(window.location.search);
    if (params.has('confirming')) {
        const tries = Number(params.get('confirming')) || 1;
        if (params.get('redirect_status') === 'failed') {
            history.replaceState(null, '', orderPath);
            show('The payment did not go through. You can try again.', true);
        } else {
            form.classList.add('d-none');
            const wait = document.getElementById('payment-waiting');
            wait.classList.remove('d-none');
            if (tries < 15) {
                setTimeout(function () { window.location.replace(orderPath + '?confirming=' + (tries + 1)); }, 2000);
            } else {
                wait.textContent = 'Your payment is taking longer than usual to confirm. Refresh this page in a minute.';
            }
            return;
        }
    }

    let elements;
    let stripe;
    try {
        const response = await fetch('/api/orders/' + orderId + '/payment-intent', { method: 'POST', credentials: 'same-origin' });
        const data = await response.json().catch(function () { return {}; });
        if (!response.ok) {
            show(data.error || 'Could not start the payment. Please try again.', true);
            return;
        }
        stripe = Stripe(data.publishableKey);
        elements = stripe.elements({ clientSecret: data.clientSecret });
        elements.create('payment').mount('#payment-element');
        button.disabled = false;
    } catch (e) {
        show('Could not start the payment. Please try again.', true);
        return;
    }

    form.addEventListener('submit', async function (event) {
        event.preventDefault();
        button.disabled = true;
        show('Processing...', false);

        const result = await stripe.confirmPayment({
            elements: elements,
            confirmParams: { return_url: window.location.origin + orderPath + '?confirming=1' },
            redirect: 'if_required'
        });

        if (result.error) {
            show(result.error.message || 'The payment did not go through.', true);
            button.disabled = false;
            return;
        }
        // Paid without a redirect: now wait for the webhook.
        window.location.replace(orderPath + '?confirming=1');
    });
});
