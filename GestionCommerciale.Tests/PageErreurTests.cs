using GestionCommerciale.Helpers;
using GestionCommerciale.Pages;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GestionCommerciale.Tests;

/// <summary>S23 : page d'erreur de production en français, message précis quand il suffit de recommencer.</summary>
public class PageErreurTests
{
    private sealed class Erreur : IExceptionHandlerFeature
    {
        public Exception Error { get; init; } = null!;
    }

    private static ErrorModel Page(Exception? ex)
    {
        var http = new DefaultHttpContext();
        if (ex != null) http.Features.Set<IExceptionHandlerFeature>(new Erreur { Error = ex });
        var page = new ErrorModel { PageContext = new PageContext { HttpContext = http } };
        page.OnPost();
        return page;
    }

    [Fact]
    public void Un_interblocage_dit_que_rien_n_a_ete_enregistre_et_qu_il_faut_recommencer()
    {
        var pg = new PostgresException("deadlock detected", "ERROR", "ERROR", PostgresErrorCodes.DeadlockDetected);
        var page = Page(new DbUpdateException("échec", pg));
        Assert.True(page.AReessayer);
        Assert.Equal(ErreursSql.MessageInterblocage, page.Message);
    }

    [Fact]
    public void Une_modification_concurrente_demande_de_recharger()
    {
        var page = Page(new InvalidOperationException("x", new DbUpdateConcurrencyException("conflit")));
        Assert.True(page.AReessayer);
        Assert.Contains("rechargez", page.Message);
    }

    [Fact]
    public void Une_autre_erreur_donne_un_message_general_en_francais_avec_une_reference()
    {
        var page = Page(new Exception("boum"));
        Assert.False(page.AReessayer);
        Assert.Equal("Une erreur est survenue", page.Titre);
        Assert.True(page.ShowRequestId);
        Assert.DoesNotContain("boum", page.Message);
    }
}
