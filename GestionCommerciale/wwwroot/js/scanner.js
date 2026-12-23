// S44 : scanner un code-barres avec l'appareil photo (téléphone, tablette, ordinateur avec webcam).
// Chaque champ <input data-scanner="…"> reçoit un bouton « appareil photo ». Le code lu est traité comme s'il venait
// d'une douchette : il est écrit dans le champ, puis, selon le mode :
//   (vide)   : rien de plus, l'écran se ferme (ex. : code-barres d'une fiche article) ;
//   entree   : touche Entrée, l'écran se ferme (ex. : inventaire, le curseur va sur la quantité) ;
//   continu  : touche Entrée, l'écran reste ouvert pour l'article suivant (saisie des lignes, catalogue, préparation) ;
//   valider  : le formulaire est envoyé (recherche).
// data-scanner-etat="#id" : texte de la page à recopier sous la vidéo après chaque lecture (ex. « Câble HDMI ajouté »).
// La lecture se fait dans le navigateur (bibliothèque ZXing, servie par l'application) : aucune image ne quitte l'appareil.
(function () {
    const champs = document.querySelectorAll('input[data-scanner]');
    if (!champs.length || !navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) return;   // pas de caméra (ou page non sécurisée)
    const ar = document.documentElement.lang === 'ar';
    const T = ar
        ? { bouton: 'المسح بالكاميرا', titre: 'وجّه الكاميرا نحو الرمز الشريطي', fermer: 'إنهاء', lu: 'تمت القراءة:', refus: 'تعذر الوصول إلى الكاميرا. اسمح باستعمالها في إعدادات المتصفح.', charge: 'تشغيل الكاميرا…' }
        : { bouton: 'Scanner avec l\'appareil photo', titre: 'Visez le code-barres', fermer: 'Terminé', lu: 'Lu :', refus: 'Impossible d\'utiliser l\'appareil photo. Autorisez-le dans les réglages du navigateur.', charge: 'Ouverture de l\'appareil photo…' };

    let bibliotheque = null;
    function charger() {
        bibliotheque = bibliotheque || new Promise((ok, ko) => {
            if (window.ZXing) return ok(window.ZXing);
            const s = document.createElement('script');
            s.src = '/lib/zxing/zxing.min.js'; s.onload = () => ok(window.ZXing); s.onerror = ko;
            document.head.appendChild(s);
        });
        return bibliotheque;
    }

    // Écran de lecture (un seul pour la page).
    const ecran = document.createElement('div');
    ecran.className = 'scanner-ecran'; ecran.hidden = true;
    ecran.setAttribute('role', 'dialog'); ecran.setAttribute('aria-modal', 'true'); ecran.setAttribute('aria-label', T.titre);
    ecran.innerHTML = '<div class="scanner-cadre"><p class="scanner-titre"></p><div class="scanner-video"><video playsinline muted></video><span class="scanner-viseur" aria-hidden="true"></span></div>'
        + '<p class="scanner-etat" aria-live="polite"></p><button type="button" class="btn btn-primary scanner-fermer"></button></div>';
    document.body.appendChild(ecran);
    const video = ecran.querySelector('video'), etat = ecran.querySelector('.scanner-etat');
    ecran.querySelector('.scanner-titre').textContent = T.titre;
    ecran.querySelector('.scanner-fermer').textContent = T.fermer;

    let lecteur = null, champ = null, dernier = '', quand = 0;
    function fermer() {
        if (lecteur) { try { lecteur.reset(); } catch (e) { } lecteur = null; }
        ecran.hidden = true; document.body.classList.remove('scanner-ouvert');
        if (champ && (champ.dataset.scanner || '') !== 'entree') champ.focus();
    }
    ecran.querySelector('.scanner-fermer').addEventListener('click', fermer);
    document.addEventListener('keydown', e => { if (e.key === 'Escape' && !ecran.hidden) fermer(); });

    function lu(texte) {
        const maintenant = Date.now();
        // Même code encore devant l'objectif : il ne compte qu'une fois. Pour l'ajouter de nouveau, on sort l'article
        // du champ de la caméra (une seconde sans le voir), puis on le présente encore.
        const vuRecemment = texte === dernier && maintenant - quand < 1200;
        quand = maintenant;
        if (vuRecemment) return;
        dernier = texte;
        if (navigator.vibrate) navigator.vibrate(80);
        const mode = champ.dataset.scanner || '';
        champ.value = texte;
        champ.dispatchEvent(new Event('input', { bubbles: true }));
        if (mode === 'valider') { fermer(); champ.form && champ.form.requestSubmit(); return; }
        if (mode === 'entree' || mode === 'continu') {
            if (mode === 'entree') fermer();
            champ.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', bubbles: true, cancelable: true }));
        }
        if (mode !== 'continu') { if (mode === '') fermer(); return; }
        etat.textContent = T.lu + ' ' + texte;
        const source = champ.dataset.scannerEtat && document.querySelector(champ.dataset.scannerEtat);
        if (source) setTimeout(() => { if (source.textContent.trim()) etat.textContent = source.textContent.trim(); }, 300);
    }

    async function ouvrir(c) {
        champ = c; dernier = ''; etat.textContent = T.charge;
        ecran.hidden = false; document.body.classList.add('scanner-ouvert');
        ecran.querySelector('.scanner-fermer').focus();
        try {
            const Z = await charger();
            const formats = [Z.BarcodeFormat.EAN_13, Z.BarcodeFormat.EAN_8, Z.BarcodeFormat.UPC_A, Z.BarcodeFormat.UPC_E,
                Z.BarcodeFormat.CODE_128, Z.BarcodeFormat.CODE_39, Z.BarcodeFormat.ITF, Z.BarcodeFormat.QR_CODE];
            // Pas de TRY_HARDER : avec la vidéo, cette option empêche ZXing 0.21 de lire les EAN-13 (vérifié).
            const indices = new Map([[Z.DecodeHintType.POSSIBLE_FORMATS, formats]]);
            lecteur = new Z.BrowserMultiFormatReader(indices, 250);
            await lecteur.decodeFromConstraints({ video: { facingMode: 'environment', width: { ideal: 1280 } } }, video, (resultat) => {
                if (resultat && !ecran.hidden) lu(resultat.getText());
            });
            if (etat.textContent === T.charge) etat.textContent = '';
        } catch (e) {
            etat.textContent = T.refus;
            if (lecteur) { try { lecteur.reset(); } catch (x) { } lecteur = null; }
        }
    }

    champs.forEach(c => {
        const groupe = document.createElement('div');
        groupe.className = 'scanner-groupe';
        c.parentNode.insertBefore(groupe, c);
        groupe.appendChild(c);
        const b = document.createElement('button');
        b.type = 'button'; b.className = 'btn btn-secondary bouton-scanner';
        b.title = T.bouton; b.setAttribute('aria-label', T.bouton);
        b.innerHTML = '<i class="fa-solid fa-camera" aria-hidden="true"></i>';
        b.addEventListener('click', () => ouvrir(c));
        groupe.appendChild(b);
    });
})();
