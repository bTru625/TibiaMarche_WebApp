// Store (/): the search box and the filter panel decide which item cards are shown, and in what order.
// The cards are already on the page (built by the server, see Views/Home/Index.cshtml); this script only
// hides, shows and reorders them. Nothing is reloaded.
//
// How the filters combine:
//   - inside one group the checked boxes are OR  (Knight OR Druid)
//   - between groups it is AND                   (Knight AND Open PvP AND 100–199)
//   - a group with nothing checked doesn't filter
//   - the search box and the Min/Max price work together with the boxes.
//
// The choices are kept in the address bar (?voc=knight,druid&pvp=OPEN_PVP&lvl=100-199&min=5&max=50&sort=price-asc)
// so a refresh or the back button shows the same filtered list.
document.addEventListener('DOMContentLoaded', function () {
    const grid = document.getElementById('store-grid');
    if (!grid) { return; }   // no items (or no database): nothing to filter

    const search = document.getElementById('store-search');
    const sort = document.getElementById('store-sort');
    const priceMin = document.getElementById('store-price-min');
    const priceMax = document.getElementById('store-price-max');
    const count = document.getElementById('store-count');
    const noMatch = document.getElementById('store-no-match');
    const clear = document.getElementById('store-clear');
    const panel = document.getElementById('store-filters');
    const toggle = document.getElementById('store-filter-toggle');
    const activeBadge = document.getElementById('store-filter-active');

    const cards = Array.from(grid.querySelectorAll('.tm-store-card'));
    // Each checkbox group: <fieldset data-filter="voc|pvp|srv|lvl"> (Views/Home/_StoreFilterGroup.cshtml).
    const groups = Array.from(panel.querySelectorAll('fieldset[data-filter]'));

    // ---------- Does one card pass one group? ----------
    // "checked" is the list of checked boxes in that group (never empty here).
    function matchesGroup(card, key, checked) {
        switch (key) {
            case 'voc': {
                // data-vocations is "knight druid", or "any" (usable by every vocation, so it always matches).
                const vocations = card.dataset.vocations.split(' ');
                return vocations.includes('any') || checked.some(function (box) { return vocations.includes(box.value); });
            }
            case 'pvp':
                return checked.some(function (box) { return box.value === card.dataset.pvp; });
            case 'srv':
                return checked.some(function (box) { return box.value === card.dataset.server; });
            case 'lvl': {
                // Each level box carries its range in data-min / data-max (from HomeController).
                const level = Number(card.dataset.level);
                return checked.some(function (box) {
                    return level >= Number(box.dataset.min) && level <= Number(box.dataset.max);
                });
            }
            default:
                return true;
        }
    }

    // A price box as a number, or null when it is empty or not a number.
    function readPrice(input) {
        const value = parseFloat(input.value);
        return isNaN(value) ? null : value;
    }

    // ---------- The one function that applies everything ----------
    function apply() {
        const typed = search.value.trim().toLowerCase();
        const min = readPrice(priceMin);
        const max = readPrice(priceMax);

        // The checked boxes of each group; groups with nothing checked are left out (they don't filter).
        const active = groups
            .map(function (group) {
                return {
                    key: group.dataset.filter,
                    checked: Array.from(group.querySelectorAll('input[type=checkbox]:checked'))
                };
            })
            .filter(function (g) { return g.checked.length > 0; });

        // 1. Hide or show each card.
        let shown = 0;
        cards.forEach(function (card) {
            const price = Number(card.dataset.price);
            const matches =
                card.dataset.name.includes(typed) &&
                (min === null || price >= min) &&
                (max === null || price <= max) &&
                active.every(function (g) { return matchesGroup(card, g.key, g.checked); });

            card.hidden = !matches;
            if (matches) { shown++; }
        });

        // 2. Reorder the cards (appending a card that is already in the grid moves it to the end).
        sortedCards(sort.value).forEach(function (card) { grid.appendChild(card); });

        // 3. "Showing X of Y items" and "No items match your filters".
        count.textContent = 'Showing ' + shown + ' of ' + cards.length + ' items';
        noMatch.hidden = shown > 0;

        // 4. On phones the Filters button shows how many boxes/prices are in use, e.g. "Filters (3)".
        const inUse = active.reduce(function (sum, g) { return sum + g.checked.length; }, 0)
            + (min === null ? 0 : 1) + (max === null ? 0 : 1);
        activeBadge.textContent = inUse > 0 ? '(' + inUse + ')' : '';

        saveToAddress();
    }

    // The cards in the chosen order. Ties (same price or level) are sorted by name.
    function sortedCards(order) {
        function byName(a, b) { return a.dataset.name.localeCompare(b.dataset.name); }
        function byNumber(field, direction) {
            return function (a, b) {
                const diff = (Number(a.dataset[field]) - Number(b.dataset[field])) * direction;
                return diff !== 0 ? diff : byName(a, b);
            };
        }

        const compare = {
            'price-asc': byNumber('price', 1),
            'price-desc': byNumber('price', -1),
            'level-asc': byNumber('level', 1)
        }[order] || byName;

        return cards.slice().sort(compare);
    }

    // ---------- Address bar ----------
    // Writes the current choices into the query string without adding a history entry.
    function saveToAddress() {
        const params = new URLSearchParams();
        if (search.value.trim()) { params.set('q', search.value.trim()); }
        groups.forEach(function (group) {
            const values = Array.from(group.querySelectorAll('input[type=checkbox]:checked'))
                .map(function (box) { return box.value; });
            if (values.length > 0) { params.set(group.dataset.filter, values.join(',')); }
        });
        if (priceMin.value) { params.set('min', priceMin.value); }
        if (priceMax.value) { params.set('max', priceMax.value); }
        if (sort.value !== 'name') { params.set('sort', sort.value); }

        const query = params.toString();
        history.replaceState(null, '', window.location.pathname + (query ? '?' + query : ''));
    }

    // Reads the query string when the page opens and ticks the matching boxes.
    function loadFromAddress() {
        const params = new URLSearchParams(window.location.search);
        search.value = params.get('q') || '';
        groups.forEach(function (group) {
            const wanted = (params.get(group.dataset.filter) || '').split(',');
            group.querySelectorAll('input[type=checkbox]').forEach(function (box) {
                box.checked = wanted.includes(box.value);
            });
        });
        priceMin.value = params.get('min') || '';
        priceMax.value = params.get('max') || '';
        const order = params.get('sort');
        sort.value = Array.from(sort.options).some(function (o) { return o.value === order; }) ? order : 'name';
    }

    // ---------- "Find a server" box on long lists ----------
    // Hides the names that don't contain the typed text. It only helps find a box: it doesn't filter
    // the cards and isn't saved in the address. A ticked box always stays visible so it can be unticked.
    function findInList(group) {
        const find = group.querySelector('.tm-filter-find');
        if (!find) { return; }
        const typed = find.value.trim().toLowerCase();
        let visible = 0;
        group.querySelectorAll('.tm-filter-check').forEach(function (row) {
            const box = row.querySelector('input');
            const show = box.checked || box.value.toLowerCase().includes(typed);
            row.hidden = !show;
            if (show) { visible++; }
        });
        group.querySelector('.tm-filter-none').hidden = visible > 0;
    }

    groups.forEach(function (group) {
        const find = group.querySelector('.tm-filter-find');
        if (find) {
            find.addEventListener('input', function () { findInList(group); });
            // Enter in the box ticks the only name left, e.g. type "nociva" + Enter.
            find.addEventListener('keydown', function (event) {
                if (event.key !== 'Enter') { return; }
                event.preventDefault();
                const left = Array.from(group.querySelectorAll('.tm-filter-check:not([hidden]) input:not(:checked)'));
                if (left.length === 1) {
                    left[0].checked = true;
                    find.value = '';
                    findInList(group);
                    apply();
                }
            });
        }
    });

    // ---------- Clear filters ----------
    clear.addEventListener('click', function () {
        panel.querySelectorAll('input[type=checkbox]').forEach(function (box) { box.checked = false; });
        panel.querySelectorAll('.tm-filter-find').forEach(function (find) { find.value = ''; });
        groups.forEach(findInList);
        priceMin.value = '';
        priceMax.value = '';
        search.value = '';
        sort.value = 'name';
        apply();
    });

    // ---------- Phones: the Filters button opens / closes the panel ----------
    toggle.addEventListener('click', function () {
        const open = panel.classList.toggle('tm-filter-open');
        toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
    });

    // Any change re-applies everything.
    search.addEventListener('input', apply);
    sort.addEventListener('change', apply);
    priceMin.addEventListener('input', apply);
    priceMax.addEventListener('input', apply);
    panel.addEventListener('change', function (event) {
        if (event.target.type === 'checkbox') { apply(); }
    });

    loadFromAddress();
    apply();
});
