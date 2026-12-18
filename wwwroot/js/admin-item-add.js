// Add Item (/Admin/ItemAdd): the web version of the Android Add Item screen (AdminAddItemActivity).
//  - Picking an item from the catalog fills in its picture, description, level and vocations.
//  - Vocations: ticking Any unticks the others; ticking another one unticks Any.
//  - Live picture preview under the Image URL box.
//  - Price helper: break-even and profit price as you type (same formulas as GoldCalculator on both apps).
//  - Save checks the fields first (same messages as Android). The server checks everything again.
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

    // Every catalog item by name (written into the page by ItemAdd.cshtml).
    const catalog = JSON.parse(document.getElementById('catalog-data').textContent);

    // ===== 1. Picking an item fills in the rest =====

    // The catalog entry whose name matches the text (case ignored), or null.
    function findInCatalog(text) {
        const wanted = text.trim().toLowerCase();
        const name = Object.keys(catalog).find(function (n) { return n.toLowerCase() === wanted; });
        return name ? { name: name, data: catalog[name] } : null;
    }

    let lastFilled = '';   // so typing after a match does not fill the form again and again
    itemInput.addEventListener('input', function () {
        const found = findInCatalog(itemInput.value);
        if (!found || found.name === lastFilled) {
            return;
        }
        lastFilled = found.name;
        itemInput.value = found.name;   // the catalog's spelling

        imageInput.value = found.data.img;
        descriptionInput.value = found.data.description;
        // Level 0 in the catalog means "no level needed"; the form only accepts 1 to 5000, so 0 becomes 1.
        levelInput.value = Math.max(found.data.level, 1);

        // Vocations: untick every box, then tick the item's ones.
        vocationBoxes.forEach(function (box) { box.checked = false; });
        vocationBoxes.forEach(function (box) {
            if (found.data.vocations.indexOf(box.dataset.vocation) !== -1) {
                box.checked = true;
            }
        });
        updatePreview();
    });

    // ===== 4. Vocations: Any or specific ones, never both =====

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

    // ===== 5. Picture preview =====

    // Same rule as Android's ItemImages.isValid: "items/..." or an http(s) link.
    function isValidImage(img) {
        return img.startsWith('items/') || /^https?:\/\//i.test(img);
    }

    // Same rule as Services/Data/ItemImages.cs: "items/x.gif" -> "/images/items/x.gif", links as they are.
    function imageUrl(img) {
        return /^https?:\/\//i.test(img) ? img : '/images/' + img.replace(/^\/+/, '');
    }

    function updatePreview() {
        const img = imageInput.value.trim();
        if (!img || !isValidImage(img)) {
            preview.hidden = true;   // nothing to show (Android hides it too)
            return;
        }
        preview.src = imageUrl(img);
        preview.hidden = false;
    }

    // A link that does not load shows the placeholder picture instead of a broken image.
    preview.addEventListener('error', function () {
        if (preview.getAttribute('src') !== preview.dataset.placeholder) {
            preview.src = preview.dataset.placeholder;
        }
    });
    imageInput.addEventListener('input', updatePreview);

    // ===== 8. Price helper =====

    // CAD per 1,000,000 gold (settings/goldRate). Empty when the rate is not set.
    const calculator = document.getElementById('calculator');
    const rate = parseFloat(calculator.dataset.rate);
    const goldUnit = parseFloat(calculator.dataset.goldUnit) || 1000000;
    const haveRate = rate > 0;

    function round2(value) { return Math.round(value * 100) / 100; }
    function money(value) { return '$ ' + value.toFixed(2) + ' [CAD]'; }

    // GoldCalculator.breakEven(gold, rate): null when there is no rate or no valid gold.
    function breakEven() {
        const gold = Number(goldInput.value);
        if (!haveRate || goldInput.value.trim() === '' || !Number.isInteger(gold) || gold < 0) {
            return null;
        }
        return round2(gold / goldUnit * rate);
    }

    // GoldCalculator.withProfit(breakEven, percent): null when either part is missing.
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

    // Use profit price: copy it into the price box.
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

    // ===== Save: check in the same order as Android, then post =====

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

    // Cancel: back to All Items without saving.
    const cancel = document.getElementById('cancel-btn');
    cancel.addEventListener('click', function () {
        window.location.href = cancel.dataset.url;
    });
});
