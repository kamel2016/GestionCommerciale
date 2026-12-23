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

// S31 : sur téléphone, les tableaux de liste (.tableau) s'affichent en fiches. Chaque cellule reçoit le titre de sa colonne
// (data-label) ; le CSS fait le reste sous 768 px. Les tableaux de saisie (champs dans les lignes) restent des tableaux,
// sauf s'ils portent déjà la classe cartes-mobile.
(function () {
    document.querySelectorAll('.tableau table.table').forEach(function (table) {
        if (table.classList.contains('sans-cartes')) return;
        if (!table.classList.contains('cartes-mobile') && table.querySelector('tbody input:not([type=hidden]), tbody select, tbody textarea')) return;
        var titres = Array.from(table.querySelectorAll('thead th')).map(function (th) { return th.textContent.trim(); });
        if (!titres.length) return;
        table.classList.add('cartes-mobile');
        table.querySelectorAll('tbody tr, tfoot tr').forEach(function (tr) {
            var col = 0;
            Array.from(tr.children).forEach(function (td) {
                var portee = td.colSpan || 1;
                if (portee === 1 && titres[col] && !td.hasAttribute('data-label')) td.setAttribute('data-label', titres[col]);
                if (portee > 1) td.classList.add('cellule-large');
                col += portee;
            });
        });
    });
})();

// S32 : touche « / » = aller au champ de recherche du menu (sauf pendant une saisie).
document.addEventListener('keydown', function (e) {
    if (e.key !== '/' || e.ctrlKey || e.metaKey || e.altKey) return;
    var t = e.target;
    if (t && (t.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(t.tagName))) return;
    var champ = document.getElementById('recherche-globale');
    if (!champ || champ.offsetParent === null) return;
    e.preventDefault();
    champ.focus();
});
