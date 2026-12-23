// S32 : saisie rapide des lignes d'un document. On tape (ou on scanne) un code-barres, une référence ou un début de désignation,
// puis Entrée : l'article est placé sur une ligne vide (ou une nouvelle ligne), ou sa quantité augmente de 1 s'il y est déjà.
// Fonctionne avec tout tableau de lignes dont chaque ligne a un <select name="….ArticleId"> et un champ « ….Quantite ».
(function () {
    document.querySelectorAll('[data-saisie-rapide]').forEach(function (bloc) {
        const table = document.querySelector(bloc.dataset.table);
        const ajouter = document.querySelector(bloc.dataset.ajouter);
        const champ = bloc.querySelector('input');
        const liste = bloc.querySelector('[role=listbox]');
        const etat = bloc.querySelector('.saisie-rapide-etat');
        if (!table || !champ) return;
        let chargement = null, choix = [], actif = -1, file = Promise.resolve();

        // La liste des articles n'est demandée qu'une fois.
        function charger() {
            chargement = chargement || fetch('/Recherche?handler=Articles', { headers: { 'Accept': 'application/json' } })
                .then(r => r.ok ? r.json() : []).catch(() => []);
            return chargement;
        }
        const lignes = () => Array.from(table.querySelectorAll('tbody tr')).filter(tr => tr.querySelector('select[name$=".ArticleId"]'));
        const select = tr => tr.querySelector('select[name$=".ArticleId"]');
        const quantite = tr => tr.querySelector('input[name$=".Quantite"]');
        const dire = (texte, erreur) => { etat.textContent = texte; etat.classList.toggle('text-danger', !!erreur); };

        function fermer() { liste.hidden = true; liste.innerHTML = ''; champ.setAttribute('aria-expanded', 'false'); choix = []; actif = -1; }

        // n : quantité ajoutée (1 pièce, ou un carton entier quand on a scanné le code du carton — S44).
        function placer(a, n) {
            n = n || 1;
            fermer();
            const existante = lignes().find(tr => select(tr).value === String(a.id));
            if (existante) {
                const q = quantite(existante);
                q.value = (parseInt(q.value, 10) || 0) + n;
                q.dispatchEvent(new Event('input', { bubbles: true })); q.dispatchEvent(new Event('change', { bubbles: true }));
                dire(`${a.r} : quantité portée à ${q.value}${n > 1 ? ` (+1 carton de ${n})` : ''}.`);
            } else {
                let tr = lignes().find(t => !select(t).value);
                if (!tr && ajouter) { ajouter.click(); tr = lignes().find(t => !select(t).value) || lignes().at(-1); }
                if (!tr) return dire('Impossible d\'ajouter une ligne.', true);
                const s = select(tr);
                if (!Array.from(s.options).some(o => o.value === String(a.id)))
                    return dire(`${a.r} ne peut pas être choisi sur ce document (article absent de la liste).`, true);
                s.value = String(a.id);
                s.dispatchEvent(new Event('change', { bubbles: true }));
                const q = quantite(tr);
                if (q && (!q.value || n > 1)) { q.value = n; q.dispatchEvent(new Event('input', { bubbles: true })); }
                dire(`${a.r} – ${a.l} ajouté${n > 1 ? ` : 1 carton de ${n}` : ''}.`);
            }
            champ.focus();
        }

        function montrer(trouves) {
            choix = trouves.slice(0, 8); actif = 0;
            liste.innerHTML = '';
            choix.forEach((a, i) => {
                const li = document.createElement('li');
                const b = document.createElement('button');
                b.type = 'button'; b.setAttribute('role', 'option'); b.id = 'saisie-rapide-' + i;
                b.textContent = `${a.r} – ${a.l}`;
                b.addEventListener('mousedown', ev => { ev.preventDefault(); placer(a); });
                li.appendChild(b); liste.appendChild(li);
            });
            liste.hidden = false; champ.setAttribute('aria-expanded', 'true');
            surligner();
        }
        function surligner() {
            liste.querySelectorAll('[role=option]').forEach((b, i) => b.setAttribute('aria-selected', i === actif ? 'true' : 'false'));
            if (actif >= 0) champ.setAttribute('aria-activedescendant', 'saisie-rapide-' + actif); else champ.removeAttribute('aria-activedescendant');
        }

        // valeur : texte à résoudre (pris au moment de la frappe d'Entrée, pour une douchette qui enchaîne les codes).
        async function chercher(valider, valeur) {
            const q = (valeur ?? champ.value).trim().toLowerCase();
            if (q.length < 2) { fermer(); return; }
            const tous = await charger();
            if (!valider && champ.value.trim().toLowerCase() !== q) return;   // saisie déjà changée : réponse périmée
            const exact = tous.find(a => (a.c && a.c.toLowerCase() === q) || a.r.toLowerCase() === q);
            if (valider && exact) return placer(exact);
            const carton = tous.find(a => a.cc && a.p && a.cc.toLowerCase() === q);
            if (valider && carton) return placer(carton, carton.p);
            const trouves = tous.filter(a => a.r.toLowerCase().includes(q) || a.l.toLowerCase().includes(q) || (a.c && a.c.includes(q)));
            if (valider && trouves.length === 1) return placer(trouves[0]);
            if (!trouves.length) { fermer(); return dire(`Aucun article ne correspond à « ${q} ».`, true); }
            if (valider && !champ.value) champ.value = q;
            dire(`${trouves.length} article(s) : flèches puis Entrée pour choisir.`);
            montrer(trouves);
        }

        champ.addEventListener('focus', charger, { once: true });
        champ.addEventListener('input', () => chercher(false));
        champ.addEventListener('blur', () => setTimeout(fermer, 150));
        champ.addEventListener('keydown', ev => {
            if (ev.key === 'ArrowDown' && choix.length) { ev.preventDefault(); actif = (actif + 1) % choix.length; surligner(); }
            else if (ev.key === 'ArrowUp' && choix.length) { ev.preventDefault(); actif = (actif - 1 + choix.length) % choix.length; surligner(); }
            else if (ev.key === 'Escape') { fermer(); }
            else if (ev.key === 'Enter') {
                ev.preventDefault();   // ne jamais envoyer le formulaire depuis ce champ
                if (!liste.hidden && actif >= 0 && choix[actif]) { const a = choix[actif]; champ.value = ''; placer(a); return; }
                const valeur = champ.value;
                champ.value = '';
                fermer();
                // Les codes sont traités dans l'ordre, même si la douchette en envoie un second avant la fin du premier.
                file = file.then(() => chercher(true, valeur)).catch(() => {});
            }
        });
    });
})();
