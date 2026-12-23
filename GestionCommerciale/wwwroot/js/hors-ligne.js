/*
 * S49 : commandes du commercial sans réseau.
 * - Enregistre le service worker (sw.js) qui garde les pages terrain sur le téléphone.
 * - Sur la fiche client, la commande part par fetch avec une clé unique ; sans réseau (ou si l'envoi échoue en route),
 *   elle est gardée dans le téléphone (localStorage) et renvoyée au retour du réseau avec la même clé : le serveur ne crée
 *   jamais de doublon. Une commande refusée par le serveur (stock, plafond…) reste affichée avec le motif.
 * - Chaque commande gardée porte le compte qui l'a prise : seules celles du compte connecté sont envoyées.
 */
(function () {
    const panneau = document.getElementById('file-hors-ligne');
    if (!panneau) return;
    const T = panneau.dataset;
    const CLE = 'gc-commandes-hors-ligne';
    const utilisateur = T.utilisateur || '';
    const fmt = n => n.toLocaleString('fr-FR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });

    if ('serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(() => { });

    const lire = () => { try { return JSON.parse(localStorage.getItem(CLE) || '[]'); } catch { return []; } };
    const ecrire = l => localStorage.setItem(CLE, JSON.stringify(l));
    const miennes = () => lire().filter(c => c.utilisateur === utilisateur);
    const jeton = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
    const cle = () => (crypto.randomUUID ? crypto.randomUUID() : 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, c => {
        const r = Math.random() * 16 | 0; return (c === 'x' ? r : (r & 0x3 | 0x8)).toString(16);
    }));
    const heureLocale = d => { const z = n => String(n).padStart(2, '0'); return `${d.getFullYear()}-${z(d.getMonth() + 1)}-${z(d.getDate())}T${z(d.getHours())}:${z(d.getMinutes())}:${z(d.getSeconds())}`; };

    /** Envoi d'une commande. Rend { ok, message } ; { refus } si le serveur refuse ; { reseau } si elle n'a pas pu partir. */
    async function envoyer(c) {
        const ctrl = new AbortController(); const minuterie = setTimeout(() => ctrl.abort(), 20000);
        try {
            const rep = await fetch(`/Terrain/Client/${c.clientId}?handler=HorsLigne`, {
                method: 'POST', signal: ctrl.signal, credentials: 'same-origin',
                headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': jeton() },
                body: JSON.stringify({ cle: c.cle, lignes: c.lignes, commentaire: c.commentaire, saisieLe: c.saisieLe })
            });
            const type = rep.headers.get('Content-Type') || '';
            if (rep.redirected || !type.includes('json')) return { reseau: true, session: true };   // session expirée : on garde
            const r = await rep.json();
            if (rep.ok && r.ok) return { ok: true, message: r.message };
            if (rep.status >= 500) return { reseau: true };
            return { refus: r.erreur || T.refusee };
        } catch { return { reseau: true }; }
        finally { clearTimeout(minuterie); }
    }

    let enCours = false;
    async function synchroniser() {
        if (enCours || !navigator.onLine) { afficher(); return; }
        enCours = true;
        const messages = [];
        let session = false;
        for (const c of miennes().filter(x => x.etat === 'attente')) {
            const r = await envoyer(c);
            const liste = lire();
            const i = liste.findIndex(x => x.cle === c.cle);
            if (r.ok) { if (i >= 0) liste.splice(i, 1); messages.push(r.message); }
            else if (r.refus) { if (i >= 0) { liste[i].etat = 'refusee'; liste[i].erreur = r.refus; } }
            else { session = !!r.session; ecrire(liste); break; }
            ecrire(liste);
        }
        enCours = false;
        afficher(messages, session);
    }

    function afficher(messages = [], session = false) {
        const liste = miennes();
        const ul = panneau.querySelector('[data-liste]');
        ul.innerHTML = '';
        liste.forEach(c => {
            const li = document.createElement('li');
            li.className = 'file-commande' + (c.etat === 'refusee' ? ' file-refusee' : '');
            const d = new Date(c.saisieLe);
            li.innerHTML = '<div><strong></strong><span class="small text-muted d-block"></span><span class="small d-block file-etat"></span></div>' +
                '<button type="button" class="btn btn-secondary btn-sm" data-supprimer></button>';
            li.querySelector('strong').textContent = c.clientNom;
            li.querySelector('.text-muted').textContent = `${c.lignes.length} ${c.lignes.length > 1 ? T.articles : T.article} · ${fmt(c.total)} ${T.ttc} · ${d.toLocaleDateString('fr-FR')} ${d.toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' })}`;
            li.querySelector('.file-etat').textContent = c.etat === 'refusee' ? T.refusee + ' ' + (c.erreur || '') : T.attente;
            const b = li.querySelector('[data-supprimer]');
            b.textContent = T.libelleSupprimer;
            b.addEventListener('click', () => {
                if (!confirm(T.confirmerSuppression)) return;
                ecrire(lire().filter(x => x.cle !== c.cle)); afficher();
            });
            ul.appendChild(li);
        });
        panneau.hidden = liste.length === 0 && messages.length === 0;
        panneau.querySelector('[data-compte]').textContent = liste.length;
        panneau.querySelector('[data-envoyer]').hidden = !liste.some(c => c.etat === 'attente');
        panneau.querySelector('[data-hors-ligne-etat]').textContent = !navigator.onLine ? T.sansReseau : session ? T.session : '';
        const ok = panneau.querySelector('[data-envoyees]');
        ok.hidden = messages.length === 0;
        ok.textContent = messages.join(' ');
    }

    panneau.querySelector('[data-envoyer]').addEventListener('click', synchroniser);
    window.addEventListener('online', synchroniser);
    window.addEventListener('offline', () => afficher());

    // Fiche client : prise de commande.
    const form = document.querySelector('form[data-commande-terrain]');
    if (form) {
        const bouton = document.getElementById('panier-envoyer');
        form.addEventListener('submit', async e => {
            if (e.defaultPrevented) return;          // confirmation refusée
            e.preventDefault();
            const lignes = [];
            let total = 0;
            form.querySelectorAll('.catalogue-article').forEach(li => {
                const q = parseInt(li.querySelector('input[type=number]').value, 10) || 0;
                if (q > 0) {
                    lignes.push({ articleId: parseInt(li.querySelector('input[type=hidden]').value, 10), quantite: q });
                    total += q * parseFloat(li.dataset.prix) * (1 + parseFloat(li.dataset.tva) / 100);
                }
            });
            if (!lignes.length) { bouton.disabled = false; return; }
            const commande = {
                cle: cle(), utilisateur, clientId: parseInt(form.dataset.client, 10), clientNom: form.dataset.clientNom,
                lignes, commentaire: form.querySelector('textarea[name=Commentaire]')?.value || null,
                saisieLe: heureLocale(new Date()), total: Math.round(total * 1000) / 1000, etat: 'attente'
            };
            const erreur = form.querySelector('[data-erreur-envoi]');
            erreur.hidden = true;
            const r = navigator.onLine ? await envoyer(commande) : { reseau: true };
            if (r.ok) { sessionStorage.setItem('gc-terrain-message', r.message); location.href = '/Terrain'; return; }
            if (r.refus) { erreur.textContent = r.refus; erreur.hidden = false; bouton.disabled = false; erreur.scrollIntoView({ block: 'center' }); return; }
            ecrire([...lire(), commande]);
            sessionStorage.setItem('gc-terrain-message', T.gardee.replace('{0}', commande.clientNom));
            sessionStorage.setItem('gc-terrain-message-type', 'warning');
            location.href = '/Terrain';
        });
    }

    const message = sessionStorage.getItem('gc-terrain-message');
    if (message) {
        sessionStorage.removeItem('gc-terrain-message');
        const type = sessionStorage.getItem('gc-terrain-message-type') || 'success';
        sessionStorage.removeItem('gc-terrain-message-type');
        const div = document.createElement('div');
        div.className = 'alert alert-' + type; div.setAttribute('role', 'status'); div.textContent = message;
        panneau.parentNode.insertBefore(div, panneau);
    }
    afficher();
    synchroniser();
})();
