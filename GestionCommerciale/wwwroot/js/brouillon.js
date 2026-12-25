/*
 * S67 : saisie protégée.
 * - form[data-protege] : avertit avant de quitter la page si des champs ont été modifiés et pas enregistrés.
 * - form[data-brouillon="<nom>"] : en plus, la saisie est gardée dans CE navigateur toutes les secondes (pour
 *   l'utilisateur connecté) ; si la page est rouverte après une coupure, une fermeture ou un téléphone qui s'éteint,
 *   un bandeau propose « Reprendre la saisie » ou « Ignorer ». Le brouillon est effacé une fois le document enregistré.
 * Les lignes ajoutées dynamiquement sont recréées avec le bouton « Ajouter une ligne » de la page ([data-raccourci-ligne]),
 * puis remplies dans l'ordre. Une page qui garde ses lignes autrement écoute l'évènement « brouillon:restaure ».
 * Rien n'est envoyé au serveur ; le jeton anti-falsification et les mots de passe ne sont jamais gardés.
 */
(function () {
    const utilisateur = document.body.dataset.utilisateur || 'anonyme';
    const DUREE_MAX = 7 * 24 * 3600 * 1000;   // un brouillon de plus de 7 jours est oublié
    const CLE_ENVOI = 'gc-brouillon-envoye';
    const stockage = {
        lire: k => { try { return JSON.parse(localStorage.getItem(k)); } catch { return null; } },
        ecrire: (k, v) => { try { localStorage.setItem(k, JSON.stringify(v)); } catch { /* plein ou interdit */ } },
        effacer: k => { try { localStorage.removeItem(k); } catch { /* interdit */ } }
    };

    // Un formulaire envoyé : si la page suivante est une AUTRE adresse, l'enregistrement a réussi → brouillon effacé.
    // Même adresse : le serveur a renvoyé la page avec une erreur, la saisie reste à l'écran et le brouillon est gardé.
    try {
        const envoi = JSON.parse(sessionStorage.getItem(CLE_ENVOI) || 'null');
        sessionStorage.removeItem(CLE_ENVOI);
        if (envoi && envoi.chemin !== location.pathname) stockage.effacer(envoi.cle);
    } catch { /* sessionStorage interdit */ }

    const exclu = c => !c.name && !c.dataset.champ
        || c.name === '__RequestVerificationToken' || c.type === 'password' || c.type === 'file'
        || c.type === 'submit' || c.type === 'button' || c.disabled || c.closest('[data-brouillon-ignorer]');
    const champs = form => [...form.elements].filter(c => /^(INPUT|SELECT|TEXTAREA)$/.test(c.tagName) && !exclu(c));
    const ident = c => c.name ? c.name.replace(/\[\d+\]/g, '[]') : 'champ:' + c.dataset.champ;
    const valeur = c => c.type === 'checkbox' || c.type === 'radio' ? c.checked : c.tagName === 'SELECT' && c.multiple
        ? [...c.selectedOptions].map(o => o.value) : c.value;

    function photo(form) {
        return champs(form).map(c => [ident(c), valeur(c)]);
    }

    function appliquer(form, valeurs) {
        // 1. assez de lignes : on clique sur « Ajouter une ligne » autant de fois que nécessaire.
        const besoin = {}, present = {};
        valeurs.forEach(([k]) => { besoin[k] = (besoin[k] || 0) + 1; });
        const compter = () => { Object.keys(present).forEach(k => delete present[k]); champs(form).forEach(c => { const k = ident(c); present[k] = (present[k] || 0) + 1; }); };
        const ajouter = form.querySelector('[data-raccourci-ligne]') || document.querySelector('[data-raccourci-ligne]');
        compter();
        for (let i = 0; ajouter && i < 200 && Object.keys(besoin).some(k => k.includes('[]') && (present[k] || 0) < besoin[k]); i++) {
            if (ajouter.getAttribute('onclick')) break;   // ajout par fenêtre de choix : la page restaure elle-même
            ajouter.click();
            compter();
        }
        // 2. valeurs dans l'ordre, par nom (la n-ième « Lignes[].Quantite » va dans la n-ième ligne).
        const vus = {};
        const liste = champs(form);
        const parNom = {};
        liste.forEach(c => { (parNom[ident(c)] = parNom[ident(c)] || []).push(c); });
        valeurs.forEach(([k, v]) => {
            const n = vus[k] = (vus[k] || 0);
            vus[k]++;
            const c = (parNom[k] || [])[n];
            if (!c) return;
            if (c.type === 'checkbox' || c.type === 'radio') c.checked = !!v;
            else if (Array.isArray(v)) [...c.options].forEach(o => { o.selected = v.includes(o.value); });
            else c.value = v;
            c.dispatchEvent(new Event('change', { bubbles: true }));   // recalcul des totaux, prix de la fiche…
        });
        // 3. le prix proposé au changement d'article ne doit pas écraser le prix saisi : on repasse les valeurs sans évènement.
        const vus2 = {};
        valeurs.forEach(([k, v]) => {
            const n = vus2[k] = (vus2[k] || 0); vus2[k]++;
            const c = (parNom[k] || [])[n];
            if (c && c.type !== 'checkbox' && c.type !== 'radio' && !Array.isArray(v) && c.value !== v) {
                c.value = v; c.dispatchEvent(new Event('input', { bubbles: true }));
            }
        });
        form.dispatchEvent(new CustomEvent('brouillon:restaure', { bubbles: true }));
    }

    function bandeau(form, brouillon, cle, reprendre) {
        const div = document.createElement('div');
        div.className = 'alert alert-info bandeau-brouillon';
        div.setAttribute('role', 'status');
        const quand = new Date(brouillon.t);
        const texte = document.createElement('span');
        texte.innerHTML = '<i class="fa-solid fa-clock-rotate-left" aria-hidden="true"></i>';
        texte.append(` Une saisie non enregistrée du ${quand.toLocaleDateString('fr-FR')} à ${quand.toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' })} a été retrouvée sur cet appareil.`);
        const oui = document.createElement('button');
        oui.type = 'button'; oui.className = 'btn btn-primary btn-sm'; oui.textContent = 'Reprendre la saisie';
        const non = document.createElement('button');
        non.type = 'button'; non.className = 'btn btn-link btn-sm'; non.textContent = 'Ignorer';
        oui.addEventListener('click', () => { div.remove(); reprendre(); });
        non.addEventListener('click', () => { div.remove(); stockage.effacer(cle); });
        div.append(texte, oui, non);
        form.insertAdjacentElement('beforebegin', div);
        oui.focus({ preventScroll: true });
    }

    let modifie = false, envoiEnCours = false;
    window.addEventListener('beforeunload', e => {
        if (!modifie || envoiEnCours) return;
        e.preventDefault();
        e.returnValue = '';   // le navigateur affiche son propre message « Quitter la page ? »
    });

    document.querySelectorAll('form[data-protege], form[data-brouillon]').forEach(form => {
        const nom = form.dataset.brouillon;
        const cle = nom ? `gc-brouillon:${utilisateur}:${location.pathname}:${nom}` : null;
        let depart = JSON.stringify(photo(form)), minuterie = null;

        function enregistrer() {
            minuterie = null;
            const p = photo(form), s = JSON.stringify(p);
            modifie = s !== depart;
            if (!cle) return;
            if (modifie) stockage.ecrire(cle, { t: Date.now(), v: p });
        }
        const planifier = () => { if (!minuterie) minuterie = setTimeout(enregistrer, 800); };
        form.addEventListener('input', planifier);
        form.addEventListener('change', planifier);
        new MutationObserver(planifier).observe(form, { childList: true, subtree: true });   // ligne ajoutée ou retirée
        form.addEventListener('submit', e => {
            setTimeout(() => {   // après les autres écouteurs : un envoi annulé (confirmation refusée) ne compte pas
                if (e.defaultPrevented) return;
                envoiEnCours = true;
                if (cle) {
                    enregistrer();
                    try { sessionStorage.setItem(CLE_ENVOI, JSON.stringify({ cle, chemin: location.pathname })); } catch { /* interdit */ }
                }
            });
        });
        form.querySelectorAll('a[data-abandon], a.btn-link, a.btn-secondary, a.btn-outline-secondary').forEach(a => {
            if (/annuler|retour/i.test(a.textContent)) a.addEventListener('click', () => { if (cle) stockage.effacer(cle); modifie = false; });
        });

        if (!cle) return;
        const brouillon = stockage.lire(cle);
        if (!brouillon || !Array.isArray(brouillon.v) || Date.now() - brouillon.t > DUREE_MAX) { if (brouillon) stockage.effacer(cle); return; }
        if (JSON.stringify(brouillon.v) === depart) return;   // déjà à l'écran (page renvoyée après une erreur)
        if (form.querySelector('.is-invalid, .field-validation-error:not(:empty)') || document.querySelector('.validation-summary-errors')) return;
        bandeau(form, brouillon, cle, () => {
            appliquer(form, brouillon.v);
            depart = '';      // la saisie reprise n'est pas encore enregistrée
            modifie = true;
        });
    });
})();
