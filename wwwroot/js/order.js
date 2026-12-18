// Order page (/Orders/{id}): the countdown to the end of the payment time, and a confirm before Cancel order.
document.addEventListener('DOMContentLoaded', function () {
    const countdown = document.getElementById('pay-countdown');
    if (countdown) {
        const expiresAt = Number(countdown.dataset.expires);   // Unix milliseconds, from the server

        function tick() {
            const left = Math.max(0, expiresAt - Date.now());
            const minutes = Math.floor(left / 60000);
            const seconds = Math.floor((left % 60000) / 1000);
            countdown.textContent = minutes + ':' + String(seconds).padStart(2, '0');

            if (left === 0) {
                clearInterval(timer);
                countdown.textContent = 'time is up';
                // The server cancels the order within a minute (OrderExpiryService); reload then to show it.
                setTimeout(function () { window.location.reload(); }, 60000);
            }
        }

        const timer = setInterval(tick, 1000);
        tick();
    }

    // Cancel order: ask first, because the items go back to the store for anyone to buy.
    const cancelForm = document.getElementById('cancel-order-form');
    if (cancelForm) {
        cancelForm.addEventListener('submit', function (event) {
            if (!window.confirm('Cancel this order? The items go back to the store.')) {
                event.preventDefault();
            }
        });
    }
});
