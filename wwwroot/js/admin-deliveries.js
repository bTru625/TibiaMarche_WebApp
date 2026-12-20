// Confirm before Mark delivered, there's no undo.
document.addEventListener('DOMContentLoaded', function () {
    document.querySelectorAll('.tm-deliver-form').forEach(function (form) {
        form.addEventListener('submit', function (event) {
            if (!window.confirm('Mark this order as delivered? Only do this after handing the items over in the game.')) {
                event.preventDefault();
            }
        });
    });
});
