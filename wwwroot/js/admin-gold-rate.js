// Gold rate (/Admin/GoldRate): Save checks the number, then posts the form. The server checks again.
document.addEventListener('DOMContentLoaded', function () {
    const save = document.getElementById('gold-rate-save');
    const input = document.getElementById('gold-rate-input');
    if (!save || !input) { return; }

    function submitRate() {
        const rate = parseFloat(input.value);
        if (!(rate > 0)) {
            window.tm.showNotice('Enter a gold rate greater than 0.', 'danger');
            input.focus();
            return;
        }
        window.tm.submitForm('gold-rate-form');
    }

    save.addEventListener('click', submitRate);
    input.addEventListener('keydown', function (event) {
        if (event.key === 'Enter') { event.preventDefault(); submitRate(); }
    });
});
