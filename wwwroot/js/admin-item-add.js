// Add Item page. Picking a catalog item fills the form; validation messages match Android.
document.addEventListener('DOMContentLoaded', function () {
    const itemInput = document.getElementById('item-input');
    const levelInput = document.getElementById('level-input');
    const imageInput = document.getElementById('image-input');
    const preview = document.getElementById('image-preview');
    const descriptionInput = document.getElementById('description-input');
    const goldInput = document.getElementById('gold-input');
    const profitInput = document.getElementById('profit-input');
    const priceInput = document.getElementById('price-input');
    const breakEvenOut = document.getElementById('break-even');
    const profitOut = document.getElementById('profit-price');
    const vocationBoxes = Array.from(document.querySelectorAll('[data-vocation]'));

    const catalog = JSON.parse(document.getElementById('catalog-data').textContent);

    function findInCatalog(text) {
        const wanted = text.trim().toLowerCase();
        const name = Object.keys(catalog).find(function (n) { return n.toLowerCase() === wanted; });
        return name ? { name: name, data: catalog[name] } : null;
    }

    let lastFilled = '';   // don't refill on every keystroke after a match

    function fillFromCatalog() {
        const found = findInCatalog(itemInput.value);
        if (!found || found.name === lastFilled) {
            return;
        }
        lastFilled = found.name;
        itemInput.value = found.name;

        imageInput.value = found.data.img;
        descriptionInput.value = found.data.description;
        // catalog uses 0 for no level, the form needs at least 1
        levelInput.value = Math.max(found.data.level, 1);

        vocationBoxes.forEach(function (box) { box.checked = false; });
        vocationBoxes.forEach(function (box) {
            if (found.data.vocations.indexOf(box.dataset.vocation) !== -1) {
                box.checked = true;
            }
        });
        updatePreview();
    }

    const suggestions = document.getElementById('item-suggestions');
    const allNames = Object.keys(catalog);   // already sorted
    let activeIndex = -1;                    // arrow key selection

    function showSuggestions() {
        const typed = itemInput.value.trim().toLowerCase();
        const matches = allNames.filter(function (name) { return name.toLowerCase().indexOf(typed) !== -1; });

        suggestions.innerHTML = '';
        matches.forEach(function (name) {
            const row = document.createElement('li');
            row.textContent = name;
            row.setAttribute('role', 'option');
            // mousedown fires before blur, click would be too late
            row.addEventListener('mousedown', function (event) {
                event.preventDefault();
                pick(name);
            });
            suggestions.appendChild(row);
        });
        activeIndex = -1;
        setOpen(matches.length > 0);
    }

    function setOpen(open) {
        suggestions.hidden = !open;
        itemInput.setAttribute('aria-expanded', String(open));
    }

    function pick(name) {
        itemInput.value = name;
        setOpen(false);
        fillFromCatalog();
    }

    function highlight(index) {
        const rows = suggestions.children;
        if (rows.length === 0) { return; }
        activeIndex = (index + rows.length) % rows.length;   // wrap around
        Array.from(rows).forEach(function (row, i) { row.classList.toggle('active', i === activeIndex); });
        rows[activeIndex].scrollIntoView({ block: 'nearest' });
    }

    itemInput.addEventListener('input', function () {
        showSuggestions();
        fillFromCatalog();
    });
    itemInput.addEventListener('focus', showSuggestions);
    itemInput.addEventListener('blur', function () { setOpen(false); });
    itemInput.addEventListener('keydown', function (event) {
        if (event.key === 'ArrowDown') {
            event.preventDefault();
            if (suggestions.hidden) { showSuggestions(); }
            highlight(activeIndex + 1);
        } else if (event.key === 'ArrowUp') {
            event.preventDefault();
            highlight(activeIndex - 1);
        } else if (event.key === 'Enter') {
            event.preventDefault();   // don't submit on Enter
            if (!suggestions.hidden && activeIndex >= 0) {
                pick(suggestions.children[activeIndex].textContent);
            }
        } else if (event.key === 'Escape') {
            setOpen(false);
        }
    });

    // Any or specific vocations, never both

    vocationBoxes.forEach(function (box) {
        box.addEventListener('change', function () {
            if (!box.checked) {
                return;
            }
            const isAny = box.dataset.vocation === 'ANY';
            vocationBoxes.forEach(function (other) {
                const clash = isAny ? other.dataset.vocation !== 'ANY' : other.dataset.vocation === 'ANY';
                if (clash) {
                    other.checked = false;
                }
            });
        });
    });

    // same as Android's ItemImages.isValid
    function isValidImage(img) {
        return img.startsWith('items/') || /^https?:\/\//i.test(img);
    }

    // same as ItemImages.cs on the server
    function imageUrl(img) {
        return /^https?:\/\//i.test(img) ? img : '/images/' + img.replace(/^\/+/, '');
    }

    function updatePreview() {
        const img = imageInput.value.trim();
        if (!img || !isValidImage(img)) {
            preview.hidden = true;
            return;
        }
        preview.src = imageUrl(img);
        preview.hidden = false;
    }

    // broken link -> placeholder
    preview.addEventListener('error', function () {
        if (preview.getAttribute('src') !== preview.dataset.placeholder) {
            preview.src = preview.dataset.placeholder;
        }
    });
    imageInput.addEventListener('input', updatePreview);

    // CAD per 1M gold, empty if not set
    const calculator = document.getElementById('calculator');
    const rate = parseFloat(calculator.dataset.rate);
    const goldUnit = parseFloat(calculator.dataset.goldUnit) || 1000000;
    const haveRate = rate > 0;

    function round2(value) { return Math.round(value * 100) / 100; }
    function money(value) { return '$ ' + value.toFixed(2) + ' [CAD]'; }

    // GoldCalculator.breakEven
    function breakEven() {
        const gold = Number(goldInput.value);
        if (!haveRate || goldInput.value.trim() === '' || !Number.isInteger(gold) || gold < 0) {
            return null;
        }
        return round2(gold / goldUnit * rate);
    }

    // GoldCalculator.withProfit
    function profitPrice() {
        const even = breakEven();
        const percent = parseFloat(profitInput.value);
        if (even === null || !(percent >= 0)) {
            return null;
        }
        return round2(even * (1 + percent / 100));
    }

    function updateCalculator() {
        const even = breakEven();
        const withProfit = profitPrice();
        breakEvenOut.textContent = even === null ? 'n/a' : money(even);
        profitOut.textContent = withProfit === null ? 'n/a' : money(withProfit);
    }

    goldInput.addEventListener('input', updateCalculator);
    profitInput.addEventListener('input', updateCalculator);
    updateCalculator();

    document.getElementById('use-profit-btn').addEventListener('click', function () {
        const withProfit = profitPrice();
        if (withProfit === null) {
            window.tm.showNotice(haveRate
                ? 'Gold paid must be a whole number of 0 or more.'
                : 'The gold rate is not set, so prices cannot be calculated. You can still type a price.', 'danger');
            return;
        }
        priceInput.value = withProfit.toFixed(2);
    });

    // Same checks and order as Android. The server validates again anyway.

    function fail(message, field) {
        window.tm.showNotice(message, 'danger');
        if (field) { field.focus(); }
    }

    document.getElementById('save-btn').addEventListener('click', function () {
        const level = Number(levelInput.value);
        const gold = Number(goldInput.value);
        const price = parseFloat(priceInput.value);
        const img = imageInput.value.trim();

        if (!findInCatalog(itemInput.value)) {
            fail('Choose an item.', itemInput);
        } else if (!document.getElementById('server-input').value) {
            fail('Choose a server.', document.getElementById('server-input'));
        } else if (levelInput.value.trim() === '' || !Number.isInteger(level) || level < 1 || level > 5000) {
            fail('Level must be between 1 and 5000.', levelInput);
        } else if (!vocationBoxes.some(function (box) { return box.checked; })) {
            fail('Choose at least one vocation.', vocationBoxes[0]);
        } else if (img && !isValidImage(img)) {
            fail('The image must be a catalog picture (items/…) or a link starting with http:// or https://.', imageInput);
        } else if (goldInput.value.trim() === '' || !Number.isInteger(gold) || gold < 0 || gold > 2147483647) {
            fail('Gold paid must be a whole number of 0 or more.', goldInput);
        } else if (!(price > 0) || price > 1000000) {
            fail('Price must be greater than 0.', priceInput);
        } else {
            window.tm.submitForm('add-form');
        }
    });

    const cancel = document.getElementById('cancel-btn');
    cancel.addEventListener('click', function () {
        window.location.href = cancel.dataset.url;
    });
});
