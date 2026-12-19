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

    // Every catalog item: [{ name, img }, ...], already sorted by name (Views/Request/Index.cshtml).
    const knownItems = JSON.parse(document.getElementById('known-items-data').textContent);

    // Item box: show the picture and name of the chosen item when it is one we know.
    function updatePreview() {
        const typed = itemInput.value.trim();
        previewName.textContent = typed || 'Your item';

        const known = knownItems.find(function (item) { return item.name.toLowerCase() === typed.toLowerCase(); });
        const img = known ? (known.img || '') : '';

        previewImage.replaceChildren();
        // The server already built the address (see Services/Data/ItemImages.cs): either a local picture
        // ("/images/items/xxx.gif") or a full http(s) URL. Anything else shows the placeholder.
        if (img.startsWith('/images/') || /^https?:\/\//i.test(img)) {
            const picture = document.createElement('img');
            picture.src = img;
            picture.alt = typed;
            picture.className = 'tm-request-img';
            previewImage.appendChild(picture);
        } else {
            const placeholder = document.createElement('span');
            placeholder.className = 'tm-muted';
            placeholder.textContent = '[Image]';
            previewImage.appendChild(placeholder);
        }
    }
    itemInput.addEventListener('change', updatePreview);
    updatePreview();

    // ----- The suggestion list under the Item box (same as Admin > New Item) -----
    // Opens with every name when the box is clicked; typing keeps the names that contain the text.

    const suggestions = document.getElementById('item-suggestions');
    let activeIndex = -1;   // the row picked with the arrow keys (-1 = none)

    function showSuggestions() {
        const typed = itemInput.value.trim().toLowerCase();
        const matches = knownItems.filter(function (item) { return item.name.toLowerCase().includes(typed); });

        suggestions.replaceChildren();
        matches.forEach(function (item) {
            const row = document.createElement('li');
            row.textContent = item.name;
            row.setAttribute('role', 'option');
            // mousedown (not click) runs before the box loses focus, so the list is still there.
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

    // Puts the chosen name in the box, closes the list and updates the preview card.
    function pick(name) {
        itemInput.value = name;
        setOpen(false);
        updatePreview();
    }

    // Highlights a row (arrow keys) and scrolls the list so it can be seen.
    function highlight(index) {
        const rows = suggestions.children;
        if (rows.length === 0) { return; }
        activeIndex = (index + rows.length) % rows.length;   // wraps around at both ends
        Array.from(rows).forEach(function (row, i) { row.classList.toggle('active', i === activeIndex); });
        rows[activeIndex].scrollIntoView({ block: 'nearest' });
    }

    itemInput.addEventListener('input', function () {
        showSuggestions();
        updatePreview();   // typing the full name also shows the picture
    });
    itemInput.addEventListener('focus', showSuggestions);
    // A click on the arrow at the right of the box opens or closes the list, like the Server dropdown.
    // A click on the text only opens it (so clicking to move the cursor doesn't close it).
    // wasOpen is read on mousedown, before the focus event opens the list, so a first click on the
    // arrow of a box without focus opens the list instead of opening and closing it at once.
    let wasOpen = false;
    itemInput.addEventListener('mousedown', function () { wasOpen = !suggestions.hidden; });
    itemInput.addEventListener('click', function (event) {
        const onArrow = event.offsetX >= itemInput.clientWidth - 40;   // the arrow area is about 40px wide
        if (!wasOpen) {
            showSuggestions();
        } else if (onArrow) {
            setOpen(false);
        }
    });
    itemInput.addEventListener('blur', function () { setOpen(false); });
    // Dragging the list's scrollbar must not take the focus away (that would close the list).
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
            event.preventDefault();   // never submit the form from this box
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
