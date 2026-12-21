using GestionCommerciale.Data;
using GestionCommerciale.Services.Interface;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Tests;

/// <summary>
/// Remplaçant de NumerotationService pour les tests SQLite (le vrai service utilise un MERGE réservé à SQL Server). Incrémente une VRAIE
/// ligne de SequencesDocument par SQL direct (sans SaveChanges, donc sans déclencher l'intercepteur de test), dans la transaction
/// courante : si la transaction est annulée, le compteur l'est aussi. Les appels sont enregistrés. Le vrai service est prouvé sur SQL Server.
/// </summary>
internal sealed class NumerotationSqlite : INumerotationService
{
    private readonly ApplicationDbContext _db;
    public List<(string Type, DateTime Date)> Appels { get; } = new();

    public NumerotationSqlite(ApplicationDbContext db) => _db = db;

    public async Task<string> ProchainNumeroAsync(string typeDocument, DateTime date)
    {
        Appels.Add((typeDocument, date));
        var exercice = date.Year;
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO SequencesDocument (TypeDocument, Exercice, DernierNumero) VALUES ({typeDocument}, {exercice}, 1) ON CONFLICT (TypeDocument, Exercice) DO UPDATE SET DernierNumero = DernierNumero + 1");
        var n = await _db.Database.SqlQuery<int>($"SELECT DernierNumero AS Value FROM SequencesDocument WHERE TypeDocument = {typeDocument} AND Exercice = {exercice}").SingleAsync();
        return $"{typeDocument}-{exercice}-{n:D5}";
    }
}
