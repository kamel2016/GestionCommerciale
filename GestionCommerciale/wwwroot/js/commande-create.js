// wwwroot/js/commande-create.js

(function () {
    const fmt = (n) => n.toLocaleString('fr-FR', { minimumFractionDigits: 3, maximumFractionDigits: 3 }) + ' DT';

    // Même règle que le serveur (Helpers/CalculTotaux) : calcul en MILLIMES ENTIERS (pas de virgule flottante), TVA par taux sur la
    // somme des lignes de ce taux, arrondie au millime, demi arrondi vers le haut. Affichage indicatif : le serveur recalcule tout.
    // (Entiers exacts jusqu'à environ 900 millions de DT par taux ; au-delà, l'affichage peut différer du serveur.)
    // S34 : remise globale répartie au prorata des taux (le dernier taux reçoit le reste), comme le serveur.
    function calculerTotauxMillimes(lignes, remisePourcent) {
        const bases = {};   // taux en centièmes de % -> base HT en millimes
        let brut = 0;
        lignes.forEach(l => {
            const ligne = Math.round(l.prix * 1000) * l.quantite;
            const centiemes = Math.round(l.tva * 100);
            bases[centiemes] = (bases[centiemes] || 0) + ligne;
            brut += ligne;
        });
        const remise = Math.floor(brut * (remisePourcent || 0) / 100 + 0.5);
        const taux = Object.keys(bases).map(Number).sort((a, b) => a - b);
        let tva = 0, reparti = 0;
        taux.forEach((c, i) => {
            const part = i === taux.length - 1 ? remise - reparti : (brut === 0 ? 0 : Math.floor(remise * bases[c] / brut + 0.5));
            reparti += part;
            tva += Math.floor(((bases[c] - part) * c + 5000) / 10000);   // base nette x taux / 100, arrondi au millime vers le haut
        });
        return { brut: brut / 1000, remise: remise / 1000, ht: (brut - remise) / 1000, tva: tva / 1000, ttc: (brut - remise + tva) / 1000 };
    }

    // S35 : encours et plafond du client, rappelés dès qu'il est choisi (le serveur contrôle à l'enregistrement).
    function afficherCredit(c) {
        const bloc = document.getElementById('credit-info');
        if (!bloc) return;
        if (!c || !c.plafond) { bloc.hidden = true; return; }
        bloc.hidden = false;
        bloc.className = 'alert ' + (c.encours > c.plafond ? 'alert-danger' : 'alert-info');
        bloc.textContent = 'Encours du client : ' + fmt(c.encours) + ' pour un plafond de ' + fmt(c.plafond)
            + (c.encours > c.plafond ? ' (déjà dépassé).' : ', reste autorisé : ' + fmt(c.plafond - c.encours) + '.');
    }

    // S34 : tarif du client choisi (grille, prix dégressifs, remise).
    let tarif = null;
    const selectClient = document.getElementById('CommandeClient_ClientId');
    const remiseInput = document.getElementById('Remise');
    const lireNombre = v => { const n = parseFloat(String(v || '').replace(/\s/g, '').replace(',', '.')); return isNaN(n) ? 0 : n; };
    function prixPour(articleId, qte, prixDefaut) {
        const t = window.Tarifs ? Tarifs.prix(tarif, articleId, qte) : null;
        return t ? t.prix : prixDefaut;
    }
    function chargerTarif() {
        if (!window.Tarifs) return;
        Tarifs.charger(selectClient && selectClient.value).then(t => {
            tarif = t;
            if (t && remiseInput && !remiseInput.dataset.manuel) remiseInput.value = String(t.remise || 0).replace('.', ',');
            afficherCredit(t && t.credit);
            document.getElementById('remise-aide').textContent = t && t.grille ? 'Grille « ' + t.grille + ' ». Remise du client, modifiable.' : 'Remise du client, modifiable.';
            commandeArticles.forEach(a => a.prix = prixPour(a.articleId, a.quantite, a.prixBase));
            renderTable();
        });
    }

    let commandeArticles = []; // { articleId, nom, prix, tva, quantite, stock }

    const modalEl = document.getElementById('articleModal');
    const modal = new bootstrap.Modal(modalEl);
    const select = document.getElementById('article-select');
    const qteInput = document.getElementById('quantite');
    const prixInput = document.getElementById('prix-unitaire');
    const stockInput = document.getElementById('stock-disponible');
    const previewEl = document.getElementById('montant-ligne-preview');
    const tbody = document.getElementById('articles-tbody');
    const noArticles = document.getElementById('no-articles');
    const form = document.getElementById('commande-form');
    const lignesJsonInput = document.getElementById('lignes-json');

    // Ouverture du modal (appelée par le bouton)
    window.openArticleModal = function () {
        select.value = '';
        qteInput.value = 1;
        qteInput.classList.remove('is-invalid');
        select.classList.remove('is-invalid');
        prixInput.value = '';
        stockInput.value = '';
        previewEl.textContent = fmt(0);
        modal.show();
    };

    // Mise à jour prix/stock/aperçu quand on change d'article
    select.addEventListener('change', updatePreview);
    qteInput.addEventListener('input', updatePreview);

    function updatePreview() {
        const opt = select.selectedOptions[0];
        if (!opt || !opt.value) {
            prixInput.value = '';
            stockInput.value = '';
            previewEl.textContent = fmt(0);
            return;
        }
        const stock = parseInt(opt.dataset.stock) || 0;
        const qte = parseInt(qteInput.value) || 0;
        const prix = prixPour(opt.value, Math.max(qte, 1), parseFloat(opt.dataset.prix) || 0);

        prixInput.value = fmt(prix);
        stockInput.value = stock;
        qteInput.max = stock;
        previewEl.textContent = fmt(prix * qte);
    }

    // Ajouter l'article depuis le modal
    document.getElementById('btn-add-article').addEventListener('click', () => {
        const opt = select.selectedOptions[0];
        let valid = true;

        if (!opt || !opt.value) {
            select.classList.add('is-invalid');
            valid = false;
        } else {
            select.classList.remove('is-invalid');
        }

        const qte = parseInt(qteInput.value) || 0;
        const stock = parseInt(opt?.dataset.stock) || 0;

        if (qte < 1 || (opt && opt.value && qte > stock)) {
            qteInput.classList.add('is-invalid');
            if (opt && opt.value && qte > stock) {
                qteInput.nextElementSibling.textContent = `Quantité supérieure au stock physique actuel (${stock}).`;
            }
            valid = false;
        } else {
            qteInput.classList.remove('is-invalid');
        }

        if (!valid) return;

        const articleId = parseInt(opt.value);
        const existing = commandeArticles.find(a => a.articleId === articleId);

        if (existing) {
            const nouvelleQte = existing.quantite + qte;
            if (nouvelleQte > existing.stock) {
                alert(`Quantité supérieure au stock physique actuel pour « ${existing.nom} » (${existing.stock}). Ce contrôle ne réserve pas le stock.`);
                return;
            }
            existing.quantite = nouvelleQte;
            existing.prix = prixPour(articleId, nouvelleQte, existing.prixBase);   // palier dégressif
        } else {
            commandeArticles.push({
                articleId,
                nom: opt.dataset.nom,
                prixBase: parseFloat(opt.dataset.prix),
                prix: prixPour(articleId, qte, parseFloat(opt.dataset.prix)),
                tva: parseFloat(opt.dataset.tva),
                quantite: qte,
                stock: stock
            });
        }

        modal.hide();
        renderTable();
    });

    function renderTable() {
        tbody.innerHTML = '';

        commandeArticles.forEach((a, index) => {
            const tr = document.createElement('tr');
            tr.innerHTML = `
                <td>${escapeHtml(a.nom)}</td>
                <td class="text-end">${fmt(a.prix)}</td>
                <td class="text-center">${a.quantite}</td>
                <td class="text-end">${fmt(Math.round(a.prix * 1000) * a.quantite / 1000)}</td>
                <td class="text-center">
                    <button type="button" class="btn btn-sm btn-outline-danger" data-index="${index}">
                        <i class="fas fa-trash"></i>
                    </button>
                </td>`;
            tr.querySelector('button').addEventListener('click', () => removeArticle(index));
            tbody.appendChild(tr);
        });

        noArticles.style.display = commandeArticles.length ? 'none' : 'block';
        document.getElementById('articles-container').style.display = commandeArticles.length ? 'block' : 'none';

        updateTotaux();
        lignesJsonInput.value = JSON.stringify(commandeArticles.map(a => ({
            articleId: a.articleId,
            quantite: a.quantite,
            prixUnitaire: a.prix
        })));
    }

    function removeArticle(index) {
        commandeArticles.splice(index, 1);
        renderTable();
    }

    function updateTotaux() {
        const totaux = calculerTotauxMillimes(commandeArticles, remiseInput ? lireNombre(remiseInput.value) : 0);
        document.getElementById('montant-brut').textContent = fmt(totaux.brut);
        document.getElementById('montant-remise').textContent = totaux.remise ? '− ' + fmt(totaux.remise) : '';
        document.getElementById('montant-ht').textContent = fmt(totaux.ht);
        document.getElementById('montant-tva').textContent = fmt(totaux.tva);
        document.getElementById('montant-ttc').textContent = fmt(totaux.ttc);
    }

    // Empêche la soumission sans article
    form.addEventListener('submit', (e) => {
        if (commandeArticles.length === 0) {
            e.preventDefault();
            alert('Ajoutez au moins un article à la commande.');
        }
    });

    function escapeHtml(str) {
        const div = document.createElement('div');
        div.textContent = str;
        return div.innerHTML;
    }

    if (selectClient) selectClient.addEventListener('change', chargerTarif);
    if (remiseInput) {
        if (remiseInput.value !== '') remiseInput.dataset.manuel = '1';   // page renvoyée après une erreur : valeur saisie gardée
        remiseInput.addEventListener('input', () => { remiseInput.dataset.manuel = '1'; updateTotaux(); });
    }
    // Page renvoyée après une erreur (remise refusée, plafond de crédit…) ou saisie reprise (S67) : on remet les lignes saisies.
    function chargerLignes() {
    commandeArticles = [];
    try {
        JSON.parse(lignesJsonInput.value || '[]').forEach(l => {
            const opt = select.querySelector('option[value="' + l.articleId + '"]');
            if (!opt || !(l.quantite > 0)) return;
            const prixBase = parseFloat(opt.dataset.prix);
            commandeArticles.push({
                articleId: l.articleId, nom: opt.dataset.nom, prixBase, prix: prixPour(l.articleId, l.quantite, prixBase),
                tva: parseFloat(opt.dataset.tva), quantite: l.quantite, stock: parseInt(opt.dataset.stock)
            });
        });
    } catch (e) { commandeArticles = []; }
    renderTable();
    }
    chargerLignes();
    form.addEventListener('brouillon:restaure', chargerLignes);
    chargerTarif();
})();