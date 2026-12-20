// Spell effect GIFs (list in /data/effects.json). Random attack on add/remove cart, fireworks after paying.
// The server drops a #page-effect div only right after the action, so a refresh doesn't replay it.
(function () {
    window.tm = window.tm || {};

    let effectsList = null;

    function loadEffects() {
        if (!effectsList) {
            effectsList = fetch('/data/effects.json')
                .then(function (response) { return response.ok ? response.json() : []; })
                .catch(function () { return []; });
        }
        return effectsList;
    }

    function randomFrom(list) {
        return list[Math.floor(Math.random() * list.length)];
    }

    // Centred on (x, y) in window coords. Resolves when the animation is done, before the fade.
    function showAt(effect, x, y, sizeTarget, maxMs) {
        const scale = Math.max(1, Math.round(sizeTarget / Math.max(effect.width, effect.height)));
        const img = document.createElement('img');
        // ?t= forces the GIF to restart from frame 1
        img.src = '/images/' + effect.file + '?t=' + Date.now();
        img.alt = '';
        img.className = 'tm-effect';
        img.style.width = (effect.width * scale) + 'px';
        img.style.height = (effect.height * scale) + 'px';
        img.style.left = (x - effect.width * scale / 2) + 'px';
        img.style.top = (y - effect.height * scale / 2) + 'px';
        document.body.appendChild(img);

        // min 0.9s or the short ones are hard to see
        const showFor = Math.min(Math.max(effect.durationMs, 900), maxMs);
        setTimeout(function () { img.classList.add('tm-effect-out'); }, showFor);
        setTimeout(function () { img.remove(); }, showFor + 300);

        return new Promise(function (done) { setTimeout(done, showFor); });
    }

    function centreOf(element, scrollTo) {
        // hidden by a filter, fall back to the middle of the screen
        if (element && element.offsetParent !== null) {
            if (scrollTo) { element.scrollIntoView({ block: 'center', behavior: 'instant' }); }
            const box = element.getBoundingClientRect();
            return [box.left + box.width / 2, box.top + box.height / 2];
        }
        return [window.innerWidth / 2, window.innerHeight / 2];
    }

    function reducedMotion() {
        return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    }

    window.tm.playCartEffect = function (element, scrollTo) {
        if (reducedMotion()) { return Promise.resolve(); }
        return loadEffects().then(function (effects) {
            const attacks = effects.filter(function (e) { return e.type !== 'fireworks'; });
            if (attacks.length === 0) { return; }
            const point = centreOf(element, scrollTo);
            return showAt(randomFrom(attacks), point[0], point[1], 128, 2500);
        });
    };

    window.tm.playFireworks = function () {
        if (reducedMotion()) { return; }
        loadEffects().then(function (effects) {
            const fireworks = effects.filter(function (e) { return e.type === 'fireworks'; });
            if (fireworks.length === 0) { return; }
            for (let i = 0; i < 8; i++) {
                setTimeout(function () {
                    // keep away from the edges
                    const x = window.innerWidth * (0.1 + Math.random() * 0.8);
                    const y = window.innerHeight * (0.15 + Math.random() * 0.6);
                    showAt(randomFrom(fireworks), x, y, 192, 3800);
                }, i * 450);
            }
        });
    };

    document.addEventListener('DOMContentLoaded', function () {
        const marker = document.getElementById('page-effect');
        if (marker && marker.dataset.effect === 'paid') {
            window.tm.playFireworks();
            // drop ?confirming so a refresh doesn't replay
            history.replaceState(null, '', window.location.pathname);
        } else if (marker && marker.dataset.effect === 'add') {
            const card = document.querySelector('[data-item-id="' + marker.dataset.item + '"] .tm-store-picture');
            window.tm.playCartEffect(card, true);
        }

        // Trash buttons: play the effect, then submit. Capped at 2.5s in case the GIF is slow.
        document.querySelectorAll('form[data-effect-on-submit]').forEach(function (form) {
            form.addEventListener('submit', function (event) {
                if (form.dataset.sending) { return; }
                event.preventDefault();
                form.dataset.sending = 'true';
                const button = form.querySelector('button[type=submit]');
                button.disabled = true;

                const effect = window.tm.playCartEffect(button, false);
                const limit = new Promise(function (done) { setTimeout(done, 2500); });
                Promise.race([effect, limit]).then(function () { form.submit(); });
            });
        });
    });
})();
