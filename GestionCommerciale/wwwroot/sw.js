/*
 * S68 : inscrit sur tout le site (application installable). Hors des pages terrain, une page sans réseau affiche un
 * message clair au lieu de l'erreur du navigateur ; rien d'autre n'est gardé (données toujours à jour).
 * S49 : service worker des pages du commercial (« terrain »). Il garde sur le téléphone les pages /Terrain déjà ouvertes
 * (liste des clients, fiche et catalogue) et les feuilles de style et scripts, pour les rouvrir sans réseau. Les autres pages
 * passent par le réseau comme avant. Les commandes prises sans réseau ne passent pas par ici : hors-ligne.js les garde et
 * les envoie au retour du réseau. Le cache est vidé à la déconnexion (message « vider »).
 */
const VERSION = 'gc-terrain-v3';   // S65 : vérification de l'origine des messages ; S68 : icônes, page sans réseau

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', e => e.waitUntil((async () => {
    for (const nom of await caches.keys()) if (nom !== VERSION) await caches.delete(nom);
    await self.clients.claim();
})()));

self.addEventListener('message', e => {
    // S65 : seul un onglet de l'application elle-même peut demander de vider le cache.
    if (e.origin && e.origin !== self.location.origin) return;
    if (e.source && e.source.url && new URL(e.source.url).origin !== self.location.origin) return;
    if (e.data === 'vider') e.waitUntil(caches.delete(VERSION));
});

function pageSansReseau(texte) {
    return new Response('<!doctype html><html lang="fr"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Hors ligne</title>' +
        '<body style="font:16px system-ui;padding:2rem;color:#14213d"><p>' + texte + '<br>لا توجد شبكة.</p>' +
        '<p><a href="" style="color:#1d4e89">Réessayer</a></p></body></html>',
        { headers: { 'Content-Type': 'text/html; charset=utf-8' } });
}

function estStatique(url) {
    return /^\/(css|js|lib|webfonts|icones)\//.test(url.pathname) || url.pathname === '/favicon.ico' || url.pathname === '/manifest.webmanifest';
}

self.addEventListener('fetch', e => {
    const req = e.request;
    if (req.method !== 'GET') return;
    const url = new URL(req.url);
    if (url.origin !== self.location.origin) return;

    if (req.mode === 'navigate' && /^\/terrain(\/|$)/i.test(url.pathname)) {
        // Réseau d'abord (données à jour), page gardée sinon.
        e.respondWith((async () => {
            const cache = await caches.open(VERSION);
            try {
                const rep = await fetch(req);
                if (rep.ok && !rep.redirected) cache.put(req, rep.clone()).catch(() => { });
                return rep;
            } catch {
                const garde = await cache.match(req, { ignoreSearch: false }) || await cache.match(url.pathname, { ignoreSearch: true });
                return garde || pageSansReseau('Pas de réseau et cette page n\'a pas encore été ouverte sur ce téléphone.');
            }
        })());
        return;
    }

    if (req.mode === 'navigate') {
        // S68 : autres pages, toujours le réseau ; sans réseau, un message clair.
        e.respondWith(fetch(req).catch(() => pageSansReseau('Pas de réseau. Vérifiez la connexion puis réessayez. Les pages « Mes clients » déjà ouvertes restent disponibles.')));
        return;
    }

    if (estStatique(url)) {
        // Copie gardée tout de suite, mise à jour en arrière-plan.
        e.respondWith((async () => {
            const cache = await caches.open(VERSION);
            const garde = await cache.match(req);
            const reseau = fetch(req).then(rep => { if (rep.ok) cache.put(req, rep.clone()).catch(() => { }); return rep; }).catch(() => null);
            return garde || await reseau || Response.error();
        })());
    }
});
