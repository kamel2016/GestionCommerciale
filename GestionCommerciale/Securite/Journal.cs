using System.Globalization;
using GestionCommerciale.Data;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace GestionCommerciale.Securite
{
    /// <summary>Écriture directe dans le journal (connexions, comptes) : ce qui n'est pas un changement de document.</summary>
    public class Journal
    {
        private readonly ApplicationDbContext _db;
        private readonly IHttpContextAccessor _http;

        public Journal(ApplicationDbContext db, IHttpContextAccessor http)
        {
            _db = db;
            _http = http;
        }

        public async Task NoterAsync(string action, string detail, string? utilisateur = null)
        {
            _db.Journal.Add(Ligne(_http.HttpContext, action, detail, utilisateur));
            await _db.SaveChangesAsync();
        }

        internal static JournalAction Ligne(HttpContext? http, string action, string detail, string? utilisateur = null)
        {
            var nom = utilisateur ?? http?.User.Identity?.Name ?? "(système)";
            return new JournalAction
            {
                Action = action,
                Detail = Couper(detail, 1000),
                Utilisateur = Couper(nom, 256),
                AdresseIp = http?.Connection.RemoteIpAddress?.ToString()
            };
        }

        private static string Couper(string s, int max) => s.Length <= max ? s : s[..max];
    }

    /// <summary>
    /// Ajoute au journal, dans le même enregistrement, les validations, annulations, règlements et changements de paramètres : quelle que soit la
    /// page ou le service, et sans trace si l'enregistrement échoue. Refuse aussi toute modification du journal.
    /// </summary>
    public class InterceptionJournal : SaveChangesInterceptor
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private readonly IHttpContextAccessor _http;

        public InterceptionJournal(IHttpContextAccessor http) => _http = http;

        public override InterceptionResult<int> SavingChanges(DbContextEventData data, InterceptionResult<int> result)
        {
            Noter(data.Context);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data, InterceptionResult<int> result, CancellationToken ct = default)
        {
            Noter(data.Context);
            return ValueTask.FromResult(result);
        }

        public override void SaveChangesFailed(DbContextErrorEventData data) => Oublier(data.Context);

        public override Task SaveChangesFailedAsync(DbContextErrorEventData data, CancellationToken ct = default)
        {
            Oublier(data.Context);
            return Task.CompletedTask;
        }

        // Un conflit de version (deux utilisateurs à la fois) et une requête annulée ne passent pas par SaveChangesFailed.
        public override InterceptionResult ThrowingConcurrencyException(ConcurrencyExceptionEventData data, InterceptionResult result)
        {
            Oublier(data.Context);
            return result;
        }

        public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(ConcurrencyExceptionEventData data, InterceptionResult result, CancellationToken ct = default)
        {
            Oublier(data.Context);
            return ValueTask.FromResult(result);
        }

        public override void SaveChangesCanceled(DbContextEventData data) => Oublier(data.Context);

        public override Task SaveChangesCanceledAsync(DbContextEventData data, CancellationToken ct = default)
        {
            Oublier(data.Context);
            return Task.CompletedTask;
        }

        private static void Oublier(DbContext? db)
        {
            if (db == null) return;
            foreach (var e in db.ChangeTracker.Entries<JournalAction>().Where(e => e.State == EntityState.Added).ToList())
                e.State = EntityState.Detached;
        }

        private void Noter(DbContext? db)
        {
            if (db == null) return;
            db.ChangeTracker.DetectChanges();
            var lignes = new List<(string Action, string Detail)>();

            foreach (var e in db.ChangeTracker.Entries().ToList())
            {
                switch (e.Entity)
                {
                    case JournalAction when e.State is EntityState.Modified or EntityState.Deleted:
                        throw new InvalidOperationException("Le journal ne se modifie pas.");
                    case Facture or Avoir or BonLivraison or BonReception:
                        NoterStatut(e, lignes);
                        break;
                    case Reglement r:
                        NoterReglement(db, e, r, lignes);
                        break;
                    case ParametresSociete when e.State == EntityState.Modified:
                        var changes = e.Properties.Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue))
                            .Select(p => $"{p.Metadata.Name} : {Texte(p.OriginalValue)} → {Texte(p.CurrentValue)}").ToList();
                        if (changes.Count > 0) lignes.Add(("Paramètres modifiés", string.Join(" ; ", changes)));
                        break;
                }
            }

            foreach (var (action, detail) in lignes)
                db.Set<JournalAction>().Add(Journal.Ligne(_http.HttpContext, action, detail));
        }

        private static void NoterStatut(EntityEntry e, List<(string, string)> lignes)
        {
            var statut = e.Properties.FirstOrDefault(p => p.Metadata.Name == "Statut");
            if (e.State != EntityState.Modified || statut == null || Equals(statut.OriginalValue, statut.CurrentValue)) return;

            var nouveau = statut.CurrentValue?.ToString() ?? "";
            var (nom, fin) = e.Entity switch { Facture => ("Facture", "e"), Avoir => ("Avoir", ""), BonLivraison => ("Bon de livraison", ""), _ => ("Bon de réception", "") };
            var verbe = nouveau.StartsWith("Valid") ? "validé" + fin : nouveau.StartsWith("Annul") ? "annulé" + fin : "→ " + nouveau;
            var numero = e.Properties.FirstOrDefault(p => p.Metadata.Name is "Numero" or "NumeroBon")?.CurrentValue as string;
            var total = e.Properties.FirstOrDefault(p => p.Metadata.Name == "TotalTtc")?.CurrentValue;
            var detail = string.IsNullOrEmpty(numero) ? $"brouillon n° {e.Property("Id".Equals(Cle(e)) ? "Id" : Cle(e)).CurrentValue}" : numero;
            if (total is decimal t) detail += $" — {t.ToString("N3", Fr)} DT";
            lignes.Add(($"{nom} {verbe}", detail));
        }

        private static string Cle(EntityEntry e) => e.Metadata.FindPrimaryKey()!.Properties[0].Name;

        private static void NoterReglement(DbContext db, EntityEntry e, Reglement r, List<(string, string)> lignes)
        {
            var facture = db.Set<Facture>().Local.FirstOrDefault(f => f.Id == r.FactureId)?.Numero;
            var detail = $"facture {(string.IsNullOrEmpty(facture) ? "n° " + r.FactureId : facture)} — {r.Montant.ToString("N3", Fr)} DT ({r.Mode.Libelle()})";  // S24 : « Chèque », plus « Cheque »
            if (r.MontantRetenueSource > 0) detail += $", retenue {r.MontantRetenueSource.ToString("N3", Fr)} DT";

            if (e.State == EntityState.Added)
                lignes.Add(("Règlement enregistré", detail + (r.DepassementEspecesConfirme ? ", dépassement du seuil espèces confirmé" : "")));
            else if (e.State == EntityState.Modified && r.Annule && e.Property(nameof(Reglement.Annule)).OriginalValue is false)
                lignes.Add((r.Impaye ? "Règlement impayé" : "Règlement annulé", $"{detail}. Motif : {r.MotifAnnulation}"));
        }

        private static string Texte(object? v) => v switch { null or "" => "(vide)", IFormattable f => f.ToString(null, Fr), _ => v.ToString()! };
    }
}
