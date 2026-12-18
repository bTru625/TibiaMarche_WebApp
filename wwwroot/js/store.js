// Store (/): the search box filters the item cards by name while the buyer types.
// The cards are already on the page (built by the server); this only hides the ones that don't match.
document.addEventListener('DOMContentLoaded', function () {
    const search = document.getElementById('store-search');
    const cards = document.querySelectorAll('.tm-store-card');
    const noMatch = document.getElementById('store-no-match');

    function filter() {
        const typed = search.value.trim().toLowerCase();
        let shown = 0;

        cards.forEach(function (card) {
            // data-name is the item name in lower case (see Views/Home/Index.cshtml).
            const matches = card.dataset.name.includes(typed);
            card.hidden = !matches;
            if (matches) { shown++; }
        });

        // "No items match your search" only when there are items but none match.
        if (noMatch) { noMatch.hidden = cards.length === 0 || shown > 0; }
    }

    search.addEventListener('input', filter);
});
