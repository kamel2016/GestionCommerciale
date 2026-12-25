using GestionCommerciale.Data;
using GestionCommerciale.Enums;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Services
{
    /// <summary>
    /// S43 : langue des espaces utilisés hors du bureau (portail client, commercial terrain, chauffeur). Le reste de
    /// l'application reste en français. Choix : bouton « العربية / Français » (cookie) ; à défaut, pour un client du
    /// portail, la langue de sa fiche.
    /// </summary>
    public sealed class LangueInterface
    {
        public const string Cookie = "gc-langue";
        private static readonly string[] Espaces = { "/portail", "/terrain", "/chauffeur" };
        private readonly IHttpContextAccessor _acces;
        private readonly ApplicationDbContext _db;
        private bool? _arabe;

        public LangueInterface(IHttpContextAccessor acces, ApplicationDbContext db) { _acces = acces; _db = db; }

        /// <summary>La page courante fait partie d'un espace traduit.</summary>
        public bool EspaceTraduit
        {
            get
            {
                var chemin = _acces.HttpContext?.Request.Path.Value?.ToLowerInvariant() ?? "";
                return Espaces.Any(e => chemin == e || chemin.StartsWith(e + "/"));
            }
        }

        public bool Arabe => _arabe ??= EspaceTraduit && Choix() == "ar";

        private string Choix()
        {
            var ctx = _acces.HttpContext;
            var cookie = ctx?.Request.Cookies[Cookie];
            if (cookie is "ar" or "fr") return cookie;
            if (ctx?.User.IsInRole(Securite.Roles.Client) == true)
            {
                var id = ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (id != null && _db.Clients.AsNoTracking().Any(c => c.UtilisateurPortailId == id && c.Langue == LangueClient.Arabe)) return "ar";
            }
            return "fr";
        }

        /// <summary>Texte dans la langue de la page : la traduction arabe si elle existe, sinon le français.</summary>
        public string T(string fr) => Arabe ? Traductions.Arabe(fr) : fr;
        public string T(string fr, params object?[] valeurs) => string.Format(T(fr), valeurs);
        /// <summary>Unité monétaire (« DT » / « د.ت »).</summary>
        public string DT => Arabe ? "د.ت" : "DT";
    }

    /// <summary>
    /// S43 : traductions arabes (texte français exact → arabe). Supposé, à faire relire par un arabophone : il suffit de
    /// corriger le texte arabe ici. Un texte absent reste en français.
    /// </summary>
    public static class Traductions
    {
        public static string Arabe(string fr)
        {
            if (Ar.TryGetValue(fr, out var ar)) return ar;
            // S61 : messages qui contiennent une valeur (nom d'article, quantité) : traduits par modèle.
            foreach (var (modele, traduction) in Modeles)
            {
                var m = modele.Match(fr);
                if (m.Success) return string.Format(traduction, m.Groups.Values.Skip(1).Select(g => (object)g.Value).ToArray());
            }
            return fr;
        }

        private static readonly (System.Text.RegularExpressions.Regex, string)[] Modeles =
        [
            (new(@"^Quantité non disponible pour « (.+) » : (\d+) pièce\(s\) au plus aujourd'hui\.$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)), "الكمية غير متوفرة لـ «{0}»: {1} قطعة على الأكثر اليوم."),
        ];
        public static bool Existe(string fr) => Ar.ContainsKey(fr);

        private static readonly Dictionary<string, string> Ar = new()
        {
            // ----- Gabarit -----
            ["Espace client"] = "فضاء الحريف",
            ["Commercial"] = "مندوب تجاري",
            ["Livraisons"] = "التسليم",
            ["Terrain"] = "الميدان",
            ["Mes clients"] = "حرفائي",
            ["Mon espace"] = "فضائي",
            ["Mon compte"] = "حسابي",
            ["Commander"] = "اطلب",
            ["Mes livraisons"] = "تسليماتي",
            ["Déconnexion"] = "خروج",
            ["Confidentialité"] = "السرية",
            ["Ouvrir le menu"] = "فتح القائمة",
            ["Changer la langue"] = "تغيير اللغة",

            // ----- Portail -----
            ["Votre compte chez {0}"] = "حسابكم لدى {0}",
            ["Espace indisponible"] = "الفضاء غير متاح",
            ["L'espace client n'est pas ouvert pour le moment."] = "فضاء الحرفاء غير مفتوح حاليا.",
            ["Votre compte n'est relié à aucune fiche client. Contactez-nous."] = "حسابكم غير مربوط بأي بطاقة حريف. اتصلوا بنا.",
            ["Votre compte client est désactivé. Contactez-nous."] = "حسابكم معطّل. اتصلوا بنا.",
            ["Factures réglées ({0} dernières)"] = "الفواتير المسددة (آخر {0})",
            ["Réglée"] = "مسددة",
            ["du {0}"] = "بتاريخ {0}",
            ["Prix HT à vos conditions"] = "الأسعار دون اعتبار الأداءات حسب شروطكم",
            [", remise de {0} % appliquée à la commande"] = "، مع تخفيض {0} % على الطلبية",
            [". La disponibilité est indicative ; nous confirmons chaque commande."] = ". التوفر تقديري، ونؤكد كل طلبية.",
            ["Commentaire (facultatif)"] = "ملاحظة (اختياري)",
            ["Ex. : livraison le matin"] = "مثال: التسليم صباحا",
            ["Commande {0} envoyée ({1} DT TTC). Nous vous confirmerons la livraison."] = "تم إرسال الطلبية {0} ({1} د.ت بكل الأداءات). سنؤكد لكم موعد التسليم.",
            ["Votre encours dépasse le plafond accordé : la commande ne peut pas être enregistrée en ligne. Contactez-nous."] = "مديونيتكم تتجاوز السقف الممنوح: لا يمكن تسجيل الطلبية عبر الإنترنت. اتصلوا بنا.",

            // ----- Terrain -----
            ["{0} client(s). Touchez un client pour voir son compte et prendre une commande."] = "{0} حريف. اضغط على حريف لرؤية حسابه وتسجيل طلبية.",
            ["Compte non relié"] = "الحساب غير مربوط",
            ["Votre compte n'est relié à aucune fiche commercial active. Demandez à l'administrateur de le relier (Pilotage > Commerciaux)."] = "حسابك غير مربوط بأي بطاقة مندوب تجاري نشطة. اطلب من المسؤول ربطه.",
            ["Chercher un client (nom, code, ville)"] = "ابحث عن حريف (الاسم، الرمز، المدينة)",
            ["Chercher un client"] = "ابحث عن حريف",
            ["Aucun client"] = "لا يوجد حرفاء",
            ["Aucun client ne vous est encore attribué."] = "لم يُسند إليك أي حريف بعد.",
            ["Aucun client ne correspond à la recherche."] = "لا يوجد حريف مطابق للبحث.",
            ["Encours"] = "المديونية",
            ["{0} en attente"] = "{0} في الانتظار",
            ["Appeler"] = "اتصال",
            ["Appeler {0}"] = "الاتصال بـ {0}",
            ["remise {0} %"] = "تخفيض {0} %",
            ["Nouvelle commande"] = "طلبية جديدة",
            ["Ex. : livrer avant jeudi"] = "مثال: التسليم قبل الخميس",
            ["Commande {0} envoyée pour {1} : {2} DT TTC."] = "تم إرسال الطلبية {0} لفائدة {1}: {2} د.ت بكل الأداءات.",

            // ----- Commande (catalogue) -----
            ["Chercher un article (nom, référence)"] = "ابحث عن منتج (الاسم، المرجع)",
            ["Chercher un article"] = "ابحث عن منتج",
            ["Articles"] = "المنتجات",
            ["DT HT"] = "د.ت دون أداءات",
            ["carton de {0}"] = "كرتونة من {0}",
            ["En stock"] = "متوفر",
            ["Stock limité"] = "مخزون محدود",
            ["Promo"] = "تخفيض",
            ["Mon objectif du mois"] = "هدفي لهذا الشهر",
            // S63 : visites
            ["Mes visites"] = "زياراتي",
            ["Les visites du jour, les clients à revoir et vos derniers comptes rendus."] = "زيارات اليوم، الحرفاء الذين يجب زيارتهم وآخر تقاريرك.",
            ["Aujourd'hui"] = "اليوم",
            ["Aucune visite prévue aujourd'hui. Choisissez des clients à revoir plus bas."] = "لا توجد زيارة مبرمجة اليوم. اختر حرفاء لزيارتهم أسفله.",
            ["Prévue le {0}"] = "مبرمجة يوم {0}",
            ["Noter la visite"] = "تسجيل الزيارة",
            ["Annuler la visite chez {0}"] = "إلغاء الزيارة عند {0}",
            ["Annuler"] = "إلغاء",
            ["Cette semaine"] = "هذا الأسبوع",
            ["À revoir"] = "للزيارة",
            ["(pas de visite depuis {0} jours)"] = "(بدون زيارة منذ {0} يوما)",
            ["Tous vos clients ont été vus récemment ou ont une visite prévue."] = "تمت زيارة كل حرفائك مؤخرا أو لهم زيارة مبرمجة.",
            ["jamais visité"] = "لم تتم زيارته أبدا",
            ["dernière visite il y a {0} jours"] = "آخر زيارة منذ {0} يوما",
            ["Date de la visite"] = "تاريخ الزيارة",
            ["Prévoir"] = "برمجة",
            ["Mes derniers comptes rendus"] = "آخر تقاريري",
            ["Visite"] = "الزيارة",
            ["Résultat de la visite"] = "نتيجة الزيارة",
            ["Compte rendu (facultatif)"] = "التقرير (اختياري)",
            ["Ex. : rappeler la semaine prochaine pour la nouvelle gamme"] = "مثال: الاتصال الأسبوع القادم بخصوص التشكيلة الجديدة",
            ["Prochaine visite (facultatif)"] = "الزيارة القادمة (اختياري)",
            ["Enregistrer la visite"] = "تسجيل الزيارة",
            ["Une commande envoyée d'ici compte aussi comme visite."] = "الطلبية المرسلة من هنا تحتسب أيضا كزيارة.",
            ["Dernières visites"] = "آخر الزيارات",
            ["Commande prise"] = "تم أخذ طلبية",
            ["Pas de besoin"] = "لا حاجة",
            ["Client absent"] = "الحريف غائب",
            ["Paiement récupéré"] = "تم استخلاص دفعة",
            ["Réclamation"] = "شكوى",
            ["Prospection"] = "استكشاف",
            ["Autre"] = "أخرى",
            ["Visite prévue chez {0} le {1}."] = "تمت برمجة زيارة عند {0} يوم {1}.",
            ["Visite annulée."] = "تم إلغاء الزيارة.",
            ["Visite chez {0} enregistrée."] = "تم تسجيل الزيارة عند {0}.",
            ["Prochaine visite le {0}."] = "الزيارة القادمة يوم {0}.",
            ["Choisissez la date de la visite."] = "اختر تاريخ الزيارة.",
            ["La date de visite est déjà passée."] = "تاريخ الزيارة قد مضى.",
            ["La date de visite est trop lointaine."] = "تاريخ الزيارة بعيد جدا.",
            ["Commercial introuvable."] = "المندوب غير موجود.",
            ["Une visite est déjà prévue ce jour-là chez ce client."] = "توجد زيارة مبرمجة في ذلك اليوم عند هذا الحريف.",
            ["Choisissez le résultat de la visite."] = "اختر نتيجة الزيارة.",
            ["Le compte rendu ne doit pas dépasser 1000 caractères."] = "يجب ألا يتجاوز التقرير 1000 حرف.",
            ["La prochaine visite doit être après aujourd'hui."] = "يجب أن تكون الزيارة القادمة بعد اليوم.",
            ["Visite introuvable."] = "الزيارة غير موجودة.",
            ["Seule une visite prévue peut être annulée."] = "لا يمكن إلغاء إلا زيارة مبرمجة.",
            ["Réalisé"] = "المنجز",
            ["Reste"] = "المتبقي",
            ["DT"] = "د.ت",
            ["Alerte du matin"] = "تنبيه الصباح",
            ["Chaque matin, un e-mail avec ce qu'il y a à faire dans la journée et l'avancement des objectifs du mois."] = "كل صباح، بريد إلكتروني بما يجب القيام به خلال اليوم وتقدم أهداف الشهر.",
            ["L'envoi d'e-mails n'est pas encore configuré sur ce serveur : aucune alerte ne partira tant que ce n'est pas fait."] = "إرسال البريد الإلكتروني غير مهيأ بعد على هذا الخادم: لن يُرسل أي تنبيه قبل ذلك.",
            ["L'alerte du matin est désactivée dans les paramètres de la société."] = "تنبيه الصباح معطّل في إعدادات الشركة.",
            ["Activée"] = "مفعّل",
            ["Désactivée"] = "معطّل",
            ["Envoi à {0}, vers {1} h (heure de Tunis), du lundi au {2}."] = "يُرسل إلى {0}، حوالي الساعة {1} (بتوقيت تونس)، من الاثنين إلى {2}.",
            ["dimanche"] = "الأحد",
            ["samedi"] = "السبت",
            ["Aucun e-mail n'est envoyé un jour où il n'y a rien à signaler."] = "لا يُرسل أي بريد في يوم لا يوجد فيه ما يُذكر.",
            ["Ne plus la recevoir"] = "إيقاف الاستلام",
            ["Recevoir l'alerte chaque matin"] = "استلام التنبيه كل صباح",
            ["M'envoyer un essai maintenant"] = "أرسل لي تجربة الآن",
            ["Sur commande"] = "حسب الطلب",
            ["Retirer une pièce de {0}"] = "إنقاص قطعة من {0}",
            ["Ajouter une pièce de {0}"] = "إضافة قطعة من {0}",
            ["Quantité de {0}"] = "كمية {0}",
            ["+1 carton"] = "+1 كرتونة",
            ["Aucun article ne correspond."] = "لا يوجد منتج مطابق.",
            ["Code inconnu :"] = "رمز غير معروف:",
            ["article"] = "منتج",
            ["articles"] = "منتجات",
            ["DT TTC"] = "د.ت بكل الأداءات",
            ["estimation avant remise"] = "تقدير قبل التخفيض",
            ["Envoyer la commande"] = "إرسال الطلبية",
            ["Envoyer cette commande ? Elle sera confirmée par le bureau."] = "إرسال هذه الطلبية؟ سيؤكدها المكتب.",
            ["Ajoutez au moins un article avec sa quantité."] = "أضف منتجا واحدا على الأقل مع كميته.",
            ["Les quantités doivent être positives."] = "يجب أن تكون الكميات موجبة.",
            ["Le commentaire ne doit pas dépasser 500 caractères."] = "يجب ألا تتجاوز الملاحظة 500 حرف.",
            ["Un des articles n'est plus proposé. Rechargez la page."] = "أحد المنتجات لم يعد معروضا. أعد تحميل الصفحة.",

            // ----- Situation du client -----
            ["Reste à payer"] = "المتبقي للدفع",
            ["Dont échu"] = "منه حلّ أجله",
            ["Crédit disponible"] = "الرصيد المتاح",
            ["plafond {0} DT, encours {1} DT"] = "السقف {0} د.ت، المديونية {1} د.ت",
            ["Factures à payer ({0})"] = "فواتير للدفع ({0})",
            ["Aucune facture en attente de paiement."] = "لا توجد فواتير في انتظار الدفع.",
            [", échéance {0}"] = "، الاستحقاق {0}",
            ["sur {0}"] = "من {0}",
            ["Dernières commandes ({0})"] = "آخر الطلبيات ({0})",
            ["Aucune commande."] = "لا توجد طلبيات.",
            ["En attente"] = "في الانتظار",
            ["Confirmée"] = "مؤكدة",
            ["En préparation"] = "قيد الإعداد",
            ["Expédiée"] = "مرسلة",
            ["Livrée"] = "مسلّمة",
            ["Annulée"] = "ملغاة",

            // ----- Chauffeur -----
            ["Pour chaque arrêt : appelez le client, ouvrez l'itinéraire, puis notez « Livré » ou « Non livré »."] = "في كل محطة: اتصل بالحريف، افتح المسار، ثم سجّل «تم التسليم» أو «لم يتم التسليم».",
            ["Votre compte n'est relié à aucun livreur : demandez à l'administrateur de le relier (Livraisons > Livreurs)."] = "حسابك غير مربوط بأي سائق: اطلب من المسؤول ربطه.",
            ["Aucune tournée à faire"] = "لا توجد جولة",
            ["Les tournées préparées pour vous apparaîtront ici."] = "ستظهر هنا الجولات المعدّة لك.",
            ["Tournée"] = "الجولة",
            ["{0}/{1} faits"] = "{0}/{1} منجزة",
            ["BL {0}"] = "وصل التسليم {0}",
            ["{0} pièce(s)"] = "{0} قطعة",
            ["Livré"] = "تم التسليم",
            ["Non livré"] = "لم يتم التسليم",
            ["À livrer"] = "للتسليم",
            ["Itinéraire"] = "المسار",
            ["Reçu par {0}"] = "استلمه {0}",
            ["Corriger"] = "تصحيح",
            ["Reçu par"] = "المستلم",
            ["Encaissé (DT)"] = "المبلغ المقبوض (د.ت)",
            ["Mode"] = "طريقة الدفع",
            ["Motif si non livré"] = "السبب إن لم يتم التسليم",
            // S45 : preuve de livraison
            ["Signature du client"] = "إمضاء الحريف",
            ["Effacer"] = "مسح",
            ["Zone de signature : signez avec le doigt"] = "مكان الإمضاء: أمضِ بإصبعك",
            ["Photo"] = "صورة",
            ["Photo de la livraison"] = "صورة التسليم",
            ["Remarque (ex. : carton abîmé)"] = "ملاحظة (مثال: كرتونة متضررة)",
            ["Remarque"] = "ملاحظة",
            ["Faites signer le client."] = "اطلب من الحريف أن يمضي.",
            ["Prenez une photo de la livraison."] = "التقط صورة للتسليم.",
            ["Photo illisible."] = "الصورة غير مقروءة.",
            ["preuve enregistrée"] = "تم حفظ الإثبات",
            // S49 : commandes sans réseau
            ["Commandes à envoyer"] = "طلبيات في انتظار الإرسال",
            ["Envoyer maintenant"] = "أرسل الآن",
            ["En attente du réseau : elle partira toute seule."] = "في انتظار الشبكة: سترسل تلقائيا.",
            ["Refusée par le bureau :"] = "رفضها المكتب:",
            ["Supprimer"] = "حذف",
            ["Supprimer cette commande du téléphone ? Elle ne sera pas envoyée."] = "حذف هذه الطلبية من الهاتف؟ لن يتم إرسالها.",
            ["Pas de réseau pour le moment."] = "لا توجد شبكة حاليا.",
            ["Session expirée : reconnectez-vous pour envoyer les commandes."] = "انتهت الجلسة: أعد تسجيل الدخول لإرسال الطلبيات.",
            ["Pas de réseau : la commande de {0} est gardée sur le téléphone et partira au retour du réseau."] = "لا توجد شبكة: طلبية {0} محفوظة في الهاتف وسترسل عند عودة الشبكة.",
            ["Ce client ne vous est plus attribué."] = "هذا الحريف لم يعد من حرفائك.",
            ["Clé de commande invalide."] = "مفتاح الطلبية غير صالح.",
            ["Ex. : magasin fermé"] = "مثال: المحل مغلق",
            ["Espèces"] = "نقدا",
            ["Chèque"] = "صك",
            ["Traite"] = "كمبيالة",
            ["Livraison notée."] = "تم تسجيل التسليم.",
            ["Non-livraison notée."] = "تم تسجيل عدم التسليم.",

            // ----- Documents PDF (libellés bilingues) -----
            ["FACTURE"] = "فاتورة",
            ["AVOIR"] = "فاتورة تعديلية",
            ["DEVIS"] = "عرض أسعار",
            ["N°"] = "رقم",
            ["Date"] = "التاريخ",
            ["Échéance"] = "تاريخ الاستحقاق",
            ["Valable jusqu'au"] = "صالح إلى غاية",
            ["Client"] = "الحريف",
            ["MF"] = "المعرف الجبائي",
            ["Motif"] = "السبب",
            ["Désignation"] = "البيان",
            ["Qté"] = "الكمية",
            ["PU HT"] = "سعر الوحدة",
            ["Remise %"] = "التخفيض %",
            ["TVA %"] = "الأداء %",
            ["Total HT"] = "المجموع دون أداءات",
            ["Base HT"] = "القاعدة",
            ["Montant TVA"] = "مبلغ الأداء",
            ["Remise globale"] = "تخفيض جملي",
            ["FODEC"] = "فوداك",
            ["Total TVA"] = "مجموع الأداء على القيمة المضافة",
            ["Timbre fiscal"] = "الطابع الجبائي",
            ["NET À PAYER"] = "الصافي للدفع",
            ["TOTAL TTC"] = "المجموع بكل الأداءات",
            ["Montant à encaisser"] = "المبلغ للاستخلاص",
            ["Pour information :"] = "للإعلام:",
            ["Page"] = "صفحة",
            ["Arrêté à la somme de {0} dinars."] = "حُدّد المبلغ بـ {0} دينار.",
            // S57 : aide des espaces commercial, client et livreur
            ["Aide"] = "مساعدة",
            ["Touchez un client pour voir son compte : factures, impayés, plafond de crédit."] = "المس اسم الحريف لترى حسابه: الفواتير، المبالغ غير المدفوعة، سقف القرض.",
            ["« Commander » ouvre le catalogue avec ses prix et le stock. Ajoutez les articles en touchant l'écran ou en scannant le code-barres avec la caméra."] = "«اطلب» يفتح الكتالوج بأسعاره والمخزون. أضف السلع بلمس الشاشة أو بمسح الرمز الشريطي بالكاميرا.",
            ["Les articles en promotion portent l'étiquette « Promo »."] = "السلع التي عليها تخفيض تحمل علامة «تخفيض».",
            ["Sans réseau, la commande reste sur le téléphone et part toute seule au retour de la connexion : rouvrez simplement l'application."] = "بدون شبكة، تبقى الطلبية في الهاتف وتُرسَل وحدها عند عودة الاتصال: يكفي أن تفتح التطبيق من جديد.",
            ["La commande arrive au bureau « En attente » : elle y est confirmée avant la livraison."] = "تصل الطلبية إلى المكتب «في الانتظار» ويتم تأكيدها هناك قبل التسليم.",
            ["« Mon objectif du mois » montre le réalisé, le reste à faire et l'estimation de fin de mois."] = "«هدفي لهذا الشهر» يبيّن ما تم إنجازه وما بقي وتقدير آخر الشهر.",
            ["« Mon compte » montre vos factures, ce qu'il reste à payer et vos documents à télécharger en PDF."] = "«حسابي» يبيّن فواتيرك وما بقي للدفع ووثائقك للتحميل بصيغة PDF.",
            ["« Commander » ouvre le catalogue à vos prix. Choisissez les quantités puis envoyez la commande."] = "«اطلب» يفتح الكتالوج بأسعارك. اختر الكميات ثم أرسل الطلبية.",
            ["Votre commande est confirmée par nos services avant la livraison."] = "يتم تأكيد طلبيتك من مصالحنا قبل التسليم.",
            ["Pour toute question, appelez-nous au numéro indiqué en haut de « Mon compte »."] = "لأي سؤال، اتصل بنا على الرقم المذكور أعلى صفحة «حسابي».",
            ["« Mes livraisons » liste les arrêts de votre tournée du jour, dans l'ordre."] = "«تسليماتي» تعرض محطات جولتك لهذا اليوم بالترتيب.",
            ["Livré : faites signer le client sur l'écran ; ajoutez une photo ou une remarque si besoin."] = "تم التسليم: اطلب من الحريف الإمضاء على الشاشة، وأضف صورة أو ملاحظة عند الحاجة.",
            ["Si le client paie, notez le montant encaissé et le mode de paiement."] = "إذا دفع الحريف، سجّل المبلغ المقبوض وطريقة الدفع.",
            ["Non livré : indiquez le motif, le bureau le voit tout de suite."] = "لم يتم التسليم: اذكر السبب، والمكتب يراه حالاً.",

            // ----- S61 : accessibilité et thème -----
            ["Aller au contenu"] = "الانتقال إلى المحتوى",
            ["Menu principal"] = "القائمة الرئيسية",
            ["Thème : automatique"] = "المظهر: تلقائي",
            ["Installer l'application"] = "تثبيت التطبيق",
            ["Thème : clair"] = "المظهر: فاتح",
            ["Thème : sombre"] = "المظهر: داكن",
            // ----- S61 : messages d'erreur restés en français (livreur, commercial, client) -----
            ["Client introuvable."] = "الحريف غير موجود.",
            ["Ce bon n'est dans aucune tournée."] = "هذا الوصل ليس في أي جولة.",
            ["Cette tournée n'est pas la vôtre."] = "هذه الجولة ليست جولتك.",
            ["Cette tournée est close."] = "هذه الجولة مغلقة.",
            ["Le nom du réceptionnaire ne doit pas dépasser 80 caractères."] = "اسم المستلم يجب ألا يتجاوز 80 حرفاً.",
            ["Le motif ne doit pas dépasser 200 caractères."] = "السبب يجب ألا يتجاوز 200 حرف.",
            ["Indiquez pourquoi la livraison n'a pas pu se faire."] = "اذكر سبب عدم إتمام التسليم.",
            ["Le montant encaissé est invalide."] = "المبلغ المقبوض غير صالح.",
            ["Indiquez le mode de paiement de la somme encaissée."] = "اذكر طريقة دفع المبلغ المقبوض.",
            ["La signature n'a pas pu être lue. Recommencez."] = "تعذّرت قراءة الإمضاء. أعد المحاولة.",
            ["La photo n'a pas pu être lue (format JPEG, 2,5 Mo au plus)."] = "تعذّرت قراءة الصورة (صيغة JPEG، 2,5 ميغابايت على الأكثر).",
            ["La remarque ne doit pas dépasser 300 caractères."] = "الملاحظة يجب ألا تتجاوز 300 حرف.",
            ["La signature du client est obligatoire."] = "إمضاء الحريف إجباري.",
            ["La photo de la livraison est obligatoire."] = "صورة التسليم إجبارية.",
        };
    }
}
