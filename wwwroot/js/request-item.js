// Request Item (/Request): click listeners for the two "notify me" options, the item box (preview card)
// and Submit. A guest who presses Submit is sent to Login by the server and returns to this form.
document.addEventListener('DOMContentLoaded', function () {
    const itemInput = document.getElementById('item-input');
    const serverSelect = document.getElementById('server-select');
    const useAccount = document.getElementById('notify-account');
    const useAlt = document.getElementById('notify-alt');
    const altEmail = document.getElementById('alt-email-input');
    const previewName = document.getElementById('item-preview-name');
    const previewImage = document.getElementById('item-preview-image');
    const submit = document.getElementById('request-submit-btn');

    // Notify me: the alternative email box is only active when its option is chosen.
    function syncEmailChoice() {
        altEmail.disabled = !useAlt.checked;
        if (useAlt.checked) { altEmail.focus(); }
    }
    useAccount.addEventListener('click', syncEmailChoice);
    useAlt.addEventListener('click', syncEmailChoice);

    const knownItems = JSON.parse(document.getElementById('known-items-data').textContent);

    // Item box: show the picture and name of the chosen item when it is one we know.
    function updatePreview() {
        const typed = itemInput.value.trim();
        previewName.textContent = typed || 'Your item';

        const known = knownItems.find(function (item) { return item.name.toLowerCase() === typed.toLowerCase(); });
        const img = known ? (known.img || '') : '';

        previewImage.replaceChildren();
        // anything that isn't a picture path or link shows the logo
        if (img.startsWith('/images/') || /^https?:\/\//i.test(img)) {
            const picture = document.createElement('img');
            picture.src = img;
            picture.alt = typed;
            picture.className = 'tm-request-img';
            previewImage.appendChild(picture);
        } else {
            const logo = document.createElement('img');
            logo.src = '/images/logo_tibimarche.png';
            logo.alt = 'TibiMarché';
            logo.className = 'tm-request-logo';
            previewImage.appendChild(logo);
        }
    }
    itemInput.addEventListener('change', updatePreview);
    updatePreview();

    // Suggestion list, same as on Admin > New Item.

    const suggestions = document.getElementById('item-suggestions');
    let activeIndex = -1;   // arrow key selection

    function showSuggestions() {
        const typed = itemInput.value.trim().toLowerCase();
        const matches = knownItems.filter(function (item) { return item.name.toLowerCase().includes(typed); });

        suggestions.replaceChildren();
        matches.forEach(function (item) {
            const row = document.createElement('li');
            row.textContent = item.name;
            row.setAttribute('role', 'option');
            // mousedown fires before blur, click would be too late
            row.addEventListener('mousedown', function (event) {
                event.preventDefault();
                pick(item.name);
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
        updatePreview();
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
        updatePreview();
    });
    itemInput.addEventListener('focus', showSuggestions);
    // Clicking the box toggles the list. wasOpen is checked on mousedown because focus opens
    // the list before click fires, otherwise the first click would open and close it right away.
    let wasOpen = false;
    itemInput.addEventListener('mousedown', function () { wasOpen = !suggestions.hidden; });
    itemInput.addEventListener('click', function () {
        if (!wasOpen) {
            showSuggestions();
        } else {
            setOpen(false);
        }
    });
    itemInput.addEventListener('blur', function () { setOpen(false); });
    // keep focus when dragging the scrollbar, blur would close the list
    suggestions.addEventListener('mousedown', function (event) { event.preventDefault(); });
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

    // Submit: check the form, then post. The server checks everything again.
    submit.addEventListener('click', function () {
        if (!itemInput.value.trim()) {
            window.tm.showNotice('Enter the item you are looking for.', 'danger');
            itemInput.focus();
        } else if (!serverSelect.value) {
            window.tm.showNotice('Choose a server.', 'danger');
            serverSelect.focus();
        } else if (useAlt.checked && !altEmail.checkValidity()) {
            window.tm.showNotice('Enter a valid email address.', 'danger');
            altEmail.focus();
        } else if (useAlt.checked && !altEmail.value.trim()) {
            window.tm.showNotice('Enter the email address to notify.', 'danger');
            altEmail.focus();
        } else {
            window.tm.submitForm('request-form');
        }
    });
});
