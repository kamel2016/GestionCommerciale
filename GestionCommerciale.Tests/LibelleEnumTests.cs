using System.ComponentModel.DataAnnotations;
using System.Reflection;
using GestionCommerciale.Enums;
using GestionCommerciale.Helpers;
using GestionCommerciale.Models.Enums;

namespace GestionCommerciale.Tests;

public class LibelleEnumTests
{
    public static TheoryData<Type> EnumerationsAffichees => new()
    {
        typeof(StatutCommande), typeof(StatutBonLivraison), typeof(StatutBonReception), typeof(StatutFacture),
        typeof(StatutAvoir), typeof(ModeReglement), typeof(StatutPaiement), typeof(TypeMouvementStock), typeof(ModeFacturation),
    };

    [Theory]
    [MemberData(nameof(EnumerationsAffichees))]
    public void S24_chaque_valeur_affichee_a_un_libelle_francais(Type enumeration)
    {
        // Constaté au parcours final : « Confirmee », « EnPreparation », « AjustementPositif »… s'affichaient tels quels.
        var sans = enumeration.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.GetCustomAttribute<DisplayAttribute>() == null).Select(f => f.Name).ToList();
        Assert.True(sans.Count == 0, $"{enumeration.Name} : {string.Join(", ", sans)}");
    }

    [Fact]
    public void S24_libelles_attendus()
    {
        Assert.Equal("Confirmée", StatutCommande.Confirmee.Libelle());
        Assert.Equal("En préparation", StatutCommande.EnPreparation.Libelle());
        Assert.Equal("Validé", StatutBonLivraison.Valide.Libelle());
        Assert.Equal("Chèque", ModeReglement.Cheque.Libelle());
        Assert.Equal("Ajustement d'inventaire (+)", TypeMouvementStock.AjustementPositif.Libelle());
    }

    [Fact]
    public void S24_les_valeurs_numeriques_ne_changent_pas()
    {
        // Les valeurs sont stockées en base : ajouter un libellé ne doit rien renuméroter.
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6 }, Enum.GetValues<StatutCommande>().Select(v => (int)v));
        Assert.Equal(new[] { 0, 1, 2, 3 }, Enum.GetValues<StatutBonLivraison>().Select(v => (int)v));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, Enum.GetValues<ModeReglement>().Select(v => (int)v));
    }
}
