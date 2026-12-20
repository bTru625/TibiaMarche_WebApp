// Order page: payment countdown and cancel confirm.
document.addEventListener('DOMContentLoaded', function () {
    const countdown = document.getElementById('pay-countdown');
    if (countdown) {
        const expiresAt = Number(countdown.dataset.expires);   // unix ms

        function tick() {
            const left = Math.max(0, expiresAt - Date.now());
            const minutes = Math.floor(left / 60000);
            const seconds = Math.floor((left % 60000) / 1000);
            countdown.textContent = minutes + ':' + String(seconds).padStart(2, '0');

            if (left === 0) {
                clearInterval(timer);
                countdown.textContent = 'time is up';
                // OrderExpiryService runs every minute, reload after that to show it cancelled
                setTimeout(function () { window.location.reload(); }, 60000);
            }
        }

        const timer = setInterval(tick, 1000);
        tick();
    }

    const cancelForm = document.getElementById('cancel-order-form');
    if (cancelForm) {
        cancelForm.addEventListener('submit', function (event) {
            if (!window.confirm('Cancel this order? The items go back to the store.')) {
                event.preventDefault();
            }
        });
    }
});
