using System.Runtime.CompilerServices;

namespace GestionCommerciale.Tests;

/// <summary>Réglages communs à tout le projet de tests, appliqués avant le premier test.</summary>
internal static class InitialisationTests
{
    /// <summary>Chaque application de test surveille ses fichiers (vues, réglages). Sur une machine où le nombre de
    /// surveillances système est limité (128 dans certains conteneurs), la suite complète finissait par échouer
    /// au hasard : on passe à une surveillance par interrogation, sans limite.</summary>
    [ModuleInitializer]
    internal static void Initialiser() => Environment.SetEnvironmentVariable("DOTNET_USE_POLLING_FILE_WATCHER", "1");
}
