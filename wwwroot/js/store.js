// Store search, filters and sort. Only hides/reorders the cards the server already rendered.
// OR inside a group, AND between groups. State goes in the query string so refresh/back keep it.
document.addEventListener('DOMContentLoaded', function () {
    const grid = document.getElementById('store-grid');
    if (!grid) { return; }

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
    const groups = Array.from(panel.querySelectorAll('fieldset[data-filter]'));

    function matchesGroup(card, key, checked) {
        switch (key) {
            case 'voc': {
                // "any" matches every vocation
                const vocations = card.dataset.vocations.split(' ');
                return vocations.includes('any') || checked.some(function (box) { return vocations.includes(box.value); });
            }
            case 'pvp':
                return checked.some(function (box) { return box.value === card.dataset.pvp; });
            case 'srv':
                return checked.some(function (box) { return box.value === card.dataset.server; });
            case 'lvl': {
                const level = Number(card.dataset.level);
                return checked.some(function (box) {
                    return level >= Number(box.dataset.min) && level <= Number(box.dataset.max);
                });
            }
            default:
                return true;
        }
    }

    function readPrice(input) {
        const value = parseFloat(input.value);
        return isNaN(value) ? null : value;
    }

    function apply() {
        const typed = search.value.trim().toLowerCase();
        const min = readPrice(priceMin);
        const max = readPrice(priceMax);

        const active = groups
            .map(function (group) {
                return {
                    key: group.dataset.filter,
                    checked: Array.from(group.querySelectorAll('input[type=checkbox]:checked'))
                };
            })
            .filter(function (g) { return g.checked.length > 0; });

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

        // appendChild on an existing card just moves it
        sortedCards(sort.value).forEach(function (card) { grid.appendChild(card); });

        count.textContent = 'Showing ' + shown + ' of ' + cards.length + ' items';
        noMatch.hidden = shown > 0;

        // "Filters (3)" on the mobile button
        const inUse = active.reduce(function (sum, g) { return sum + g.checked.length; }, 0)
            + (min === null ? 0 : 1) + (max === null ? 0 : 1);
        activeBadge.textContent = inUse > 0 ? '(' + inUse + ')' : '';

        saveToAddress();
    }

    // Ties go by name.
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

    // replaceState so we don't spam the history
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

    // Find box on long lists. Only filters the checkbox list, not the cards. Ticked boxes stay visible.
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
            // Enter ticks the box if only one is left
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

    toggle.addEventListener('click', function () {
        const open = panel.classList.toggle('tm-filter-open');
        toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
    });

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
