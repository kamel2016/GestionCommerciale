// S30 : saisie de l'inventaire. Calcule les écarts, garde un brouillon dans le navigateur (localStorage) tant que l'inventaire
// n'est pas validé, filtre par référence / désignation / code-barres (une douchette tape le code puis Entrée), et envoie
// les seules lignes comptées dans un champ JSON.
(function () {
    const form = document.getElementById('form-inventaire');
    if (!form) {
        // Page de confirmation : l'inventaire est validé, on efface les brouillons.
        if (document.querySelector('[data-inventaire-valide]'))
            Object.keys(localStorage).filter(k => k.startsWith('inventaire:')).forEach(k => localStorage.removeItem(k));
        return;
    }
    const cle = form.dataset.brouillon;
    const lignes = Array.from(form.querySelectorAll('[data-ligne]'));
    const fmt = new Intl.NumberFormat('fr-FR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });

    function lire(input) {
        const v = input.value.trim();
        if (v === '') return null;
        const n = Number(v);
        return Number.isInteger(n) && n >= 0 ? n : NaN;
    }

    function maj() {
        let comptes = 0, ecarts = 0, total = 0;
        const brouillon = {};
        lignes.forEach(tr => {
            const input = tr.querySelector('[data-compte]');
            const c = lire(input);
            const cEcart = tr.querySelector('[data-ecart]'), cValeur = tr.querySelector('[data-valeur]');
            input.classList.toggle('is-invalid', Number.isNaN(c));
            tr.classList.remove('ecart-plus', 'ecart-moins', 'compte');
            if (c === null || Number.isNaN(c)) { cEcart.textContent = ''; cValeur.textContent = ''; return; }
            comptes++;
            brouillon[tr.dataset.article] = c;
            tr.classList.add('compte');
            const e = c - Number(tr.dataset.theorique);
            const v = e * Number(tr.dataset.prix);
            cEcart.textContent = e > 0 ? '+' + e : String(e);
            cValeur.textContent = e === 0 ? '' : fmt.format(v);
            if (e !== 0) { ecarts++; total += v; tr.classList.add(e > 0 ? 'ecart-plus' : 'ecart-moins'); }
        });
        form.querySelector('[data-nb-comptes]').textContent = comptes;
        form.querySelector('[data-nb-ecarts]').textContent = ecarts;
        form.querySelector('[data-total-valeur]').textContent = fmt.format(total);
        if (comptes) localStorage.setItem(cle, JSON.stringify(brouillon)); else localStorage.removeItem(cle);
        const etat = form.querySelector('[data-brouillon-etat]');
        if (etat) etat.textContent = comptes ? 'Saisie gardée sur cet appareil jusqu\'à la validation.' : '';
        return { comptes, ecarts };
    }

    // Reprise du brouillon (après une coupure, ou après un refus pour stock changé).
    try {
        const b = JSON.parse(localStorage.getItem(cle) || '{}');
        lignes.forEach(tr => { if (b[tr.dataset.article] !== undefined) tr.querySelector('[data-compte]').value = b[tr.dataset.article]; });
    } catch { localStorage.removeItem(cle); }
    form.addEventListener('input', maj);
    maj();

    // Recherche et douchette.
    const recherche = document.getElementById('inventaire-recherche');
    if (recherche) {
        recherche.addEventListener('input', () => {
            const q = recherche.value.trim().toLowerCase();
            lignes.forEach(tr => tr.hidden = q !== '' && !tr.dataset.cherche.includes(q));
            form.querySelectorAll('[data-groupe]').forEach(g => g.hidden = q !== '');
        });
        recherche.addEventListener('keydown', ev => {
            if (ev.key !== 'Enter') return;
            ev.preventDefault();
            const q = recherche.value.trim().toLowerCase();
            const exact = lignes.find(tr => (tr.dataset.code && tr.dataset.code.toLowerCase() === q) || (tr.dataset.codeCarton && tr.dataset.codeCarton.toLowerCase() === q));
            const visibles = lignes.filter(tr => !tr.hidden);
            const cible = exact || (visibles.length === 1 ? visibles[0] : null);
            if (cible) { const i = cible.querySelector('[data-compte]'); i.focus(); i.select(); }
        });
        // Entrée dans une quantité : retour à la recherche pour scanner l'article suivant.
        form.addEventListener('keydown', ev => {
            if (ev.key === 'Enter' && ev.target.matches('[data-compte]') && recherche.value) {
                ev.preventDefault(); recherche.value = ''; recherche.dispatchEvent(new Event('input')); recherche.focus();
            }
        });
    }

    form.addEventListener('submit', ev => {
        const { comptes, ecarts } = maj();
        if (form.querySelector('[data-compte].is-invalid')) { ev.preventDefault(); alert('Une quantité comptée n\'est pas un nombre entier positif.'); return; }
        if (!comptes) { ev.preventDefault(); alert('Saisissez au moins une quantité comptée.'); return; }
        if (!confirm(`Valider l'inventaire ? ${comptes} article(s) compté(s), ${ecarts} écart(s) qui seront enregistrés comme ajustements de stock.`)) { ev.preventDefault(); return; }
        const comptages = lignes.map(tr => ({ a: Number(tr.dataset.article), t: Number(tr.dataset.theorique), c: lire(tr.querySelector('[data-compte]')) }))
            .filter(x => x.c !== null);
        form.querySelector('#Comptes').value = JSON.stringify(comptages);
    });
})();
