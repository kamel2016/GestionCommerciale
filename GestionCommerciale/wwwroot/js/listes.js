/*
 * S66 : outils communs des listes.
 * 1. Sélection multiple : un tableau [data-selection="<id du formulaire>"] porte une case par ligne (name="ids",
 *    form="<id>") et une case [data-tout] dans l'en-tête. Dès qu'une case est cochée, la barre d'actions (le formulaire
 *    POST) apparaît avec le nombre coché. Un bouton [data-confirmer="…"] demande confirmation avant l'envoi.
 * 2. Vues enregistrées : un formulaire de filtres GET [data-vues="<nom>"] reçoit « Enregistrer cette vue » et la liste des
 *    vues déjà enregistrées. Elles sont gardées dans CE navigateur, pour l'utilisateur connecté (aucune donnée envoyée).
 */
(function () {
    // ---- 1. Sélection multiple ----
    document.querySelectorAll('table[data-selection]').forEach(table => {
        const form = document.getElementById(table.dataset.selection);
        if (!form) return;
        const cases = () => Array.from(table.querySelectorAll('tbody input[type=checkbox][name="ids"]'));
        const tout = table.querySelector('[data-tout]');
        const compte = form.querySelector('[data-compte]');

        function maj() {
            const toutes = cases(), cochees = toutes.filter(c => c.checked);
            form.hidden = cochees.length === 0;
            if (compte) compte.textContent = cochees.length;
            toutes.forEach(c => c.closest('tr')?.classList.toggle('ligne-cochee', c.checked));
            if (tout) {
                tout.checked = cochees.length > 0 && cochees.length === toutes.length;
                tout.indeterminate = cochees.length > 0 && cochees.length < toutes.length;
            }
            document.body.classList.toggle('avec-barre-selection', !form.hidden);
        }
        table.addEventListener('change', e => {
            if (e.target === tout) cases().forEach(c => { c.checked = tout.checked; });
            maj();
        });
        form.querySelector('[data-decocher]')?.addEventListener('click', () => { cases().forEach(c => { c.checked = false; }); maj(); });
        form.addEventListener('submit', e => {
            const bouton = e.submitter;
            if (bouton && bouton.dataset.confirmer && !window.confirm(bouton.dataset.confirmer)) e.preventDefault();
        });
        maj();   // cases gardées par le navigateur après « Retour »
    });

    // ---- 2. Vues enregistrées ----
    const utilisateur = document.body.dataset.utilisateur || 'anonyme';
    document.querySelectorAll('form[data-vues]').forEach(form => {
        const cle = `gc-vues:${utilisateur}:${form.dataset.vues}`;
        const lire = () => { try { return JSON.parse(localStorage.getItem(cle)) || []; } catch { return []; } };
        const ecrire = v => { try { localStorage.setItem(cle, JSON.stringify(v)); } catch { /* stockage plein ou interdit */ } };
        const requeteActuelle = () => {
            const p = new URLSearchParams(location.search);
            ['PageIndex', 'handler'].forEach(k => p.delete(k));
            p.sort();
            return p.toString();
        };

        const bloc = document.createElement('div');
        bloc.className = 'vues-enregistrees';
        bloc.setAttribute('aria-label', 'Mes vues enregistrées');
        form.insertAdjacentElement('afterend', bloc);

        function afficher(saisie) {
            const vues = lire(), actuelle = requeteActuelle();
            bloc.replaceChildren();
            const titre = document.createElement('span');
            titre.className = 'vues-titre';
            titre.textContent = 'Mes vues :';
            bloc.append(titre);
            vues.forEach((v, i) => {
                const puce = document.createElement('span');
                puce.className = 'vue-puce vue-perso' + (v.q === actuelle ? ' active' : '');
                const lien = document.createElement('a');
                lien.href = location.pathname + (v.q ? '?' + v.q : '');
                lien.textContent = v.nom;
                if (v.q === actuelle) lien.setAttribute('aria-current', 'true');
                const suppr = document.createElement('button');
                suppr.type = 'button';
                suppr.className = 'vue-suppr';
                suppr.setAttribute('aria-label', `Supprimer la vue « ${v.nom} »`);
                suppr.textContent = '×';
                suppr.addEventListener('click', () => { const l = lire(); l.splice(i, 1); ecrire(l); afficher(); });
                puce.append(lien, suppr);
                bloc.append(puce);
            });
            if (saisie) {
                const champ = document.createElement('input');
                champ.type = 'text'; champ.maxLength = 40; champ.className = 'form-control form-control-sm vue-nom';
                champ.placeholder = 'Nom de la vue'; champ.setAttribute('aria-label', 'Nom de la vue');
                const ok = document.createElement('button');
                ok.type = 'button'; ok.className = 'btn btn-primary btn-sm'; ok.textContent = 'Enregistrer';
                const annuler = document.createElement('button');
                annuler.type = 'button'; annuler.className = 'btn btn-link btn-sm'; annuler.textContent = 'Annuler';
                const valider = () => {
                    const nom = champ.value.trim();
                    if (!nom) { champ.focus(); return; }
                    const l = lire().filter(v => v.nom !== nom);
                    l.push({ nom, q: actuelle });
                    ecrire(l.slice(-12));
                    afficher();
                };
                ok.addEventListener('click', valider);
                annuler.addEventListener('click', () => afficher());
                champ.addEventListener('keydown', e => {
                    if (e.key === 'Enter') { e.preventDefault(); valider(); }
                    if (e.key === 'Escape') { e.stopPropagation(); afficher(); }
                });
                bloc.append(champ, ok, annuler);
                champ.focus();
            } else if (actuelle && !vues.some(v => v.q === actuelle)) {
                const ajouter = document.createElement('button');
                ajouter.type = 'button'; ajouter.className = 'btn btn-link btn-sm vue-ajouter';
                ajouter.innerHTML = '<i class="fa-solid fa-bookmark" aria-hidden="true"></i>Enregistrer ces filtres';
                ajouter.addEventListener('click', () => afficher(true));
                bloc.append(ajouter);
            } else if (!vues.length) {
                const aide = document.createElement('span');
                aide.className = 'vues-aide';
                aide.textContent = 'Filtrez la liste, puis enregistrez les filtres pour les retrouver en un clic.';
                bloc.append(aide);
            }
        }
        afficher();
    });
})();
