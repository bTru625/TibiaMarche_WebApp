// Tibia spell effects shown over the page for a moment (pictures in wwwroot/images/effects).
// The list with each effect's size and length is wwwroot/data/effects.json:
//   { "name": ..., "type": "attack" | "fireworks", "file": "effects/xxx.gif", "width", "height", "frames", "durationMs" }
//
//   - Add to cart: one random "attack" effect (never fireworks) over the item's card, after the page reloads.
//   - Remove from cart: one random "attack" effect over the trash button, right after the click; the form
//     is sent when the effect ends (forms with data-effect-on-submit, see Views/Cart/Index.cshtml).
//   - Purchase complete (order paid): fireworks only.
//
// After a reload the page says what to play in a hidden <div id="page-effect" data-effect="add|paid" data-item="12">,
// written by the server only right after the action, so a refresh doesn't play it again.
// Nothing is shown when the buyer's system asks for less motion (prefers-reduced-motion).
(function () {
    window.tm = window.tm || {};

    let effectsList = null;   // effects.json, read once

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

    // ---------- Showing an effect ----------

    // Shows one effect centred on the point (x, y) of the window, then removes it.
    // The pictures are tiny pixel art (32px), so they are scaled up to about sizeTarget px with crisp pixels.
    // Returns a Promise that finishes when the animation has played (before it fades out).
    function showAt(effect, x, y, sizeTarget, maxMs) {
        const scale = Math.max(1, Math.round(sizeTarget / Math.max(effect.width, effect.height)));
        const img = document.createElement('img');
        // "?t=" makes the browser start the GIF from its first frame even if it was shown before.
        img.src = '/images/' + effect.file + '?t=' + Date.now();
        img.alt = '';
        img.className = 'tm-effect';
        img.style.width = (effect.width * scale) + 'px';
        img.style.height = (effect.height * scale) + 'px';
        img.style.left = (x - effect.width * scale / 2) + 'px';
        img.style.top = (y - effect.height * scale / 2) + 'px';
        document.body.appendChild(img);

        // Show it for one run of the animation (at least 0.9 s so very short ones can be seen).
        const showFor = Math.min(Math.max(effect.durationMs, 900), maxMs);
        setTimeout(function () { img.classList.add('tm-effect-out'); }, showFor);
        setTimeout(function () { img.remove(); }, showFor + 300);

        return new Promise(function (done) { setTimeout(done, showFor); });
    }

    // The middle of an element in window coordinates, or the middle of the window when there is no element.
    function centreOf(element, scrollTo) {
        // A card hidden by a filter has no size: use the middle of the screen instead.
        if (element && element.offsetParent !== null) {
            // The store opens at the top after "Add to cart"; bring the card back into view first.
            if (scrollTo) { element.scrollIntoView({ block: 'center', behavior: 'instant' }); }
            const box = element.getBoundingClientRect();
            return [box.left + box.width / 2, box.top + box.height / 2];
        }
        return [window.innerWidth / 2, window.innerHeight / 2];
    }

    function reducedMotion() {
        return window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    }

    /**
     * One random attack effect (never fireworks) over the element, or the middle of the screen.
     * scrollTo: bring the element into view first. Returns a Promise that finishes when the effect has played.
     */
    window.tm.playCartEffect = function (element, scrollTo) {
        if (reducedMotion()) { return Promise.resolve(); }
        return loadEffects().then(function (effects) {
            const attacks = effects.filter(function (e) { return e.type !== 'fireworks'; });
            if (attacks.length === 0) { return; }
            const point = centreOf(element, scrollTo);
            return showAt(randomFrom(attacks), point[0], point[1], 128, 2500);
        });
    };

    /** Purchase complete: several fireworks bursts at random places on the screen for about 4 seconds. */
    window.tm.playFireworks = function () {
        if (reducedMotion()) { return; }
        loadEffects().then(function (effects) {
            const fireworks = effects.filter(function (e) { return e.type === 'fireworks'; });
            if (fireworks.length === 0) { return; }
            for (let i = 0; i < 8; i++) {
                setTimeout(function () {
                    // Anywhere in the middle 80% of the screen, so a burst is never cut off at the edge.
                    const x = window.innerWidth * (0.1 + Math.random() * 0.8);
                    const y = window.innerHeight * (0.15 + Math.random() * 0.6);
                    showAt(randomFrom(fireworks), x, y, 192, 3800);
                }, i * 450);
            }
        });
    };

    document.addEventListener('DOMContentLoaded', function () {
        // After a reload: play what the page asks for (see the comment at the top).
        const marker = document.getElementById('page-effect');
        if (marker && marker.dataset.effect === 'paid') {
            window.tm.playFireworks();
            // The order page was opened with ?confirming=N (payment.js); remove it so a refresh doesn't replay.
            history.replaceState(null, '', window.location.pathname);
        } else if (marker && marker.dataset.effect === 'add') {
            const card = document.querySelector('[data-item-id="' + marker.dataset.item + '"] .tm-store-picture');
            window.tm.playCartEffect(card, true);
        }

        // Right after a click: forms with data-effect-on-submit (the cart's trash buttons) play the effect over
        // their button first, then are sent. At most 2.5 s, so a slow picture never blocks the removal.
        document.querySelectorAll('form[data-effect-on-submit]').forEach(function (form) {
            form.addEventListener('submit', function (event) {
                if (form.dataset.sending) { return; }   // already on its way
                event.preventDefault();
                form.dataset.sending = 'true';
                const button = form.querySelector('button[type=submit]');
                button.disabled = true;                  // no double clicks while the effect plays

                const effect = window.tm.playCartEffect(button, false);
                const limit = new Promise(function (done) { setTimeout(done, 2500); });
                Promise.race([effect, limit]).then(function () { form.submit(); });
            });
        });
    });
})();
