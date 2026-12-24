using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GestionCommerciale.Services
{
    /// <summary>Dessin d'une facture, d'un avoir ou d'un devis. Les nombres et les dates sont en français, quel que soit le réglage du serveur.</summary>
    public static class DocumentPdf
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        private static string M(decimal v) => v.ToString("N3", Fr);
        private static string D(DateTime d) => d.ToString("dd/MM/yyyy", Fr);

        /// <summary>S43 : police arabe (IBM Plex Sans Arabic, embarquée), en secours de la police par défaut.</summary>
        public const string PoliceArabe = "IBM Plex Sans Arabic";
        private static readonly Lazy<bool> Polices = new(() =>
        {
            var assembly = typeof(DocumentPdf).Assembly;
            foreach (var nom in assembly.GetManifestResourceNames().Where(n => n.StartsWith("GestionCommerciale.Polices.") && n.EndsWith(".ttf")))
            {
                using var flux = assembly.GetManifestResourceStream(nom)!;
                QuestPDF.Drawing.FontManager.RegisterFont(flux);
            }
            return true;
        });

        /// <summary>Charge une fois les polices embarquées (S58 : aussi pour le relevé de compte).</summary>
        public static void ChargerPolices() => _ = Polices.Value;

        public static Document Composer(DocumentImprimable d, byte[]? logo)
        {
            _ = Polices.Value;
            var bi = d.Bilingue;
            // Libellé « français / عربي » sur une ligne, ou en deux lignes pour les en-têtes de colonnes.
            // U+200E (marque gauche-à-droite) : la valeur qui suit (date, matricule) reste dans l'ordre de lecture français.
            string L(string fr) => bi && Traductions.Existe(fr) ? $"{fr} / {Traductions.Arabe(fr)}\u200E" : fr;
            void Entete2(IContainer c, string fr, bool droite = false)
            {
                c = c.Element(Entete);
                if (droite) c = c.AlignRight();
                c.Column(x =>
                {
                    x.Item().Text(fr);
                    if (bi) { var it = x.Item(); (droite ? it.AlignRight() : it).Text(Traductions.Arabe(fr)).FontSize(8); }
                });
            }
            return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(t => t.FontSize(10).FontFamily(Fonts.Lato, PoliceArabe));

                page.Header().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        if (logo != null) c.Item().Height(50).AlignLeft().Image(logo).FitHeight();
                        c.Item().Text(d.Societe.RaisonSociale).Bold().FontSize(16);
                        foreach (var texte in new[]
                        {
                            d.Societe.Adresse,
                            Etiquette(L("MF"), d.Societe.MatriculeFiscale),
                            Etiquette("RC", d.Societe.RegistreCommerce),
                            Etiquette("Tél", d.Societe.Telephone),
                            d.Societe.Email
                        })
                            if (!string.IsNullOrWhiteSpace(texte)) c.Item().Text(texte);
                    });

                    row.RelativeItem().AlignRight().Column(c =>
                    {
                        c.Item().AlignRight().Text(d.Titre).Bold().FontSize(20);
                        if (bi) c.Item().AlignRight().Text(Traductions.Arabe(d.Titre)).Bold().FontSize(16);
                        c.Item().AlignRight().Text($"{L("N°")} : {d.Numero}").Bold();
                        c.Item().AlignRight().Text($"{L("Date")} : {D(d.Date)}");
                        if (d.Echeance != null) c.Item().AlignRight().Text($"{L(d.LibelleEcheance)} : {D(d.Echeance.Value)}");
                        if (d.Filigrane != null) c.Item().AlignRight().Text(d.Filigrane).Bold().FontSize(22).FontColor(Colors.Red.Medium);
                    });
                });

                page.Content().PaddingVertical(15).Column(col =>
                {
                    col.Item().Border(1).Padding(8).Column(c =>
                    {
                        c.Item().Text(L("Client")).Bold();
                        c.Item().Text(d.ClientNom);
                        if (!string.IsNullOrWhiteSpace(d.ClientAdresse)) c.Item().Text(d.ClientAdresse);
                        if (!string.IsNullOrWhiteSpace(d.ClientMatricule)) c.Item().Text($"{L("MF")} : {d.ClientMatricule}");
                    });

                    if (d.Reference != null) col.Item().PaddingTop(8).Text(d.Reference).Bold();
                    if (d.Motif != null) col.Item().Text($"{L("Motif")} : {d.Motif}");

                    col.Item().PaddingTop(15).Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(4);
                            c.RelativeColumn(1);
                            c.RelativeColumn(1.5f);
                            c.RelativeColumn(1);
                            c.RelativeColumn(1);
                            c.RelativeColumn(1.8f);
                        });
                        table.Header(h =>
                        {
                            Entete2(h.Cell(), "Désignation");
                            Entete2(h.Cell(), "Qté", true);
                            Entete2(h.Cell(), "PU HT", true);
                            Entete2(h.Cell(), "Remise %", true);
                            Entete2(h.Cell(), "TVA %", true);
                            Entete2(h.Cell(), "Total HT", true);
                        });
                        foreach (var l in d.Lignes)
                        {
                            table.Cell().Element(Corps).Text(l.Designation);
                            table.Cell().Element(Corps).AlignRight().Text(l.Quantite.ToString("0.###", Fr));
                            table.Cell().Element(Corps).AlignRight().Text(M(l.PrixUnitaireHt));
                            table.Cell().Element(Corps).AlignRight().Text(l.RemisePourcent.ToString("0.##", Fr));
                            table.Cell().Element(Corps).AlignRight().Text(l.TauxTva.ToString("0.##", Fr));
                            table.Cell().Element(Corps).AlignRight().Text(M(l.TotalHt));
                        }
                    });

                    col.Item().PaddingTop(15).Row(row =>
                    {
                        row.RelativeItem().PaddingRight(20).Column(c =>
                        {
                            if (d.RecapTva.Count == 0) return;
                            c.Item().Table(t =>
                            {
                                t.ColumnsDefinition(x => { x.RelativeColumn(); x.RelativeColumn(1.5f); x.RelativeColumn(1.5f); });
                                t.Header(h =>
                                {
                                    Entete2(h.Cell(), "TVA %");
                                    Entete2(h.Cell(), "Base HT", true);
                                    Entete2(h.Cell(), "Montant TVA", true);
                                });
                                foreach (var r in d.RecapTva)
                                {
                                    t.Cell().Element(Corps).Text(r.TauxTVA.ToString("0.##", Fr));
                                    t.Cell().Element(Corps).AlignRight().Text(M(r.BaseHT));
                                    t.Cell().Element(Corps).AlignRight().Text(M(r.MontantTVA));
                                }
                            });
                        });

                        row.ConstantItem(bi ? 280 : 220).Column(c =>
                        {
                            if (d.RemiseGlobalePourcent > 0) Montant(c, L("Remise globale"), d.RemiseGlobalePourcent.ToString("0.##", Fr) + " %");
                            Montant(c, L("Total HT"), M(d.TotalHt));
                            if (d.Fodec > 0) Montant(c, L("FODEC"), M(d.Fodec));
                            Montant(c, L("Total TVA"), M(d.TotalTva));
                            if (d.Timbre > 0) Montant(c, L("Timbre fiscal"), M(d.Timbre));
                            c.Item().PaddingTop(4).BorderTop(1).Row(r =>
                            {
                                r.RelativeItem().Text(L(d.LibelleTotalFinal)).Bold();
                                r.RelativeItem().AlignRight().Text(M(d.NetAPayer) + " DT").Bold();
                            });
                            if (d.Retenue > 0)
                            {
                                c.Item().PaddingTop(6).Text(L("Pour information :")).Italic();
                                Montant(c, $"Retenue à la source prévue ({d.TauxRetenue.ToString("0.##", Fr)} %)", M(d.Retenue));
                                Montant(c, L("Montant à encaisser"), M(d.AEncaisser));
                            }
                        });
                    });

                    col.Item().PaddingTop(15).Text($"{d.Arrete} à la somme de : {d.MontantEnLettres}.");
                    if (bi) col.Item().AlignRight().Text(string.Format(Traductions.Arabe("Arrêté à la somme de {0} dinars."), M(d.NetAPayer)));
                    foreach (var mention in d.Mentions) col.Item().PaddingTop(6).Text(mention).FontSize(9);
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span(L("Page") + " ");
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        });
        }

        private static string? Etiquette(string nom, string? valeur) => string.IsNullOrWhiteSpace(valeur) ? null : $"{nom} : {valeur}";

        private static IContainer Entete(IContainer c) => c.Background(Colors.Grey.Lighten2).Padding(4).DefaultTextStyle(t => t.Bold());
        private static IContainer Corps(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(4);

        private static void Montant(ColumnDescriptor c, string libelle, string valeur) => c.Item().Row(r =>
        {
            r.RelativeItem().Text(libelle);
            r.ConstantItem(80).AlignRight().Text(valeur);
        });
    }
}
