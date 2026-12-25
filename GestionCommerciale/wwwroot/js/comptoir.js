// S64 : vente au comptoir. Le panier vit dans la page ; à chaque changement, le serveur recalcule prix, remises, TVA et timbre
// (mêmes règles que la facture directe). Douchette : elle tape le code puis Entrée dans le champ « Article ».
(function () {
    const form = document.querySelector('[data-comptoir]');
    if (!form) return;
    const champ = form.querySelector('#comptoir-code');
    const liste = form.querySelector('#comptoir-propositions');
    const etat = form.querySelector('#comptoir-etat');
    const corps = form.querySelector('.comptoir-lignes tbody');
    const vide = form.querySelector('.comptoir-vide');
    const caches = form.querySelector('[data-lignes-cachees]');
    const bouton = form.querySelector('.comptoir-encaisser');
    const client = form.querySelector('#ClientId');
    const recu = form.querySelector('#EspecesRecues');
    const rendu = form.querySelector('[data-rendu]');
    const remise = form.querySelector('[data-remise]');
    const jeton = () => form.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
    const fmt = n => (Number(n) || 0).toLocaleString('fr-FR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });
    const lire = t => { const v = parseFloat(String(t || '').replace(/\s/g, '').replace(',', '.')); return isNaN(v) ? null : v; };
    const echapper = t => String(t).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

    let panier = [];        // [{ id, q }]
    try { panier = JSON.parse(form.dataset.panier || '[]').filter(l => l.id && l.q > 0); } catch (e) { panier = []; }
    let articles = null, calcul = null, choix = [], actif = -1, numero = 0;

    const charger = () => articles = articles || fetch('/Recherche?handler=Articles', { headers: { 'Accept': 'application/json' } })
        .then(r => r.ok ? r.json() : []).catch(() => []);
    const dire = (t, erreur) => { etat.textContent = t; etat.classList.toggle('text-danger', !!erreur); };
    const sansAccent = t => String(t || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();

    function ajouter(a, n) {
        const l = panier.find(x => x.id === a.id);
        if (l) l.q += n; else panier.push({ id: a.id, q: n });
        dire(`${a.l} ajouté${n > 1 ? ` (carton de ${n})` : ''}.`);
        fermer(); champ.value = ''; void recalculer();
    }

    function fermer() { liste.hidden = true; liste.innerHTML = ''; champ.setAttribute('aria-expanded', 'false'); choix = []; actif = -1; }

    async function chercher(texte, valider) {
        const t = texte.trim();
        if (!t) { fermer(); return; }
        const tous = await charger();
        // Code-barres exact (pièce ou carton), puis référence exacte.
        const code = tous.find(a => a.c === t || (t.length === 13 && t[0] === '0' && a.c === t.slice(1)) || (t.length === 12 && a.c === '0' + t));
        if (valider && code) return ajouter(code, 1);
        const carton = tous.find(a => a.cc === t && a.p);
        if (valider && carton) return ajouter(carton, carton.p);
        const ref = tous.find(a => sansAccent(a.r) === sansAccent(t));
        if (valider && ref) return ajouter(ref, 1);
        const mots = sansAccent(t).split(/\s+/);
        choix = tous.filter(a => mots.every(m => sansAccent(a.r + ' ' + a.l).includes(m))).slice(0, 8);
        if (valider && choix.length === 1) return ajouter(choix[0], 1);
        if (valider && choix.length === 0) { dire(`Aucun article pour « ${t} ».`, true); return; }
        liste.innerHTML = choix.map((a, i) => `<li role="option" id="comptoir-choix-${i}" data-i="${i}"><strong>${echapper(a.r)}</strong> ${echapper(a.l)}</li>`).join('');
        liste.hidden = choix.length === 0; champ.setAttribute('aria-expanded', String(!liste.hidden));
        actif = valider ? 0 : -1; surligner();
    }
    function surligner() {
        liste.querySelectorAll('li').forEach((li, i) => li.setAttribute('aria-selected', String(i === actif)));
        champ.setAttribute('aria-activedescendant', actif >= 0 ? `comptoir-choix-${actif}` : '');
    }

    champ.addEventListener('input', () => chercher(champ.value, false));
    champ.addEventListener('keydown', e => {
        if (e.key === 'ArrowDown' && choix.length) { e.preventDefault(); actif = (actif + 1) % choix.length; surligner(); }
        else if (e.key === 'ArrowUp' && choix.length) { e.preventDefault(); actif = (actif - 1 + choix.length) % choix.length; surligner(); }
        else if (e.key === 'Escape') fermer();
        else if (e.key === 'Enter' && !e.ctrlKey) {
            e.preventDefault();
            if (actif >= 0 && choix[actif]) ajouter(choix[actif], 1); else void chercher(champ.value, true);
        }
    });
    liste.addEventListener('mousedown', e => { const li = e.target.closest('li'); if (li) { e.preventDefault(); ajouter(choix[+li.dataset.i], 1); } });

    function afficher() {
        const lignes = calcul?.lignes || [];
        corps.innerHTML = panier.map(p => {
            const c = lignes.find(l => l.articleId === p.id);
            const nom = c ? `<strong>${echapper(c.libelle)}</strong><div class="small text-muted">${echapper(c.reference)}${c.stock < p.q ? ` · <span class="text-danger">stock ${c.stock}</span>` : ''}</div>` : '…';
            return `<tr data-id="${p.id}"><td>${nom}</td>
                <td class="text-center"><div class="comptoir-qte">
                    <button type="button" class="btn btn-sm btn-secondary" data-moins aria-label="Retirer une unité">−</button>
                    <input type="number" min="1" step="1" value="${p.q}" class="form-control form-control-sm" aria-label="Quantité" data-qte />
                    <button type="button" class="btn btn-sm btn-secondary" data-plus aria-label="Ajouter une unité">+</button></div></td>
                <td class="text-end">${c ? fmt(c.prixHt) : ''}</td><td class="text-end fw-semibold">${c ? fmt(c.totalTtc) : ''}</td>
                <td class="text-end"><button type="button" class="btn btn-sm btn-link text-danger" data-retirer aria-label="Retirer l'article"><i class="fa-solid fa-trash-can" aria-hidden="true"></i></button></td></tr>`;
        }).join('');
        vide.hidden = panier.length > 0;
        caches.innerHTML = panier.map(p => `<input type="hidden" name="ArticleIds" value="${p.id}"><input type="hidden" name="Quantites" value="${p.q}">`).join('');
        const t = calcul || { totalHt: 0, totalTva: 0, timbre: 0, totalTtc: 0, remise: 0 };
        form.querySelector('[data-total=ht]').textContent = fmt(t.totalHt);
        form.querySelector('[data-total=tva]').textContent = fmt(t.totalTva);
        form.querySelector('[data-total=timbre]').textContent = fmt(t.timbre);
        form.querySelector('[data-total=ttc]').textContent = fmt(t.totalTtc);
        remise.hidden = !(t.remise > 0); remise.textContent = t.remise > 0 ? `Remise du client : ${t.remise} % (comprise dans le total).` : '';
        if (calcul?.erreur) dire(calcul.erreur, true);
        bouton.disabled = panier.length === 0 || !calcul || !!calcul.erreur;
        majRendu();
    }

    async function recalculer() {
        const n = ++numero;
        afficher();
        if (!panier.length) { calcul = null; afficher(); return; }
        try {
            const r = await fetch('?handler=Calculer', { method: 'POST', headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': jeton() },
                body: JSON.stringify({ clientId: client.value ? +client.value : null, lignes: panier.map(p => ({ articleId: p.id, quantite: p.q })) }) });
            if (n !== numero) return;       // une réponse plus récente arrive
            calcul = r.ok ? await r.json() : { erreur: 'Calcul impossible : rechargez la page.' };
        } catch (e) { calcul = { erreur: 'Connexion perdue : le panier est conservé, réessayez.' }; }
        afficher();
    }

    corps.addEventListener('click', e => {
        const tr = e.target.closest('tr'); if (!tr) return;
        const l = panier.find(p => p.id === +tr.dataset.id); if (!l) return;
        if (e.target.closest('[data-plus]')) l.q++;
        else if (e.target.closest('[data-moins]')) l.q = Math.max(1, l.q - 1);
        else if (e.target.closest('[data-retirer]')) panier = panier.filter(p => p !== l);
        else return;
        void recalculer();
    });
    corps.addEventListener('change', e => {
        if (!e.target.matches('[data-qte]')) return;
        const l = panier.find(p => p.id === +e.target.closest('tr').dataset.id);
        const q = parseInt(e.target.value, 10);
        if (l) { l.q = q > 0 ? q : 1; void recalculer(); }
    });
    client.addEventListener('change', recalculer);
    form.querySelector('[data-vider]').addEventListener('click', () => { panier = []; recu.value = ''; void recalculer(); champ.focus(); });

    // Paiement : espèces (monnaie à rendre), carte, chèque (numéro).
    function mode() { return form.querySelector('input[name=Mode]:checked')?.value || 'Especes'; }
    function majMode() { form.querySelectorAll('[data-mode]').forEach(b => b.hidden = b.dataset.mode !== mode()); majRendu(); }
    function majRendu() {
        const total = calcul?.totalTtc || 0, r = lire(recu.value);
        if (mode() !== 'Especes' || r == null || !total) { rendu.textContent = ''; rendu.classList.remove('text-danger'); return; }
        const diff = Math.round((r - total) * 1000) / 1000;
        rendu.classList.toggle('text-danger', diff < 0);
        rendu.innerHTML = diff < 0 ? `Il manque <strong>${fmt(-diff)} DT</strong>` : `Monnaie à rendre : <strong>${fmt(diff)} DT</strong>`;
    }
    form.querySelectorAll('input[name=Mode]').forEach(r => r.addEventListener('change', majMode));
    recu.addEventListener('input', majRendu);
    form.querySelectorAll('[data-billet]').forEach(b => b.addEventListener('click', () => {
        const total = calcul?.totalTtc || 0;
        recu.value = b.dataset.billet === 'juste' ? fmt(total).replace(/\s/g, '') : String((lire(recu.value) || 0) + +b.dataset.billet);
        majRendu();
    }));
    form.addEventListener('submit', e => {
        if (mode() === 'Especes' && lire(recu.value) != null && calcul && lire(recu.value) < calcul.totalTtc) { e.preventDefault(); dire('Espèces reçues inférieures au total.', true); recu.focus(); return; }
        if (recu.value) recu.value = String(lire(recu.value) ?? '').replace('.', ',');
        bouton.disabled = true;
    });

    majMode();
    void recalculer();
    charger();
})();
