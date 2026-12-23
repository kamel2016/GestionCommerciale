// S26 : menu latéral sur petit écran (ouverture par le bouton, fermeture par le voile ou la touche Échap).
(function () {
    var bouton = document.querySelector('[data-menu-basculer]');
    if (!bouton) return;
    function basculer(ouvrir) {
        document.body.classList.toggle('menu-ouvert', ouvrir);
        bouton.setAttribute('aria-expanded', ouvrir ? 'true' : 'false');
    }
    bouton.addEventListener('click', function () { basculer(!document.body.classList.contains('menu-ouvert')); });
    document.querySelectorAll('[data-menu-fermer]').forEach(function (el) { el.addEventListener('click', function () { basculer(false); }); });
    document.addEventListener('keydown', function (e) { if (e.key === 'Escape') basculer(false); });
})();
