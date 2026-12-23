// S37 : saisie des quantités en cartons (aide de saisie : la quantité enregistrée reste en pièces).
(function () {
    const cartons = window.GC_CARTONS;
    if (!cartons) return;

    const estSelectArticle = el => el.tagName === 'SELECT' && el.querySelector('option[data-prix]');
    function champQuantite(select) {
        const ligne = select.closest('tr');
        return (ligne && ligne.querySelector('[data-champ="Quantite"], input.quantite')) || document.getElementById('quantite');
    }
    function texte(pieces, ppc) {
        if (!pieces || pieces < ppc) return '';
        const c = Math.floor(pieces / ppc), r = pieces % ppc;
        return 'soit ' + c + ' carton' + (c > 1 ? 's' : '') + (r ? ' + ' + r + ' pièce' + (r > 1 ? 's' : '') : '');
    }
    function maj(select) {
        const qte = champQuantite(select);
        if (!qte) return;
        let aide = qte.parentElement.querySelector('.carton-aide');
        const ppc = cartons[select.value];
        if (!ppc) { if (aide) aide.remove(); return; }
        if (!aide) {
            aide = document.createElement('div');
            aide.className = 'carton-aide d-flex align-items-center gap-1 mt-1 small text-muted';
            aide.innerHTML = '<input type="number" min="0" step="1" class="form-control form-control-sm" style="width:5rem" aria-label="Nombre de cartons" placeholder="Cartons"><span></span>';
            qte.insertAdjacentElement('afterend', aide);
            aide.querySelector('input').addEventListener('input', e => {
                const n = parseInt(e.target.value, 10);
                if (n >= 0) {
                    qte.value = n * (cartons[select.value] || 1);
                    qte.dispatchEvent(new Event('input', { bubbles: true }));
                    qte.dispatchEvent(new Event('change', { bubbles: true }));
                }
            });
        }
        aide.dataset.ppc = ppc;
        const libelle = aide.querySelector('span');
        const p = parseInt(qte.value, 10) || 0;
        libelle.textContent = '× ' + ppc + ' pièces' + (texte(p, ppc) ? ' – ' + texte(p, ppc) : '');
    }

    document.addEventListener('change', e => { if (estSelectArticle(e.target)) maj(e.target); });
    document.addEventListener('input', e => {
        const t = e.target;
        if (t.closest && t.closest('.carton-aide')) return;
        if (t.matches && t.matches('#quantite, [data-champ="Quantite"], input.quantite')) {
            const ligne = t.closest('tr');
            const select = (ligne && [...ligne.querySelectorAll('select')].find(estSelectArticle)) || document.getElementById('article-select');
            if (select) maj(select);
        }
    });
    document.querySelectorAll('select').forEach(s => { if (estSelectArticle(s) && s.value) maj(s); });
})();
