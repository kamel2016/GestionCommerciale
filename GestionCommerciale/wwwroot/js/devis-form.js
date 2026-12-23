// S27 : saisie d'un devis. Lignes ajoutées / retirées, prix et TVA repris de l'article, totaux indicatifs
// (même règle que le serveur : HT par ligne après remise, TVA arrondie par taux). Le serveur recalcule tout.
(function () {
    const form = document.querySelector('[data-devis-form]');
    if (!form) return;
    const corps = form.querySelector('[data-lignes] tbody');
    const fr = new Intl.NumberFormat('fr-FR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });
    const arrondir = v => Math.round((v + Number.EPSILON) * 1000) / 1000;
    const lire = v => { const n = parseFloat(String(v || '').replace(/\s/g, '').replace(',', '.')); return isNaN(n) ? 0 : n; };

    // S34 : tarif du destinataire (grille, prix dégressifs, remise du client). Un prix ou une remise tapés à la main ne sont plus touchés.
    let tarif = null;
    const selectClient = form.querySelector('[data-bloc="client"] select');
    function proposer(tr) {
        const opt = tr.querySelector('[data-champ="ArticleId"]').selectedOptions[0];
        if (!opt || !opt.value) return;
        const pu = tr.querySelector('[data-champ="PrixUnitaireHT"]');
        const remise = tr.querySelector('[data-champ="TauxRemise"]');
        const qte = lire(tr.querySelector('[data-champ="Quantite"]').value) || 1;
        const t = window.Tarifs ? Tarifs.prix(tarif, opt.value, qte) : null;
        if (!pu.dataset.manuel) { pu.value = (t ? t.prix : lire(opt.dataset.prix)).toFixed(3).replace('.', ','); pu.title = t ? t.origine : ''; }
        if (!remise.dataset.manuel && tarif) remise.value = String(tarif.remise || 0).replace('.', ',');
    }
    function chargerTarif() {
        if (!window.Tarifs) return;
        const prospect = form.querySelector('#dest-prospect').checked;
        Tarifs.charger(prospect ? null : selectClient && selectClient.value).then(t => {
            tarif = t;
            corps.querySelectorAll('[data-ligne]').forEach(proposer);
            totaux();
        });
    }

    function destinataire() {
        const prospect = form.querySelector('#dest-prospect').checked;
        form.querySelector('[data-bloc="client"]').hidden = prospect;
        form.querySelector('[data-bloc="prospect"]').hidden = !prospect;
    }
    form.querySelectorAll('[data-destinataire]').forEach(r => r.addEventListener('change', () => { destinataire(); chargerTarif(); }));
    if (selectClient) selectClient.addEventListener('change', chargerTarif);
    destinataire();

    function ligne(tr) {
        const opt = tr.querySelector('[data-champ="ArticleId"]').selectedOptions[0];
        const choisi = opt && opt.value;
        const qte = lire(tr.querySelector('[data-champ="Quantite"]').value);
        const pu = lire(tr.querySelector('[data-champ="PrixUnitaireHT"]').value);
        const remise = lire(tr.querySelector('[data-champ="TauxRemise"]').value);
        const tva = choisi ? lire(opt.dataset.tva) : 0;
        const brut = arrondir(qte * pu);
        const ht = arrondir(brut - arrondir(brut * remise / 100));
        tr.querySelector('[data-cellule-tva]').textContent = choisi ? tva.toLocaleString('fr-FR') + ' %' : '–';
        tr.querySelector('[data-cellule-total]').textContent = choisi ? fr.format(ht) : '–';
        const info = tr.querySelector('[data-stock-info]');
        if (choisi) {
            const stock = parseInt(opt.dataset.stock, 10);
            const double = tr.querySelector('[data-champ="ArticleId"]').classList.contains('is-invalid');
            info.textContent = double ? 'Déjà sur une autre ligne : modifiez plutôt sa quantité.' : 'Stock : ' + stock + (qte > stock ? ' (insuffisant pour cette quantité)' : '');
            info.classList.toggle('text-danger', double || qte > stock);
        } else info.textContent = '';
        return choisi ? { ht, tva } : null;
    }

    function totaux() {
        // Un article déjà choisi sur une autre ligne est signalé tout de suite (le serveur le refuse aussi).
        const vus = new Set();
        corps.querySelectorAll('[data-champ="ArticleId"]').forEach(s => {
            const double = s.value && vus.has(s.value);
            s.classList.toggle('is-invalid', !!double);
            s.setCustomValidity(double ? 'Article déjà sur une autre ligne' : '');
            if (s.value) vus.add(s.value);
        });
        const parTaux = new Map();
        corps.querySelectorAll('[data-ligne]').forEach(tr => {
            const r = ligne(tr);
            if (r) parTaux.set(r.tva, arrondir((parTaux.get(r.tva) || 0) + r.ht));
        });
        let ht = 0, tva = 0;
        parTaux.forEach((base, taux) => { ht = arrondir(ht + base); tva = arrondir(tva + arrondir(base * taux / 100)); });
        form.querySelector('[data-total-ht]').textContent = fr.format(ht);
        form.querySelector('[data-total-tva]').textContent = fr.format(tva);
        form.querySelector('[data-total-ttc]').textContent = fr.format(arrondir(ht + tva));
    }

    corps.addEventListener('change', e => {
        if (e.target.matches('[data-champ="ArticleId"]')) {
            const tr = e.target.closest('tr');
            const opt = e.target.selectedOptions[0];
            const pu = tr.querySelector('[data-champ="PrixUnitaireHT"]');
            delete pu.dataset.manuel;
            delete tr.querySelector('[data-champ="TauxRemise"]').dataset.manuel;
            if (opt && opt.value) proposer(tr); else pu.value = '';
        }
        totaux();
    });
    corps.addEventListener('input', e => {
        if (e.target.matches('[data-champ="PrixUnitaireHT"], [data-champ="TauxRemise"]')) e.target.dataset.manuel = '1';
        if (e.target.matches('[data-champ="Quantite"]')) proposer(e.target.closest('tr'));   // palier dégressif
        totaux();
    });

    corps.addEventListener('click', e => {
        const bouton = e.target.closest('[data-ligne-retirer]');
        if (!bouton) return;
        const lignes = corps.querySelectorAll('[data-ligne]');
        const tr = bouton.closest('tr');
        if (lignes.length > 1) tr.remove();
        else { tr.querySelectorAll('input, select').forEach(c => c.value = c.dataset.champ === 'Quantite' ? '1' : c.dataset.champ === 'TauxRemise' ? '0' : ''); }
        totaux();
    });

    form.querySelector('[data-ligne-ajouter]').addEventListener('click', () => {
        const modele = corps.querySelector('[data-ligne]');
        const tr = modele.cloneNode(true);
        tr.querySelectorAll('input, select').forEach(c => { c.value = c.dataset.champ === 'Quantite' ? '1' : c.dataset.champ === 'TauxRemise' ? '0' : ''; delete c.dataset.manuel; });
        corps.appendChild(tr);
        totaux();
        tr.querySelector('select').focus();
    });

    // Noms indexés (Saisie.Lignes[0].ArticleId…) recalculés à l'envoi, après ajouts et retraits.
    form.addEventListener('submit', () => {
        corps.querySelectorAll('[data-ligne]').forEach((tr, i) =>
            tr.querySelectorAll('[data-champ]').forEach(c => c.name = `Saisie.Lignes[${i}].${c.dataset.champ}`));
    });

    // Lignes déjà saisies (modification, ou page renvoyée après une erreur) : prix et remises gardés tels quels.
    corps.querySelectorAll('[data-ligne]').forEach(tr => {
        if (tr.querySelector('[data-champ="ArticleId"]').value)
            tr.querySelectorAll('[data-champ="PrixUnitaireHT"], [data-champ="TauxRemise"]').forEach(c => c.dataset.manuel = '1');
    });
    chargerTarif();
    totaux();
})();
