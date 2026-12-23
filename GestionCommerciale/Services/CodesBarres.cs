using System.Text;
using GestionCommerciale.Data;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>Article trouvé par un code scanné, et quantité qu'ajoute ce code (1 pièce, ou un carton entier).</summary>
    public sealed record ArticleScanne(int Id, string Reference, string Libelle, int Quantite, bool Carton);

    /// <summary>
    /// S44 : codes-barres. Une douchette ou la caméra « tapent » le code ; l'application le reconnaît (pièce ou carton).
    /// Pour un article sans code, l'application en crée un : EAN-13 commençant par 20, préfixe réservé à l'usage interne
    /// (jamais attribué à un fabricant), donc sans risque de collision avec un vrai produit.
    /// </summary>
    public static class CodesBarres
    {
        public const string PrefixeInterne = "20";

        public static string? Nettoyer(string? code)
        {
            var c = code?.Trim();
            return string.IsNullOrEmpty(c) ? null : c;
        }

        /// <summary>Chiffre de contrôle EAN-13 de 12 chiffres.</summary>
        public static int Cle(string douzeChiffres)
        {
            if (douzeChiffres.Length != 12 || !douzeChiffres.All(char.IsAsciiDigit)) throw new ArgumentException("12 chiffres attendus.", nameof(douzeChiffres));
            var somme = 0;
            for (var i = 0; i < 12; i++) somme += (douzeChiffres[i] - '0') * (i % 2 == 0 ? 1 : 3);
            return (10 - somme % 10) % 10;
        }

        public static bool EstEan13(string? code) =>
            code is { Length: 13 } && code.All(char.IsAsciiDigit) && Cle(code[..12]) == code[12] - '0';

        /// <summary>Code interne d'un article : 20 + numéro de l'article sur 10 chiffres + clé.</summary>
        public static string CodeInterne(int articleId)
        {
            var douze = PrefixeInterne + articleId.ToString("D10");
            return douze + Cle(douze);
        }

        /// <summary>
        /// Les écritures d'un même code : un code UPC-A (12 chiffres, produits américains) est lu en EAN-13 avec un 0 devant
        /// par certains lecteurs, et inversement.
        /// </summary>
        public static string[] Variantes(string code)
        {
            var c = code.Trim();
            if (c.Length == 12 && c.All(char.IsAsciiDigit)) return new[] { c, "0" + c };
            if (c.Length == 13 && c[0] == '0' && c.All(char.IsAsciiDigit)) return new[] { c, c[1..] };
            return new[] { c };
        }

        /// <summary>Article d'un code scanné (pièce d'abord, puis carton), parmi les articles actifs.</summary>
        public static async Task<ArticleScanne?> TrouverAsync(ApplicationDbContext db, string? code)
        {
            var c = Nettoyer(code);
            if (c == null || c.Length > 50) return null;
            var v = Variantes(c);
            var piece = await db.Articles.AsNoTracking().Where(a => a.EstActif && a.CodeBarre != null && v.Contains(a.CodeBarre))
                .Select(a => new ArticleScanne(a.ID, a.Reference, a.Libelle, 1, false)).FirstOrDefaultAsync();
            if (piece != null) return piece;
            return await db.Articles.AsNoTracking().Where(a => a.EstActif && a.CodeBarreCarton != null && v.Contains(a.CodeBarreCarton) && a.PiecesParCarton != null)
                .Select(a => new ArticleScanne(a.ID, a.Reference, a.Libelle, a.PiecesParCarton!.Value, true)).FirstOrDefaultAsync();
        }

        // ---------- Dessin EAN-13 ----------
        private static readonly string[] L = { "0001101", "0011001", "0010011", "0111101", "0100011", "0110001", "0101111", "0111011", "0110111", "0001011" };
        private static readonly string[] G = { "0100111", "0110011", "0011011", "0100001", "0011101", "0111001", "0000101", "0010001", "0001001", "0010111" };
        private static readonly string[] R = { "1110010", "1100110", "1101100", "1000010", "1011100", "1001110", "1010000", "1000100", "1001000", "1110100" };
        private static readonly string[] Parite = { "LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG", "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL" };

        /// <summary>Les 95 modules d'un EAN-13 (1 = barre noire).</summary>
        public static string Modules(string ean13)
        {
            if (!EstEan13(ean13)) throw new ArgumentException("Code EAN-13 invalide.", nameof(ean13));
            var d = ean13.Select(ch => ch - '0').ToArray();
            var s = new StringBuilder("101");
            for (var i = 1; i <= 6; i++) s.Append(Parite[d[0]][i - 1] == 'L' ? L[d[i]] : G[d[i]]);
            s.Append("01010");
            for (var i = 7; i <= 12; i++) s.Append(R[d[i]]);
            s.Append("101");
            return s.ToString();
        }

        /// <summary>Image SVG d'un EAN-13 (barres et chiffres), avec les marges blanches exigées par les lecteurs.</summary>
        public static string Svg(string ean13)
        {
            var m = Modules(ean13);
            const int marge = 11, hauteur = 50, hauteurLongue = 56;
            var largeur = m.Length + 2 * marge;
            var s = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {largeur} 66\" width=\"{largeur}\" height=\"66\" shape-rendering=\"crispEdges\">");
            s.Append($"<rect width=\"{largeur}\" height=\"66\" fill=\"#fff\"/>");
            for (var i = 0; i < m.Length; i++)
            {
                if (m[i] != '1') continue;
                var garde = i < 3 || (i >= 45 && i < 50) || i >= 92;
                s.Append($"<rect x=\"{marge + i}\" y=\"2\" width=\"1\" height=\"{(garde ? hauteurLongue : hauteur)}\" fill=\"#000\"/>");
            }
            void Texte(double x, string t, string ancre) =>
                s.Append($"<text x=\"{x.ToString(System.Globalization.CultureInfo.InvariantCulture)}\" y=\"64\" font-family=\"Arial, Helvetica, sans-serif\" font-size=\"9\" text-anchor=\"{ancre}\" fill=\"#000\">{t}</text>");
            Texte(marge - 2, ean13[..1], "end");
            Texte(marge + 3 + 21, ean13.Substring(1, 6), "middle");
            Texte(marge + 50 + 21, ean13.Substring(7, 6), "middle");
            s.Append("</svg>");
            return s.ToString();
        }
    }
}
