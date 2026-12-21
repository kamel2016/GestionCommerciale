// Services/NumerotationService.cs
using Microsoft.EntityFrameworkCore;
using GestionCommerciale.Data;
using GestionCommerciale.Services.Interface;

namespace GestionCommerciale.Services
{
    public class NumerotationService : INumerotationService
    {
        private readonly ApplicationDbContext _context;

        public NumerotationService(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Doit être appelé DANS la transaction de l'appelant :
        /// si l'enregistrement échoue, le numéro est annulé (pas de trou).
        /// </summary>
        public async Task<string> ProchainNumeroAsync(string typeDocument, DateTime date)
        {
            int exercice = date.Year;

            // PostgreSQL : crée le compteur de l'exercice ou l'incrémente, en une seule instruction. La ligne du compteur reste verrouillée
            // jusqu'à la fin de la transaction de l'appelant : une demande simultanée attend, puis obtient le numéro suivant.
            // Prouvé par PostgresVerrousTests (T1).
            var numeros = await _context.Database.SqlQuery<int>($@"
            INSERT INTO ""SequencesDocument"" (""TypeDocument"", ""Exercice"", ""DernierNumero"")
            VALUES ({typeDocument}, {exercice}, 1)
            ON CONFLICT (""TypeDocument"", ""Exercice"")
                DO UPDATE SET ""DernierNumero"" = ""SequencesDocument"".""DernierNumero"" + 1
            RETURNING ""DernierNumero"" AS ""Value""").ToListAsync();

            return $"{typeDocument}-{exercice}-{numeros.Single():D5}";
        }

        //public async Task<string> ProchainNumeroBonLivraisonAsync()
        //{
        //    var prefixe = $"BL-{DateTime.Now.Year}-";

        //    var dernier = await _context.BonsLivraison
        //        .Where(b => b.Numero.StartsWith(prefixe))
        //        .OrderByDescending(b => b.Numero)
        //        .Select(b => b.Numero)
        //        .FirstOrDefaultAsync();

        //    var n = 1;
        //    if (dernier != null && int.TryParse(dernier.Substring(prefixe.Length), out var val))
        //        n = val + 1;

        //    return $"{prefixe}{n:D5}";
        //}
    }
}