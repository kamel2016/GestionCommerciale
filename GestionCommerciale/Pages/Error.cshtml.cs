using System.Diagnostics;
using GestionCommerciale.Helpers;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Pages
{
    /// <summary>
    /// Page d'erreur de production (S23 : en français, sans détails techniques). Les deux cas connus où l'opération est
    /// simplement à refaire reçoivent un message précis : opération simultanée (interblocage PostgreSQL) et fiche modifiée
    /// par quelqu'un d'autre. Dans les deux cas la transaction est annulée : rien n'a été enregistré.
    /// </summary>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    [IgnoreAntiforgeryToken] // NOSONAR S65 : page d'erreur sans action ; elle est rejouée après un envoi en échec, qui ne doit pas être refusé une 2e fois
    public class ErrorModel : PageModel
    {
        public string? RequestId { get; set; }
        public string Titre { get; set; } = "Une erreur est survenue";
        public string Message { get; set; } = "L'opération n'a pas pu aboutir. Si le problème persiste, prévenez l'administrateur en lui donnant la référence ci-dessous.";
        public bool AReessayer { get; set; }
        /// <summary>S24 : page inexistante (404) : simple information, pas une erreur.</summary>
        public bool Introuvable { get; set; }
        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);

        public void OnGet(int? code = null) => Preparer(code);
        public void OnPost(int? code = null) => Preparer(code);   // l'erreur d'un formulaire revient ici en POST

        private void Preparer(int? code)
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            // S24 : codes HTTP renvoyés ici par UseStatusCodePagesWithReExecute (pas d'exception dans ce cas).
            if (code is 404 or 410)
            {
                Introuvable = true;
                Titre = "Page introuvable";
                Message = "Cette page n'existe pas ou plus, ou le document demandé a été supprimé. Utilisez le menu pour continuer.";
                RequestId = null;
                return;
            }
            if (code is 400)
            {
                Titre = "Demande invalide";
                Message = "La demande n'a pas pu être traitée (formulaire expiré ou incomplet). Rechargez la page et recommencez.";
                AReessayer = true;
                return;
            }
            var erreur = HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error;
            if (ErreursSql.EstInterblocage(erreur))
            {
                Titre = "Opération simultanée";
                Message = ErreursSql.MessageInterblocage;
                AReessayer = true;
            }
            else if (Trouver<DbUpdateConcurrencyException>(erreur))
            {
                Titre = "Fiche modifiée entre-temps";
                Message = "Quelqu'un d'autre a modifié ce document pendant que vous travailliez dessus. Rien n'a été enregistré : rechargez la page et recommencez.";
                AReessayer = true;
            }
        }

        private static bool Trouver<T>(Exception? e) where T : Exception
        {
            for (; e != null; e = e.InnerException) if (e is T) return true;
            return false;
        }
    }
}
