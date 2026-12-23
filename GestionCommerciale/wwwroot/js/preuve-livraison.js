// S45 : preuve de livraison, sur le téléphone du livreur. Pour chaque formulaire [data-preuve] :
//  - zone de signature au doigt (ou à la souris) → champ caché « signature » (PNG), seulement si quelque chose est tracé ;
//  - photo de l'appareil, réduite à 1280 px en JPEG avant l'envoi → champ caché « photo » (quelques centaines de Ko) ;
//  - position du téléphone, si le livreur l'autorise → champs cachés lat / lng / precision.
// Les messages d'obligation (data-msg-*) ne s'affichent que si la société exige la signature ou la photo (data-exige-*).
(function () {
    const formulaires = document.querySelectorAll('form[data-preuve]');
    if (!formulaires.length) return;

    function cache(form, nom, valeur) {
        let i = form.querySelector(`input[type=hidden][name="${nom}"]`);
        if (!i) { i = document.createElement('input'); i.type = 'hidden'; i.name = nom; form.appendChild(i); }
        i.value = valeur;
    }

    // Position : demandée une fois, au premier contact avec un formulaire, gardée pour les suivants.
    let position = null, demandee = false;
    function demanderPosition() {
        if (demandee || !navigator.geolocation) return;
        demandee = true;
        navigator.geolocation.getCurrentPosition(p => position = p.coords, () => { }, { enableHighAccuracy: true, timeout: 8000, maximumAge: 120000 });
    }

    function preparerSignature(canvas) {
        const ctx = canvas.getContext('2d');
        let trace = false, dessine = false, dernier = null;
        function dimensionner() {
            const r = canvas.getBoundingClientRect(), d = window.devicePixelRatio || 1;
            if (!r.width) return;
            const image = trace ? canvas.toDataURL() : null;
            canvas.width = Math.round(r.width * d); canvas.height = Math.round(r.height * d);
            ctx.setTransform(d, 0, 0, d, 0, 0);
            ctx.lineWidth = 2.2; ctx.lineCap = 'round'; ctx.lineJoin = 'round'; ctx.strokeStyle = '#13213a';
            if (image) { const img = new Image(); img.onload = () => ctx.drawImage(img, 0, 0, r.width, r.height); img.src = image; }
        }
        const point = e => { const r = canvas.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; };
        canvas.addEventListener('pointerdown', e => { e.preventDefault(); canvas.setPointerCapture(e.pointerId); dessine = true; dernier = point(e); demanderPosition(); });
        canvas.addEventListener('pointermove', e => {
            if (!dessine) return;
            const p = point(e);
            ctx.beginPath(); ctx.moveTo(dernier.x, dernier.y); ctx.lineTo(p.x, p.y); ctx.stroke();
            dernier = p; trace = true; canvas.classList.add('signee');
        });
        const fin = () => { dessine = false; };
        canvas.addEventListener('pointerup', fin); canvas.addEventListener('pointercancel', fin);
        new ResizeObserver(dimensionner).observe(canvas);
        return {
            vide: () => !trace,
            effacer: () => { ctx.clearRect(0, 0, canvas.width, canvas.height); trace = false; canvas.classList.remove('signee'); },
            png: () => canvas.toDataURL('image/png')
        };
    }

    function reduire(fichier) {
        return new Promise((ok, ko) => {
            const url = URL.createObjectURL(fichier), img = new Image();
            img.onload = () => {
                const max = 1280, k = Math.min(1, max / Math.max(img.naturalWidth, img.naturalHeight));
                const c = document.createElement('canvas');
                c.width = Math.round(img.naturalWidth * k); c.height = Math.round(img.naturalHeight * k);
                c.getContext('2d').drawImage(img, 0, 0, c.width, c.height);
                URL.revokeObjectURL(url);
                ok(c.toDataURL('image/jpeg', 0.8));
            };
            img.onerror = () => { URL.revokeObjectURL(url); ko(); };
            img.src = url;
        });
    }

    formulaires.forEach(form => {
        const canvas = form.querySelector('[data-signature]');
        const signature = canvas ? preparerSignature(canvas) : null;
        form.querySelector('[data-effacer]')?.addEventListener('click', () => signature?.effacer());
        form.addEventListener('focusin', demanderPosition);

        let photo = null;
        const champPhoto = form.querySelector('[data-photo]'), apercu = form.querySelector('[data-apercu]');
        champPhoto?.addEventListener('change', async () => {
            demanderPosition();
            const f = champPhoto.files && champPhoto.files[0];
            if (!f) return;
            try { photo = await reduire(f); apercu.src = photo; apercu.hidden = false; }
            catch { photo = null; apercu.hidden = true; alert(form.dataset.msgIllisible); }
        });

        form.addEventListener('submit', e => {
            const exigeSignature = form.dataset.exigeSignature === 'true', exigePhoto = form.dataset.exigePhoto === 'true';
            if (signature && exigeSignature && signature.vide()) { e.preventDefault(); alert(form.dataset.msgSignature); return; }
            if (champPhoto && exigePhoto && !photo) { e.preventDefault(); alert(form.dataset.msgPhoto); return; }
            if (signature && !signature.vide()) cache(form, 'signature', signature.png());
            if (photo) cache(form, 'photo', photo);
            if (position) { cache(form, 'lat', position.latitude); cache(form, 'lng', position.longitude); cache(form, 'precision', position.accuracy); }
        });
    });
})();
