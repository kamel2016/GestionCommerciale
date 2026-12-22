// S24 : la validation du navigateur lit les nombres comme le serveur (Infrastructure/CultureFrancaise.cs) :
// « 1 234,567 », « 1234.567 », « 1.234,5 » acceptés ; « 1.234.567 » refusé. Sans cela, jQuery Validate refusait
// « 19,00 » (affiché en français) et bloquait l'enregistrement du formulaire.
(function ($) {
    if (!$ || !$.validator) return;

    function lire(valeur) {
        if (valeur === null || valeur === undefined) return NaN;
        var s = String(valeur).replace(/[\s\u00A0\u202F]/g, '');
        if (s === '') return NaN;
        var virgule = s.lastIndexOf(','), point = s.lastIndexOf('.');
        if (virgule >= 0 && point >= 0) {
            var deci = virgule > point ? ',' : '.', milliers = deci === ',' ? '.' : ',';
            if (s.split(deci).length > 2) return NaN;
            s = s.split(milliers).join('').replace(deci, '.');
        } else if (virgule >= 0) {
            if (s.split(',').length > 2) return NaN;
            s = s.replace(',', '.');
        } else if (s.split('.').length > 2) {
            return NaN;
        }
        return /^[-+]?(\d+\.?\d*|\.\d+)$/.test(s) ? parseFloat(s) : NaN;
    }

    window.lireNombreFr = lire;
    $.validator.methods.number = function (v, el) { return this.optional(el) || !isNaN(lire(v)); };
    $.validator.methods.range = function (v, el, p) { var n = lire(v); return this.optional(el) || (n >= p[0] && n <= p[1]); };
    $.validator.methods.min = function (v, el, p) { return this.optional(el) || lire(v) >= p; };
    $.validator.methods.max = function (v, el, p) { return this.optional(el) || lire(v) <= p; };
})(window.jQuery);
