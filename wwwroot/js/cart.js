// Cart (/Cart): click listener for Checkout. Checkout is not built yet, so it only shows a message.
document.addEventListener('DOMContentLoaded', function () {
    const checkout = document.getElementById('checkout-btn');
    if (checkout) {
        checkout.addEventListener('click', function () {
            window.tm.showNotice('Checkout is coming soon');
        });
    }
});
