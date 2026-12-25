// S70 : saisie d'un dossier d'importation. Lignes et charges ajoutées / retirées, propositions (poids, volume, NGP, taux) d'après la
// fiche article et la nomenclature, et calcul en direct du coût de revient : même règle que le serveur (CoutRevientImport.cs),
// qui recalcule tout à l'enregistrement.
(function () {
    const form = document.querySelector('[data-import-form]');
    if (!form) return;
    const donnees = JSON.parse(document.getElementById('donnees-import').textContent || '{}');
    const ngp = donnees.ngp || {};
    const corpsLignes = form.querySelector('[data-lignes] tbody');
    const corpsCharges = form.querySelector('[data-charges] tbody');
    const fr = new Intl.NumberFormat('fr-FR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });
    const fr4 = new Intl.NumberFormat('fr-FR', { minimumFractionDigits: 4, maximumFractionDigits: 4 });
    const arrondir = v => Math.round((v + Number.EPSILON) * 1000) / 1000;
    const lire = v => { const n = parseFloat(String(v || '').replace(/\s/g, '').replace(',', '.')); return isNaN(n) ? 0 : n; };
    const ecrire = v => String(Math.round(v * 1000) / 1000).replace('.', ',');
    const champ = (tr, nom) => tr.querySelector(`[data-champ="${nom}"]`);
    const selectDevise = form.querySelector('[data-devise]');
    const inputCours = form.querySelector('[data-cours]');
    const inputProvenance = form.querySelector('[data-provenance]');

    // Liste des codes NGP connus.
    const liste = document.getElementById('liste-ngp');
    Object.keys(ngp).forEach(code => { const o = document.createElement('option'); o.value = code; o.label = ngp[code].libelle || ''; liste.appendChild(o); });

    function tauxPropose(code) {
        const n = ngp[(code || '').trim().toUpperCase()];
        if (!n) return null;
        const p = (inputProvenance.value || '').trim().toLowerCase();
        return p && n.provenances && p in n.provenances ? n.provenances[p] : n.taux;
    }

    function devise() {
        const avecDevise = !!selectDevise.value;
        form.querySelector('[data-bloc-cours]').hidden = !avecDevise;
        const code = avecDevise ? selectDevise.selectedOptions[0].textContent.split(' ')[0] : 'DT';
        form.querySelector('[data-libelle-devise]').textContent = '(' + code + ')';
    }
    selectDevise.addEventListener('change', () => {
        const c = donnees.cours && donnees.cours[selectDevise.value];
        if (selectDevise.value && c && (!lire(inputCours.value) || lire(inputCours.value) === 1)) inputCours.value = ecrire(c);
        if (!selectDevise.value) inputCours.value = '1';
        devise(); calculer();
    });
    inputCours.addEventListener('input', calculer);
    inputProvenance.addEventListener('change', () => {
        corpsLignes.querySelectorAll('[data-ligne]').forEach(tr => {
            const t = champ(tr, 'TauxDroits');
            const p = tauxPropose(champ(tr, 'CodeNgp').value);
            if (!t.dataset.manuel && p !== null) t.value = ecrire(p);
        });
        calculer();
    });

    // Propositions d'après la fiche article (sans écraser ce qui a été tapé à la main).
    function proposer(tr, nouvelArticle) {
        const opt = champ(tr, 'ArticleId').selectedOptions[0];
        if (!opt || !opt.value) return;
        const qte = lire(champ(tr, 'Quantite').value);
        [['PoidsKg', 'poids'], ['VolumeM3', 'volume']].forEach(([nom, data]) => {
            const c = champ(tr, nom);
            if (!c.dataset.manuel && lire(opt.dataset[data]) > 0) c.value = ecrire(qte * lire(opt.dataset[data]));
        });
        if (!nouvelArticle) return;
        const pu = champ(tr, 'PrixUnitaireDevise');
        if (!pu.dataset.manuel) {
            const d = selectDevise.value;
            const prix = d && opt.dataset.devise === d && opt.dataset.prixDevise ? lire(opt.dataset.prixDevise)
                : d ? lire(opt.dataset.prix) / (lire(inputCours.value) || 1) : lire(opt.dataset.prix);
            pu.value = ecrire(prix);
        }
        const code = champ(tr, 'CodeNgp');
        if (!code.dataset.manuel && opt.dataset.ngp) code.value = opt.dataset.ngp;
        const t = champ(tr, 'TauxDroits');
        const p = tauxPropose(code.value);
        if (!t.dataset.manuel && p !== null) t.value = ecrire(p);
    }

    corpsLignes.addEventListener('change', e => {
        const tr = e.target.closest('tr');
        if (e.target.matches('[data-champ="ArticleId"]')) {
            ['PrixUnitaireDevise', 'PoidsKg', 'VolumeM3', 'CodeNgp', 'TauxDroits'].forEach(n => delete champ(tr, n).dataset.manuel);
            proposer(tr, true);
        }
        if (e.target.matches('[data-champ="CodeNgp"]')) {
            const t = champ(tr, 'TauxDroits');
            const p = tauxPropose(e.target.value);
            if (p !== null) { t.value = ecrire(p); delete t.dataset.manuel; }
        }
        calculer();
    });
    corpsLignes.addEventListener('input', e => {
        if (e.target.matches('[data-champ="PrixUnitaireDevise"], [data-champ="PoidsKg"], [data-champ="VolumeM3"], [data-champ="TauxDroits"], [data-champ="CodeNgp"]'))
            e.target.dataset.manuel = '1';
        if (e.target.matches('[data-champ="Quantite"]')) proposer(e.target.closest('tr'), false);
        calculer();
    });

    // Charges : l'unité du montant suit le type et la répartition.
    function unite(tr) {
        const variable = champ(tr, 'Nature').value === '1';
        const cle = champ(tr, 'Cle').value;
        tr.querySelector('[data-unite]').textContent = !variable ? 'DT' : ({ 0: '%', 1: 'DT/kg', 2: 'DT/m³', 3: 'DT/u' })[cle];
    }
    corpsCharges.addEventListener('change', e => { unite(e.target.closest('tr')); calculer(); });
    corpsCharges.addEventListener('input', calculer);

    function vider(tr) {
        tr.querySelectorAll('input, select').forEach(c => {
            delete c.dataset.manuel;
            if (c.type === 'checkbox') c.checked = false;
            else if (c.type === 'hidden') c.value = '';
            else if (c.dataset.champ === 'Quantite') c.value = '1';
            else if (c.dataset.champ === 'Nature') c.value = '0';
            else if (c.dataset.champ === 'Cle') c.value = form.dataset.cleDefaut || '0';
            else if (c.tagName === 'SELECT') c.value = '';
            else c.value = c.dataset.champ === 'PoidsKg' || c.dataset.champ === 'VolumeM3' || c.dataset.champ === 'TauxDroits' ? '0' : '';
        });
        const origine = tr.querySelector('[data-origine]');
        if (origine) origine.textContent = '';
    }
    function ajouter(corps, selecteur) {
        const tr = corps.querySelector(selecteur).cloneNode(true);
        vider(tr);
        corps.appendChild(tr);
        return tr;
    }
    function retirer(corps, selecteur, bouton) {
        const tr = bouton.closest('tr');
        if (corps.querySelectorAll(selecteur).length > 1) tr.remove(); else vider(tr);
        if (tr.matches('[data-charge]')) unite(corps.querySelector(selecteur));
        calculer();
    }
    form.querySelector('[data-ligne-ajouter]').addEventListener('click', () => { ajouter(corpsLignes, '[data-ligne]').querySelector('select').focus(); calculer(); });
    form.querySelector('[data-charge-ajouter]').addEventListener('click', () => { const tr = ajouter(corpsCharges, '[data-charge]'); unite(tr); tr.querySelector('input').focus(); calculer(); });
    corpsLignes.addEventListener('click', e => { const b = e.target.closest('[data-ligne-retirer]'); if (b) retirer(corpsLignes, '[data-ligne]', b); });
    corpsCharges.addEventListener('click', e => { const b = e.target.closest('[data-charge-retirer]'); if (b) retirer(corpsCharges, '[data-charge]', b); });

    // Reprise des lignes d'une commande fournisseur.
    form.querySelector('[data-reprendre-commande]').addEventListener('click', () => {
        const id = form.querySelector('[data-commande]').value;
        if (!id) { form.querySelector('[data-commande]').focus(); return; }
        const url = `?handler=LignesCommande&commandeId=${encodeURIComponent(id)}&deviseId=${encodeURIComponent(selectDevise.value)}&cours=${encodeURIComponent(lire(inputCours.value) || 1)}`;
        fetch(url, { headers: { Accept: 'application/json' }, credentials: 'same-origin' })
            .then(r => r.ok ? r.json() : Promise.reject())
            .then(lignes => {
                lignes.forEach(l => {
                    let tr = Array.from(corpsLignes.querySelectorAll('[data-ligne]')).find(x => !champ(x, 'ArticleId').value);
                    if (!tr) tr = ajouter(corpsLignes, '[data-ligne]');
                    champ(tr, 'ArticleId').value = String(l.articleId);
                    if (!champ(tr, 'ArticleId').value) return;   // article inactif absent de la liste
                    champ(tr, 'Quantite').value = String(l.quantite);
                    champ(tr, 'CommandeFournisseurId').value = id;
                    tr.querySelector('[data-origine]').textContent = 'Ligne reprise d\'une commande fournisseur';
                    proposer(tr, true);
                    champ(tr, 'PrixUnitaireDevise').value = ecrire(l.prix);
                    champ(tr, 'PrixUnitaireDevise').dataset.manuel = '1';
                });
                calculer();
            })
            .catch(() => alert('Les lignes de la commande n\'ont pas pu être chargées.'));
    });

    // ----- Calcul (miroir de CoutRevientImport.Calculer) -----
    function repartir(montant, poids) {
        const parts = poids.map(() => 0);
        const total = poids.reduce((a, b) => a + b, 0);
        if (!poids.length || !montant || total <= 0) return parts;
        const millimes = Math.round(montant * 1000);
        const exactes = poids.map(p => millimes * p / total);
        const entiers = exactes.map(Math.floor);
        let reste = millimes - entiers.reduce((a, b) => a + b, 0);
        exactes.map((e, i) => ({ i, r: e - entiers[i] })).sort((a, b) => b.r - a.r || a.i - b.i).slice(0, reste).forEach(x => entiers[x.i]++);
        return entiers.map(e => e / 1000);
    }
    const nomCle = { 0: 'valeur', 1: 'poids', 2: 'volume', 3: 'quantité' };

    function calculer() {
        const cours = selectDevise.value ? lire(inputCours.value) : 1;
        const erreur = form.querySelector('[data-erreur-calcul]');
        const lignes = Array.from(corpsLignes.querySelectorAll('[data-ligne]')).filter(tr => champ(tr, 'ArticleId').value).map(tr => ({
            tr, qte: lire(champ(tr, 'Quantite').value), pu: lire(champ(tr, 'PrixUnitaireDevise').value),
            poids: lire(champ(tr, 'PoidsKg').value), volume: lire(champ(tr, 'VolumeM3').value),
            ngp: (champ(tr, 'CodeNgp').value || '').trim().toUpperCase(), taux: lire(champ(tr, 'TauxDroits').value),
            charges: 0, douane: 0, droits: 0
        }));
        corpsLignes.querySelectorAll('[data-ligne]').forEach(tr => { tr.querySelector('[data-cout-unitaire]').textContent = '–'; tr.querySelector('[data-coef]').textContent = ''; });
        corpsCharges.querySelectorAll('[data-reparti]').forEach(td => td.textContent = '–');
        const total = k => form.querySelector(`[data-total="${k}"]`);
        const afficherErreur = m => { erreur.textContent = m || ''; erreur.hidden = !m; };
        if (!lignes.length) { ['valeur', 'charges', 'droits', 'cout', 'coef'].forEach(k => total(k).textContent = '–'); afficherErreur(''); return; }
        lignes.forEach(l => l.valeur = arrondir(l.qte * l.pu * cours));
        const base = (l, cle) => cle === '1' ? l.poids : cle === '2' ? l.volume : cle === '3' ? l.qte : l.valeur;
        let message = '';
        corpsCharges.querySelectorAll('[data-charge]').forEach(tr => {
            const montant = lire(champ(tr, 'Montant').value);
            const cle = champ(tr, 'Cle').value;
            const variable = champ(tr, 'Nature').value === '1';
            const douane = champ(tr, 'EntreValeurDouane').checked;
            const poids = lignes.map(l => base(l, cle));
            let parts;
            if (!variable) {
                if (montant > 0 && poids.reduce((a, b) => a + b, 0) <= 0) message = `Charge « ${champ(tr, 'Libelle').value || 'sans nom'} » : aucun article n'a de ${nomCle[cle]} saisi.`;
                parts = repartir(arrondir(montant), poids);
            } else parts = poids.map(p => arrondir(p * montant / (cle === '0' ? 100 : 1)));
            parts.forEach((p, i) => { lignes[i].charges += p; if (douane) lignes[i].douane += p; });
            tr.querySelector('[data-reparti]').textContent = fr.format(parts.reduce((a, b) => a + b, 0));
        });
        lignes.forEach(l => { l.charges = arrondir(l.charges); l.vd = arrondir(l.valeur + l.douane); });
        const groupes = new Map();
        lignes.forEach(l => { const k = l.ngp + '|' + l.taux; if (!groupes.has(k)) groupes.set(k, []); groupes.get(k).push(l); });
        groupes.forEach(membres => {
            const droits = arrondir(membres.reduce((a, l) => a + l.vd, 0) * membres[0].taux / 100);
            repartir(droits, membres.map(l => l.vd)).forEach((d, i) => membres[i].droits = d);
        });
        let tv = 0, tc = 0, td = 0;
        lignes.forEach(l => {
            const cout = arrondir(l.valeur + l.charges + l.droits);
            tv += l.valeur; tc += l.charges; td += l.droits;
            l.tr.querySelector('[data-cout-unitaire]').textContent = l.qte > 0 ? fr.format(arrondir(cout / l.qte)) : '–';
            l.tr.querySelector('[data-coef]').textContent = l.valeur > 0 ? 'coef. ' + fr4.format(cout / l.valeur) : '';
        });
        const cout = arrondir(tv + tc + td);
        total('valeur').textContent = fr.format(arrondir(tv)) + ' DT';
        total('charges').textContent = fr.format(arrondir(tc)) + ' DT';
        total('droits').textContent = fr.format(arrondir(td)) + ' DT';
        total('cout').textContent = fr.format(cout) + ' DT';
        total('coef').textContent = tv > 0 ? fr4.format(cout / tv) : '–';
        afficherErreur(message);
    }

    // Noms indexés recalculés à l'envoi, après ajouts et retraits.
    form.addEventListener('submit', () => {
        corpsLignes.querySelectorAll('[data-ligne]').forEach((tr, i) =>
            tr.querySelectorAll('[data-champ]').forEach(c => c.name = `Saisie.Lignes[${i}].${c.dataset.champ}`));
        corpsCharges.querySelectorAll('[data-charge]').forEach((tr, i) =>
            tr.querySelectorAll('[data-champ]').forEach(c => c.name = `Saisie.Charges[${i}].${c.dataset.champ}`));
    });

    // Valeurs déjà saisies (modification, ou page renvoyée après une erreur) : gardées telles quelles.
    corpsLignes.querySelectorAll('[data-ligne]').forEach(tr => {
        if (champ(tr, 'ArticleId').value)
            ['PrixUnitaireDevise', 'PoidsKg', 'VolumeM3', 'CodeNgp', 'TauxDroits'].forEach(n => champ(tr, n).dataset.manuel = '1');
    });
    corpsCharges.querySelectorAll('[data-charge]').forEach(unite);
    devise();
    calculer();
})();
