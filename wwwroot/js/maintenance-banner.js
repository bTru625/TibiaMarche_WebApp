// W22: the maintenance countdown banner (on every page) and the redirects around maintenance.
//
// Reads /Maintenance/Status every 20 seconds and shows:
//   - during the 5-minute warning, to everyone: "Maintenance starts in M:SS" (buyers: finish checking out)
//   - while maintenance is on, to admins only: a countdown to the end (daily) or a count-up (manual)
// Buyers and visitors are sent to /Maintenance when maintenance starts; the maintenance page sends them home when it ends.
(function () {
    var banner = document.getElementById('tm-maintenance-banner');
    if (!banner) { return; }

    var isAdmin = banner.getAttribute('data-admin') === 'true';
    var onMaintenancePage = banner.getAttribute('data-page') === 'maintenance';
    var POLL_MS = 20000;

    var status = null;      // the last answer from the server
    var offset = 0;         // server clock minus this computer's clock (ms)
    var pollTimer = null;
    var quickPollQueued = false;   // so the 1-second render loop asks for ONE quick poll, not one per second

    function pad(n) { return n < 10 ? '0' + n : String(n); }

    // 4:05 or 1:04:05
    function clock(ms) {
        if (ms < 0) { ms = 0; }
        var total = Math.floor(ms / 1000);
        var h = Math.floor(total / 3600);
        var m = Math.floor((total % 3600) / 60);
        var s = total % 60;
        return h > 0 ? h + ':' + pad(m) + ':' + pad(s) : m + ':' + pad(s);
    }

    function show(text, cssClass) {
        banner.textContent = text;
        banner.className = 'tm-maintenance-banner ' + cssClass;
        banner.hidden = false;
    }

    function hide() {
        banner.hidden = true;
        banner.textContent = '';
    }

    function now() { return Date.now() + offset; }

    function render() {
        if (!status || status.phase === 'none') {
            hide();
            if (onMaintenancePage) { window.location.href = '/'; }
            return;
        }

        if (status.phase === 'warning') {
            var left = status.startsAt - now();
            var label = status.kind === 'manual' ? 'Emergency maintenance' : 'Daily maintenance';
            if (isAdmin) {
                show(label + ' starts in ' + clock(left) + '.', 'tm-maintenance-warning');
            } else {
                show(label + ' starts in ' + clock(left) + '. Finish checking out now: orders that are not paid when it starts are cancelled.',
                    'tm-maintenance-warning');
            }
            if (left <= 0) { quickPoll(); }
            return;
        }

        // Active
        if (!isAdmin) {
            // The login page stays usable (admins sign in there); every other page goes to the maintenance page.
            var onLogin = window.location.pathname.toLowerCase().indexOf('/account/login') === 0;
            if (!onMaintenancePage && !onLogin) { window.location.href = '/Maintenance'; }
            hide();
            return;
        }
        if (status.endsAt) {
            var toEnd = status.endsAt - now();
            show('Maintenance is on (daily). It ends in ' + clock(toEnd) + '.', 'tm-maintenance-active');
            if (toEnd <= 0) { quickPoll(); }
        } else {
            show('Maintenance is on (manual). The site has been in maintenance for ' + clock(now() - status.startsAt) + '.', 'tm-maintenance-active');
        }
    }

    function quickPoll() {
        if (!quickPollQueued) {
            quickPollQueued = true;
            pollSoon(1000);
        }
    }

    function poll() {
        quickPollQueued = false;
        fetch('/Maintenance/Status', { cache: 'no-store', credentials: 'same-origin' })
            .then(function (response) { return response.ok ? response.json() : null; })
            .then(function (data) {
                if (data) {
                    status = data;
                    offset = data.now - Date.now();
                    render();
                }
            })
            .catch(function () { /* offline or restarting: keep showing the last state */ })
            .then(function () { pollSoon(POLL_MS); });
    }

    function pollSoon(ms) {
        if (pollTimer) { clearTimeout(pollTimer); }
        pollTimer = setTimeout(poll, ms);
    }

    poll();
    setInterval(render, 1000);
})();
