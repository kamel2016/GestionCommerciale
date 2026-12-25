namespace GestionCommerciale.Services
{
    /// <summary>Un sujet d'aide : identifiant (ancre), titre, pages qu'il couvre (préfixes en minuscules) et texte
    /// (HTML écrit ici, jamais saisi par un utilisateur).</summary>
    public record SujetAide(string Id, string Titre, string Icone, string[] Pages, string Html);

    /// <summary>S57 : aide intégrée. Contenu du guide d'utilisation, découpé par sujet, et lien « ? » vers le sujet
    /// de la page en cours. Les espaces commercial, livreur et client ont leur propre aide traduite.</summary>
    public static class AideService
    {
        public static readonly IReadOnlyList<SujetAide> Sujets = new SujetAide[]
        {
            new("premiers-pas", "Premiers pas", "fa-door-open", new[] { "/recherche", "/compte", "/privacy" }, """
                <p>Le menu de gauche ne montre que ce que votre profil peut utiliser. Votre nom, en bas du menu, donne accès à l'alerte du matin et à la déconnexion.</p>
                <ul>
                  <li><strong>Rechercher</strong> : la barre en haut du menu retrouve un client, un article, une facture ou une commande à partir de quelques lettres. Touche <kbd>/</kbd> pour y aller directement.</li>
                  <li><strong>Mot de passe perdu</strong> : « Mot de passe oublié » sur la page de connexion envoie un lien valable une seule fois.</li>
                  <li><strong>Exporter</strong> : la plupart des listes ont un bouton Excel en haut du tableau.</li>
                  <li><strong>Imprimer, envoyer</strong> : chaque document se télécharge en PDF, s'envoie par e-mail ou par WhatsApp (message préparé avec le lien du PDF).</li>
                </ul>
                <table class="table table-sm w-auto"><thead><tr><th>Profil</th><th>Ce qu'il voit</th></tr></thead><tbody>
                  <tr><td>Administrateur</td><td>Tout, y compris paramètres, tarifs, pilotage, utilisateurs et journal</td></tr>
                  <tr><td>Ventes</td><td>Devis, commandes, livraisons, factures, encaissements, clients</td></tr>
                  <tr><td>Stock</td><td>Articles, achats, réceptions, inventaire, réapprovisionnement, dépôts</td></tr>
                  <tr><td>Commercial</td><td>« Mes clients » sur téléphone : catalogue, commandes, objectif du mois</td></tr>
                  <tr><td>Livreur</td><td>« Mes livraisons » : sa tournée et la preuve de livraison</td></tr>
                  <tr><td>Client</td><td>Le portail : ses factures et ses commandes en ligne</td></tr>
                </tbody></table>
                """),
            new("demarrage", "Mettre en place l'application", "fa-flag-checkered", new[] { "/parametres/demarrage", "/parametres/index", "/parametres/tauxtva", "/import", "/installation" }, """
                <p>À faire une fois, par l'administrateur, avant la première facture. <a href="/Parametres/Demarrage">Administration → Démarrage</a> suit l'avancement et coche chaque étape toute seule.</p>
                <ol>
                  <li><strong>Société</strong> : raison sociale, matricule fiscal (1234567/A/B/M/000), adresse, logo, RIB. Sans eux, la facturation est bloquée.</li>
                  <li><strong>Taux de TVA</strong> : 19 %, 13 %, 7 % et 0 % sont prévus ; à confirmer avec votre comptable.</li>
                  <li><strong>Utilisateurs</strong> : un compte par personne, avec son profil.</li>
                  <li><strong>Catégories et articles</strong>, puis <strong>clients</strong> et <strong>fournisseurs</strong> : à la main ou par <a href="/Import">Import Excel</a> (modèle fourni, chaque ligne refusée est expliquée).</li>
                  <li><strong>Dépôts</strong> si vous stockez à plusieurs endroits.</li>
                </ol>
                <p>Tous les réglages (délais, remises, alertes, numérotation) sont dans <a href="/Parametres">Société</a>, rangés par section.</p>
                """),
            new("accueil", "Commencer la journée", "fa-sun", new[] { "/index" }, """
                <p>Le panneau <strong>« À faire aujourd'hui »</strong> de l'accueil liste ce qui demande une action, les urgences en premier, avec un lien direct : commandes à confirmer, clients à relancer, devis qui expirent, chèques à remettre, livraisons en échec, articles à commander, factures fournisseurs à payer. Chaque profil ne voit que ses sujets.</p>
                <p><strong>Alerte du matin</strong> : votre nom → « Alerte du matin » pour recevoir la même liste par e-mail vers 7 h (heure de Tunis), du lundi au samedi. « M'envoyer un essai maintenant » vérifie la réception.</p>
                <p>La cloche en haut du menu signale en direct les commandes arrivées du portail ou des commerciaux et les livraisons en échec.</p>
                """),
            new("articles", "Articles, catégories et codes-barres", "fa-box", new[] { "/articles", "/categories" }, """
                <p>Une fiche article porte la référence, le libellé, les prix d'achat et de vente HT, la TVA, le stock minimum, les pièces par carton et le code-barres.</p>
                <ul>
                  <li><strong>Code-barres</strong> : une douchette tape le code dans n'importe quel champ de recherche d'article ; sur téléphone, le bouton caméra le lit. Sans code-barres, l'application en génère un.</li>
                  <li><strong>Carton</strong> : le code du carton ajoute d'un coup toutes ses pièces.</li>
                  <li><strong>Étiquettes</strong> : Articles → Étiquettes imprime des étiquettes à coller.</li>
                </ul>
                """),
            new("clients", "Clients et fournisseurs", "fa-address-book", new[] { "/clients", "/fournisseurs" }, """
                <p>La <strong>fiche client</strong> réunit tout : chiffre d'affaires, impayés, dernières commandes, retours, ristourne en cours et notes. Le <strong>relevé de compte</strong> s'imprime en PDF ou part par WhatsApp.</p>
                <ul>
                  <li><strong>Remise</strong> du client : appliquée automatiquement sur ses documents.</li>
                  <li><strong>Plafond de crédit</strong> : au-delà, l'application avertit ou bloque selon le réglage (un administrateur peut passer outre).</li>
                  <li><strong>Commercial attitré</strong> : le client apparaît dans « Mes clients » sur son téléphone.</li>
                  <li>Pour un <strong>fournisseur</strong>, le délai de livraison sert au calcul du réapprovisionnement.</li>
                </ul>
                """),
            new("ventes", "Vendre : du devis à la facture", "fa-file-invoice", new[] { "/devis", "/commande_client", "/bonslivraison", "/comptoir", "/factures/index", "/factures/create", "/factures/details", "/factures/edit", "/factures/pdf", "/avoirs", "/courriel", "/whatsapp" }, """
                <p>Chaque étape se crée en un clic depuis la précédente, sans ressaisir les lignes.</p>
                <ol>
                  <li><strong>Devis</strong> (facultatif) : un devis accepté devient une commande.</li>
                  <li><strong>Commande client</strong> : celles des commerciaux et du portail arrivent « En attente », à confirmer.</li>
                  <li><strong>Bon de livraison</strong> : sort le stock ; on peut livrer en plusieurs fois.</li>
                  <li><strong>Facture</strong> : depuis un ou plusieurs bons de livraison, en direct, ou mensuelle (toutes les livraisons du mois d'un client). Une facture validée ne se modifie plus.</li>
                  <li><strong>Avoir</strong> : pour corriger une facture validée.</li>
                  <li><strong>Comptoir</strong> : pour un client qui passe au dépôt. Scannez les articles (ou tapez une référence, un nom), choisissez espèces, carte ou chèque, encaissez : la facture est validée et réglée, le stock sort, la monnaie à rendre s'affiche. Le ticket 80 mm s'imprime aussitôt ; la facture A4 reste disponible. Pour une facture au nom d'une société, choisissez le client passager dans la liste.</li>
                </ol>
                <p>Dans la saisie, tapez quelques lettres ou scannez un code-barres pour ajouter une ligne ; passez la souris sur un prix pour voir d'où il vient (remise, promotion, prix dégressif, grille).</p>
                """),
            new("retours", "Retours clients", "fa-rotate-left", new[] { "/retours" }, """
                <p>Un client rend de la marchandise : créez un retour depuis sa facture ou son bon de livraison et indiquez les quantités. À la validation, le stock remonte et un avoir est préparé.</p>
                """),
            new("prix", "Prix, remises et promotions", "fa-tags", new[] { "/tarifs" }, """
                <p>Le bon prix est appliqué tout seul sur chaque devis, commande et facture. Chaque mécanisme s'active dans Société, section Tarifs.</p>
                <ul>
                  <li><strong>Remise du client</strong> : un pourcentage sur sa fiche.</li>
                  <li><strong>Grilles tarifaires</strong> : des prix par type de client.</li>
                  <li><strong>Remises par quantité</strong> : un pourcentage pour une catégorie à partir d'un seuil, en pièces ou en cartons.</li>
                  <li><strong>Prix dégressifs</strong> : un prix plus bas pour un article à partir d'une quantité.</li>
                  <li><strong>Promotions</strong> : une baisse datée (dernier jour inclus) sur un article, une catégorie ou tout ; remise en % ou prix fixe. « Arrêter » y met fin plus tôt.</li>
                </ul>
                <p>Règles appliquées, à confirmer avec votre comptable : promotion et prix dégressif ne se cumulent pas (le plus bas l'emporte) ; la remise du client s'ajoute.</p>
                """),
            new("encaissements", "Encaisser et suivre l'argent", "fa-money-bill-wave", new[] { "/factures/reglements", "/factures/echeancier", "/factures/relance", "/factures/portefeuille", "/banque" }, """
                <ol>
                  <li><strong>Règlement</strong> : depuis la facture → Règlements ; espèces, virement, chèque ou traite ; un paiement partiel est accepté.</li>
                  <li><strong>Échéancier</strong> : les factures non soldées, par date d'échéance.</li>
                  <li><strong>Relances</strong> : les clients en retard ; un clic prépare la lettre, l'e-mail ou le message WhatsApp.</li>
                  <li><strong>Chèques et traites</strong> : en portefeuille → remis en banque → encaissé ou revenu impayé. Un impayé rouvre la dette du client.</li>
                  <li><strong>Rapprochement bancaire</strong> (administrateur) : exportez le relevé depuis le site de la banque (Excel ou CSV avec Date, Libellé, Débit, Crédit) et importez-le. Les remises de chèques, virements reçus et paiements fournisseurs du même montant sont reliés tout seuls ; pour le reste, choisissez la pièce proposée ou indiquez « sans pièce » (frais, agios). En bas de page : ce que la banque n'a toujours pas passé.</li>
                </ol>
                """),
            new("achats", "Acheter", "fa-cart-flatbed", new[] { "/stock/reapprovisionnement", "/commande_fournisseur", "/goodsreceipt", "/achats" }, """
                <ol>
                  <li><strong>À réapprovisionner</strong> : les articles sous le stock minimum ou qui vont manquer avant la livraison du fournisseur, d'après les ventes récentes ; quantités arrondies au carton. Ajustez puis créez les commandes en un clic.</li>
                  <li><strong>Commandes fournisseur</strong> : envoyées par e-mail ou WhatsApp ; une commande en retard remonte dans « À faire aujourd'hui ».</li>
                  <li><strong>Bons de réception</strong> : notez ce qui est réellement reçu ; le stock monte à la validation.</li>
                  <li><strong>Factures fournisseurs</strong> : à partir des bons de réception, puis leurs paiements.</li>
                  <li><strong>Importations</strong> : coût de revient des marchandises importées (charges, droits par code NGP, coefficient) ; voir « Coût de revient des importations ».</li>
                </ol>
                """),
            new("importations", "Coût de revient des importations", "fa-ship", new[] { "/achats/importations", "/achats/nomenclature" }, """
                <p>Un <strong>dossier d'importation</strong> regroupe les articles d'une opération (conteneur, palettes, cartons) et les charges payées pour les faire arriver. Il donne le coût de revient HT de chaque article et son <strong>coefficient</strong> (coût de revient ÷ prix d'achat converti en dinars).</p>
                <ol>
                  <li><strong>Nomenclature NGP</strong> : saisissez une fois les codes douaniers de vos articles et leur taux de droits et taxes non récupérables, avec un taux particulier par provenance si besoin (ex. 0 % pour l'Union européenne). Le code NGP, le poids et le volume se renseignent aussi sur la fiche article.</li>
                  <li><strong>Articles</strong> : ajoutez-les un par un ou reprenez les lignes d'une commande fournisseur ; prix dans la devise de l'achat, avec le cours retenu pour l'opération.</li>
                  <li><strong>Charges</strong> : <em>fixes</em> (un montant pour toute l'opération : fret, transitaire, magasinage…) réparties selon la valeur, le poids, le volume ou la quantité ; <em>variables</em> (un taux par article : % de la valeur, ou montant par kg, par m³, par unité). Cochez « valeur en douane » pour les charges que la douane ajoute à la valeur des marchandises.</li>
                  <li><strong>Droits et taxes</strong> : calculés par code NGP sur la valeur en douane, puis répartis sur les articles du code.</li>
                  <li><strong>Clôture</strong> : les coûts sont figés. La réception des commandes fournisseur liées reprend alors ce coût de revient, et le coût moyen du stock aussi. Option : mettre à jour le prix d'achat des fiches articles.</li>
                </ol>
                <p>Exemple : trois voitures de modèles différents dans un conteneur → répartition par valeur ; marbre et carrelage → répartition par poids.</p>
                """),
            new("stock", "Stock, inventaire et dépôts", "fa-warehouse", new[] { "/stock/inventaire", "/stock/depots", "/stock/dormants", "/stock" }, """
                <ul>
                  <li><strong>Inventaire</strong> : saisissez les quantités comptées (seules les lignes remplies comptent) ; l'écart corrige le stock à la validation.</li>
                  <li><strong>Dépôts</strong> : un stock par lieu et des transferts entre eux ; le stock total est la somme des dépôts.</li>
                  <li><strong>Produits dormants</strong> : le stock qui ne se vend plus, à écouler (promotion, retour fournisseur).</li>
                </ul>
                """),
            new("livraisons", "Préparer et livrer", "fa-truck", new[] { "/livraisons" }, """
                <ol>
                  <li><strong>Préparer</strong> : contrôle de préparation depuis le bon de livraison ; chaque article scanné passe au vert.</li>
                  <li><strong>Tournée</strong> : choisissez le livreur et les bons du jour ; imprimez le chargement et la feuille de route.</li>
                  <li><strong>Livrer</strong> : le livreur suit sa tournée sur téléphone, note « Livré » ou « Non livré », avec signature, photo et remarque.</li>
                </ol>
                <p>Un livreur doit être relié à un compte de profil « Livreur » (page Livreurs).</p>
                """),
            new("pilotage", "Piloter l'activité", "fa-chart-line", new[] { "/rapports", "/pilotage" }, """
                <ul>
                  <li><strong>Rapports</strong> : ventes, TVA collectée, retenues à la source, balance âgée, stock valorisé ; export Excel pour le comptable.</li>
                  <li><strong>Marges</strong> : chiffre d'affaires HT net des avoirs et coût des articles vendus.</li>
                  <li><strong>Commerciaux</strong> : chiffre d'affaires et commission de chacun.</li>
                  <li><strong>Objectifs</strong> : un montant HT par commercial et par mois, réalisé, reste et estimation de fin de mois ; « Reprendre les objectifs du mois précédent » évite de tout ressaisir.</li>
                  <li><strong>Ristournes</strong> : paliers de chiffre d'affaires annuel, ristourne gagnée par client, enregistrement de la ristourne accordée.</li>
                  <li><strong>Trésorerie</strong> : ce qui doit rentrer et sortir, semaine par semaine.</li>
                  <li><strong>Visites</strong> : visites faites et prévues par commercial, comptes rendus, clients sans visite depuis plus de 30 jours (réglage dans Paramètres) ; « Prévoir » planifie une visite pour le commercial du client. Sur son téléphone, le commercial note le résultat dans la fiche du client ; une commande prise sur place compte comme visite.</li>
                </ul>
                """),
            new("administration", "Utilisateurs et journal", "fa-user-shield", new[] { "/utilisateurs", "/journal" }, """
                <ul>
                  <li><strong>Utilisateurs</strong> : créez un compte par personne et choisissez son profil ; un compte désactivé ne peut plus se connecter.</li>
                  <li><strong>Accès portail</strong> : reliez un compte de profil Client à sa fiche client.</li>
                  <li><strong>Journal des actions</strong> : qui a fait quoi et quand (validations, paiements, suppressions, imports).</li>
                </ul>
                """),
            new("raccourcis", "Raccourcis clavier", "fa-keyboard", Array.Empty<string>(), """
                <table class="table table-sm w-auto"><tbody>
                  <tr><td><kbd>/</kbd></td><td>Aller à la recherche</td></tr>
                  <tr><td><kbd>?</kbd></td><td>Afficher les raccourcis</td></tr>
                  <tr><td><kbd>Alt</kbd> + <kbd>N</kbd></td><td>Nouveau document de la liste affichée</td></tr>
                  <tr><td><kbd>Alt</kbd> + <kbd>L</kbd></td><td>Ajouter une ligne dans une saisie</td></tr>
                  <tr><td><kbd>Ctrl</kbd> + <kbd>Entrée</kbd></td><td>Enregistrer le formulaire</td></tr>
                  <tr><td><kbd>Échap</kbd></td><td>Fermer la fenêtre ou le menu ouvert</td></tr>
                </tbody></table>
                """),
            new("questions", "Questions fréquentes", "fa-circle-question", Array.Empty<string>(), """
                <dl>
                  <dt>Je me suis trompé sur une facture validée.</dt><dd>Elle ne se modifie plus (obligation légale) : faites un avoir, puis une nouvelle facture.</dd>
                  <dt>Un menu a disparu.</dt><dd>Votre profil n'y a pas accès : demandez à l'administrateur de modifier votre compte.</dd>
                  <dt>Je ne reçois pas l'alerte du matin.</dt><dd>Essayez « M'envoyer un essai maintenant » ; si rien n'arrive, l'envoi d'e-mails n'est pas configuré sur le serveur.</dd>
                  <dt>L'application met du temps à s'ouvrir le matin.</dt><dd>Sur l'hébergement gratuit, le serveur s'endort sans visite et met environ une minute à se réveiller.</dd>
                </dl>
                """),
        };

        /// <summary>Lien « ? » de la page en cours : l'aide de l'espace (commercial, livreur, client) ou le sujet qui couvre la page.</summary>
        public static string Lien(string page)
        {
            page = (page ?? "").ToLowerInvariant();
            if (page.StartsWith("/terrain")) return "/Terrain/Aide";
            if (page.StartsWith("/portail")) return "/Portail/Aide";
            if (page.StartsWith("/chauffeur")) return "/Chauffeur/Aide";
            // Le préfixe le plus long l'emporte (« /stock/reapprovisionnement » avant « /stock »).
            var sujet = Sujets.SelectMany(s => s.Pages.Select(p => (s.Id, p)))
                .Where(x => page == x.p || page.StartsWith(x.p + "/") || page.StartsWith(x.p))
                .OrderByDescending(x => x.p.Length).Select(x => x.Id).FirstOrDefault();
            return sujet == null ? "/Aide" : "/Aide#" + sujet;
        }
    }
}
