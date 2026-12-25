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
    // S69 : aussi les tableaux de détail hors bandeau .tableau (lignes d'un avoir, factures d'un fournisseur…) ;
    // les cases à cocher de sélection (S66) ne font pas d'un tableau de liste un tableau de saisie.
    document.querySelectorAll('.tableau table.table, main table.table:not(.sans-cartes)').forEach(function (table) {
        if (table.classList.contains('sans-cartes') || table.dataset.cartes === 'fait') return;
        table.dataset.cartes = 'fait';
        if (!table.classList.contains('cartes-mobile') && table.querySelector('tbody input:not([type=hidden]):not(.col-case input), tbody select, tbody textarea')) return;
        var titres = Array.from(table.querySelectorAll('thead th')).map(function (th) { return th.textContent.trim(); });
        if (!titres.length) return;
        table.classList.add('cartes-mobile');
        // Lignes de total (tfoot) : pas de titre de colonne, le libellé de la ligne suffit (« Total HT … 600,000 »).
        table.querySelectorAll('tfoot tr').forEach(function (tr) { tr.classList.add('ligne-total'); });
        function etiqueter() {
            table.querySelectorAll('tbody tr').forEach(function (tr) {
                var col = 0;
                Array.from(tr.children).forEach(function (td) {
                    var portee = td.colSpan || 1;
                    if (portee === 1 && titres[col] && !td.hasAttribute('data-label')) td.setAttribute('data-label', titres[col]);
                    if (portee > 1) td.classList.add('cellule-large');
                    col += portee;
                });
            });
        }
        etiqueter();
        // S69 : lignes ajoutées après coup par la page (articles d'une commande, ligne de saisie) : titres posés aussi.
        table.querySelectorAll('tbody').forEach(function (corps) { new MutationObserver(etiqueter).observe(corps, { childList: true }); });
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

// S57 : bouton « Aide » dans l'en-tête de chaque page (ordinateur) : ouvre le sujet de l'aide de la page en cours.
(function () {
    var lien = document.body.dataset.aide;
    var tete = document.querySelector('.app-main .page-head');
    if (!lien || !tete || /\/aide$/i.test(location.pathname)) return;
    var actions = tete.querySelector('.page-actions');
    if (!actions) { actions = document.createElement('div'); actions.className = 'page-actions'; tete.appendChild(actions); }
    var a = document.createElement('a');
    a.href = lien; a.className = 'btn btn-link aide-page-bouton';
    a.innerHTML = '<i class="fa-solid fa-circle-question" aria-hidden="true"></i>';
    a.appendChild(document.createTextNode(document.body.dataset.aideLibelle || 'Aide'));
    actions.appendChild(a);
})();

// S59 : cloche des notifications. Lit /Notifications?handler=Json toutes les minutes (onglet visible) ;
// le navigateur retient l'heure (celle du serveur) de la dernière consultation : rien n'est écrit en base.
(function () {
    const bloc = document.querySelector('[data-cloche]');
    const mobile = document.querySelector('[data-cloche-mobile]');
    if (!bloc && !mobile) return;
    const CLE = 'gc-notif-vu';
    const bouton = bloc?.querySelector('.cloche-bouton');
    const panneau = bloc?.querySelector('.cloche-panneau');
    const liste = bloc?.querySelector('[data-cloche-liste]');
    const vide = bloc?.querySelector('[data-cloche-vide]');
    const annonce = bloc?.querySelector('[data-cloche-annonce]');
    const badges = [bloc?.querySelector('.cloche-badge'), mobile?.querySelector('.cloche-badge')].filter(Boolean);
    let dernier = null, precedent = null;

    const vu = () => { try { return localStorage.getItem(CLE) || ''; } catch { return ''; } };
    const marquerVu = () => { if (dernier) try { localStorage.setItem(CLE, dernier.maintenant); } catch { } };

    function afficher() {
        if (!dernier) return;
        const depuis = vu();
        const nouveaux = dernier.elements.filter(e => e.date > depuis).length;
        for (const b of badges) { b.hidden = nouveaux === 0; b.textContent = nouveaux > 9 ? '9+' : String(nouveaux); }
        const libelle = nouveaux ? `Notifications : ${nouveaux} nouvelle${nouveaux > 1 ? 's' : ''}` : 'Notifications';
        for (const el of [bouton, mobile]) if (el) { el.setAttribute('aria-label', libelle); el.title = libelle; }
        if (precedent !== null && nouveaux > precedent && annonce) annonce.textContent = libelle;
        precedent = nouveaux;
        if (!liste) return;
        liste.replaceChildren(...dernier.elements.map(e => {
            const li = document.createElement('li');
            li.className = `notif notif-${e.type}` + (e.date > depuis ? ' notif-nouveau' : '');
            const a = document.createElement('a'); a.href = e.lien;
            const ic = document.createElement('span'); ic.className = 'notif-icone'; ic.setAttribute('aria-hidden', 'true');
            const i = document.createElement('i'); i.className = `fa-solid ${e.icone}`; ic.appendChild(i);
            const tx = document.createElement('span'); tx.className = 'notif-texte';
            const t = document.createElement('span'); t.className = 'notif-titre'; t.textContent = e.titre;
            const d = document.createElement('span'); d.className = 'notif-detail'; d.textContent = e.detail;
            tx.append(t, d);
            const q = document.createElement('time'); q.className = 'notif-quand'; q.dateTime = e.date; q.textContent = e.quand;
            a.append(ic, tx, q); li.appendChild(a); return li;
        }));
        vide.hidden = dernier.elements.length > 0;
    }

    async function charger() {
        try {
            const r = await fetch('/Notifications?handler=Json', { credentials: 'same-origin', headers: { Accept: 'application/json' } });
            if (!r.ok || !(r.headers.get('content-type') || '').includes('json')) return;
            dernier = await r.json(); afficher();
        } catch { /* hors ligne : on garde l'affichage */ }
    }

    function fermer(rendreFocus) {
        if (!panneau || panneau.hidden) return;
        panneau.hidden = true; bouton.setAttribute('aria-expanded', 'false');
        afficher();   // les points « nouveau » disparaissent
        if (rendreFocus) bouton.focus();
    }
    bouton?.addEventListener('click', e => {
        e.preventDefault();
        if (!panneau.hidden) { fermer(false); return; }
        panneau.hidden = false; bouton.setAttribute('aria-expanded', 'true');
        marquerVu();
        for (const b of badges) b.hidden = true;
        precedent = 0;
        panneau.querySelector('a')?.focus();
        void charger();
    });
    mobile?.addEventListener('click', marquerVu);
    document.addEventListener('click', e => { if (bloc && !bloc.contains(e.target)) fermer(false); });
    document.addEventListener('keydown', e => { if (e.key === 'Escape' && panneau && !panneau.hidden) { e.stopPropagation(); fermer(true); } }, true);
    window.addEventListener('storage', e => { if (e.key === CLE) afficher(); });   // autre onglet
    document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') void charger(); });
    setInterval(() => { if (document.visibilityState === 'visible') void charger(); }, 60000);
    void charger();
})();

// S60 : raccourcis clavier du personnel interne (liste dans l'aide, sujet « raccourcis », et avec la touche « ? »).
//   ?          afficher les raccourcis          Alt+N        nouveau document de la liste
//   Alt+L      ajouter une ligne                Ctrl+Entrée  enregistrer le formulaire en cours
//   Échap      fermer la fenêtre ou le menu     /            rechercher (S32)
(function () {
    if (document.body.dataset.raccourcis !== 'oui') return;
    const enSaisie = t => t && (t.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(t.tagName));
    const visible = el => el && el.offsetParent !== null && !el.disabled;
    const RACCOURCIS = [
        ['/', 'Aller à la recherche'],
        ['?', 'Afficher cette liste'],
        ['Alt + N', 'Nouveau document (dans une liste : nouvelle facture, nouveau client…)'],
        ['Alt + L', 'Ajouter une ligne dans une saisie (devis, commande, facture…)'],
        ['Ctrl + Entrée', 'Enregistrer le formulaire en cours de saisie'],
        ['Échap', 'Fermer la fenêtre ou le menu']
    ];
    let fenetre = null;

    function afficherAide() {
        if (!fenetre) {
            fenetre = document.createElement('dialog');
            fenetre.className = 'raccourcis-fenetre';
            fenetre.setAttribute('aria-labelledby', 'raccourcis-titre');
            const titre = document.createElement('h2'); titre.id = 'raccourcis-titre'; titre.textContent = 'Raccourcis clavier';
            const dl = document.createElement('dl');
            for (const [touche, effet] of RACCOURCIS) {
                const dt = document.createElement('dt');
                touche.split(' + ').forEach((k, i) => { if (i) dt.append(' + '); const kbd = document.createElement('kbd'); kbd.textContent = k; dt.appendChild(kbd); });
                const dd = document.createElement('dd'); dd.textContent = effet;
                dl.append(dt, dd);
            }
            const pied = document.createElement('div'); pied.className = 'raccourcis-pied';
            const lien = document.createElement('a'); lien.href = '/Aide#raccourcis'; lien.textContent = 'Voir dans l\'aide';
            const fermer = document.createElement('button'); fermer.type = 'button'; fermer.className = 'btn btn-primary btn-sm'; fermer.textContent = 'Fermer';
            fermer.addEventListener('click', () => fenetre.close());
            pied.append(lien, fermer);
            fenetre.append(titre, dl, pied);
            fenetre.addEventListener('click', e => { if (e.target === fenetre) fenetre.close(); });   // clic sur le fond
            document.body.appendChild(fenetre);
        }
        if (!fenetre.open) fenetre.showModal();
        fenetre.querySelector('button').focus();
    }

    function nouveau() {
        const zone = document.querySelector('.app-main .page-head .page-actions');
        if (!zone) return false;
        const liens = [...zone.querySelectorAll('a[href]')].filter(visible);
        const creer = liens.filter(a => /\/create[a-z]*$/i.test(new URL(a.href, location.href).pathname));
        const cible = liens.find(a => a.matches('[data-raccourci-nouveau]')) || creer.find(a => a.matches('.btn-primary')) || creer[0];
        if (!cible) return false;
        cible.click();
        return true;
    }

    function ajouterLigne() {
        const bouton = [...document.querySelectorAll('[data-raccourci-ligne]')].find(visible);
        if (!bouton) return false;
        bouton.click();
        return true;
    }

    function enregistrer(t) {
        const form = t && t.closest ? t.closest('form') : null;
        if (!form) return false;
        const bouton = [...form.querySelectorAll('button[type="submit"], button:not([type]), input[type="submit"]')].find(visible);
        if (bouton) form.requestSubmit(bouton); else form.requestSubmit();
        return true;
    }

    document.addEventListener('keydown', e => {
        if (e.defaultPrevented || e.isComposing) return;
        const t = e.target;
        if (e.key === 'Enter' && (e.ctrlKey || e.metaKey) && !e.altKey) {
            if (enregistrer(t)) e.preventDefault();
            return;
        }
        if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey) {
            if (e.code === 'KeyN' && !enSaisie(t) && nouveau()) e.preventDefault();
            else if (e.code === 'KeyL' && ajouterLigne()) e.preventDefault();
            return;
        }
        if (e.key === '?' && !e.ctrlKey && !e.metaKey && !e.altKey && !enSaisie(t)) {
            e.preventDefault();
            afficherAide();
        }
    });
})();

// S61 : choix du thème (automatique → clair → sombre), gardé dans le navigateur. « Automatique » suit le réglage du téléphone ou de l'ordinateur.
(function () {
    const CLE = 'gc-theme', ordre = ['auto', 'clair', 'sombre'];
    const media = window.matchMedia ? matchMedia('(prefers-color-scheme: dark)') : null;
    const lire = () => { try { return localStorage.getItem(CLE) || 'auto'; } catch { return 'auto'; } };
    function appliquer() {
        const t = lire();
        const sombre = t === 'sombre' || (t === 'auto' && media?.matches);
        if (sombre) document.documentElement.dataset.theme = 'sombre'; else delete document.documentElement.dataset.theme;
        for (const b of document.querySelectorAll('[data-theme-bouton]')) {
            const libelle = b.dataset[t] || t;
            b.querySelector('span').textContent = libelle;
            b.setAttribute('aria-label', libelle);
        }
    }
    document.addEventListener('click', e => {
        const b = e.target.closest?.('[data-theme-bouton]');
        if (!b) return;
        const suivant = ordre[(ordre.indexOf(lire()) + 1) % ordre.length];
        try { localStorage.setItem(CLE, suivant); } catch { }
        appliquer();
    });
    media?.addEventListener?.('change', appliquer);
    window.addEventListener('storage', e => { if (e.key === CLE) appliquer(); });
    appliquer();
})();
