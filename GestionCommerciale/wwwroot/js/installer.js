/*
 * S68 : application installable. Le service worker est inscrit sur tout le site (pages hors ligne du commercial,
 * page « Pas de réseau » ailleurs). Le bouton « Installer l'application » n'apparaît que si le navigateur le propose
 * (Chrome, Edge, Samsung Internet sur Android et ordinateur). Sur iPhone : Partager → « Sur l'écran d'accueil ».
 */
(function () {
    if ('serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(() => { });
    let proposition = null;
    const boutons = () => document.querySelectorAll('[data-installer]');
    window.addEventListener('beforeinstallprompt', e => {
        e.preventDefault();          // pas de bandeau automatique : l'utilisateur choisit quand installer
        proposition = e;
        boutons().forEach(b => { b.hidden = false; });
    });
    window.addEventListener('appinstalled', () => {
        proposition = null;
        boutons().forEach(b => { b.hidden = true; });
    });
    document.addEventListener('click', async e => {
        const b = e.target.closest && e.target.closest('[data-installer]');
        if (!b || !proposition) return;
        const p = proposition;
        proposition = null;
        await p.prompt();
        await p.userChoice.catch(() => null);
        boutons().forEach(x => { x.hidden = true; });
    });
})();
