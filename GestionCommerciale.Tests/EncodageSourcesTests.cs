using System.Text;

namespace GestionCommerciale.Tests;

/// <summary>
/// S18 : tous les fichiers sources de l'application doivent être en UTF-8.
/// Un fichier en Windows-1252 se compile sans erreur, mais sous Linux (intégration continue, hébergeur) ses accents
/// deviennent « � » dans les messages affichés à l'utilisateur. Ce test refuse tout fichier qui n'est pas de l'UTF-8 valide.
/// </summary>
public class EncodageSourcesTests
{
    private static readonly string[] Extensions = { ".cs", ".cshtml", ".js", ".css", ".json", ".md", ".sql", ".sh", ".yml" };

    private static string RacineDuDepot()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier != null && !File.Exists(Path.Combine(dossier.FullName, "GestionCommerciale.sln")))
            dossier = dossier.Parent;
        return dossier?.FullName ?? throw new InvalidOperationException("Racine du dépôt introuvable (GestionCommerciale.sln).");
    }

    [Fact]
    public void Tous_les_fichiers_sources_sont_en_UTF8()
    {
        var racine = RacineDuDepot();
        var strict = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        var exclus = new[] { "bin", "obj", ".git", "node_modules", "TestResults" };

        var fautifs = Directory.EnumerateFiles(racine, "*", SearchOption.AllDirectories)
            .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !Path.GetRelativePath(racine, f).Split(Path.DirectorySeparatorChar).Any(exclus.Contains))
            .Where(f => { try { strict.GetString(File.ReadAllBytes(f)); return false; } catch (DecoderFallbackException) { return true; } })
            .Select(f => Path.GetRelativePath(racine, f))
            .OrderBy(f => f)
            .ToList();

        Assert.True(fautifs.Count == 0, "Fichiers qui ne sont pas en UTF-8 :\n" + string.Join("\n", fautifs));
    }
}
