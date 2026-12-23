using GestionCommerciale.Data;
using GestionCommerciale.Models;
using GestionCommerciale.Services.Interface;
using QuestPDF.Fluent;

namespace GestionCommerciale.Services
{
    /// <summary>PDF d'une facture ou d'un avoir. Recalculé à chaque impression à partir des données figées (archivage : lot séparé).</summary>
    public class FacturePdfService : IFacturePdfService
    {
        private readonly DocumentImprimableFactory _documents;
        private readonly IWebHostEnvironment? _env;

        public FacturePdfService(ApplicationDbContext db, IWebHostEnvironment? env = null)
        {
            _documents = new DocumentImprimableFactory(db);
            _env = env;
        }

        public async Task<byte[]> GenererAsync(int factureId) => Generer(await _documents.FactureAsync(factureId));

        public async Task<byte[]> GenererAvoirAsync(int avoirId) => Generer(await _documents.AvoirAsync(avoirId));

        public async Task<byte[]> GenererDevisAsync(int devisId) => Generer(await _documents.DevisAsync(devisId));

        private byte[] Generer(DocumentImprimable d) => DocumentPdf.Composer(d, LireLogo(d.Societe)).GeneratePdf();

        /// <summary>Logo gardé en base (S19) ; à défaut, ancien fichier sous wwwroot. Un fichier absent est simplement ignoré.</summary>
        private byte[]? LireLogo(ParametresSociete societe)
        {
            if (societe.LogoContenu is { Length: > 0 }) return societe.LogoContenu;
            var chemin = societe.LogoPath;
            if (_env?.WebRootPath == null || string.IsNullOrWhiteSpace(chemin)) return null;
            var physique = Path.Combine(_env.WebRootPath, chemin.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(physique) ? File.ReadAllBytes(physique) : null;
        }
    }
}
