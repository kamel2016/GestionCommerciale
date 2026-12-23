// S34 : tarif du client (grille, prix dégressifs, remise) pour préremplir les lignes. Le serveur recalcule toujours.
window.Tarifs = (function () {
    const cache = new Map();
    function url() {
        const el = document.querySelector('[data-tarif-url]');
        return el ? el.dataset.tarifUrl : null;
    }
    function charger(clientId) {
        const base = url();
        if (!base) return Promise.resolve(null);
        const cle = clientId ? String(clientId) : '';
        if (!cache.has(cle)) {
            cache.set(cle, fetch(base + (cle ? '/' + encodeURIComponent(cle) : ''), { headers: { Accept: 'application/json' }, credentials: 'same-origin' })
                .then(r => r.ok ? r.json() : null).catch(() => null));
        }
        return cache.get(cle);
    }
    // Même règle que Services/TarifService.Prix : prix de grille (ou de vente), puis palier dégressif s'il est plus bas.
    function prix(t, articleId, qte) {
        const a = t && t.articles && t.articles[String(articleId)];
        if (!a) return null;
        let p = a.p, o = a.o, meilleur = null;
        (a.paliers || []).forEach(([q, pp]) => { if (q <= qte && (!meilleur || q > meilleur[0])) meilleur = [q, pp]; });
        if (meilleur && meilleur[1] < p) { p = meilleur[1]; o = 'Prix dégressif dès ' + meilleur[0] + ' pièces'; }
        return { prix: p, origine: o };
    }
    return { charger, prix };
})();
