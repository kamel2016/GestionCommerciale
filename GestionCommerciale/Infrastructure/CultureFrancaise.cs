using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace GestionCommerciale.Infrastructure
{
    /// <summary>
    /// S22 : l'application est en français quel que soit le serveur. Sous Windows elle prenait la langue du poste ; sous
    /// Linux (conteneur) la culture neutre affichait « 2.00 » et « ¤ ». Les nombres saisis sont acceptés avec une
    /// virgule (saisie française) comme avec un point (envoyé par les champs numériques des navigateurs).
    /// </summary>
    public static class CultureFrancaise
    {
        public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("fr-FR");

        public static void Configurer(IServiceCollection services)
        {
            CultureInfo.DefaultThreadCurrentCulture = Culture;
            CultureInfo.DefaultThreadCurrentUICulture = Culture;

            services.Configure<RequestLocalizationOptions>(o =>
            {
                o.DefaultRequestCulture = new RequestCulture(Culture);
                o.SupportedCultures = new List<CultureInfo> { Culture };
                o.SupportedUICultures = new List<CultureInfo> { Culture };
                o.RequestCultureProviders.Clear();   // la langue du navigateur ne change rien : un seul format partout
            });

            services.Configure<MvcOptions>(o =>
            {
                o.ModelBinderProviders.Insert(0, new NombreSoupleBinderProvider());
                var m = o.ModelBindingMessageProvider;
                m.SetAttemptedValueIsInvalidAccessor((v, champ) => $"« {v} » n'est pas une valeur valide pour « {champ} ».");
                m.SetNonPropertyAttemptedValueIsInvalidAccessor(v => $"« {v} » n'est pas une valeur valide.");
                m.SetValueIsInvalidAccessor(v => $"« {v} » n'est pas une valeur valide.");
                m.SetUnknownValueIsInvalidAccessor(champ => $"La valeur saisie pour « {champ} » n'est pas valide.");
                m.SetNonPropertyUnknownValueIsInvalidAccessor(() => "La valeur saisie n'est pas valide.");
                m.SetValueMustNotBeNullAccessor(_ => "Ce champ est obligatoire.");
                m.SetMissingBindRequiredValueAccessor(champ => $"Le champ « {champ} » est obligatoire.");
                m.SetMissingKeyOrValueAccessor(() => "Une valeur est obligatoire.");
                m.SetMissingRequestBodyRequiredValueAccessor(() => "Le formulaire envoyé est vide.");
                m.SetValueMustBeANumberAccessor(champ => $"Le champ « {champ} » doit être un nombre.");
                m.SetNonPropertyValueMustBeANumberAccessor(() => "Ce champ doit être un nombre.");
            });
        }

        public static void Utiliser(WebApplication app) => app.UseRequestLocalization();

        /// <summary>
        /// Lit « 1 234,567 », « 1234.567 », « 1.234,5 » ou « 1,234.5 » : le dernier séparateur est la virgule décimale,
        /// l'autre (et les espaces) séparent les milliers. Un même séparateur répété sans l'autre (« 1.234.567 ») est refusé :
        /// on ne peut pas savoir ce que la personne voulait.
        /// </summary>
        public static bool EssayerLire(string? texte, out decimal valeur)
        {
            valeur = 0;
            if (string.IsNullOrWhiteSpace(texte)) return false;
            var s = new string(texte.Where(c => !char.IsWhiteSpace(c) && c != '\u202F' && c != '\u00A0').ToArray());
            int virgule = s.LastIndexOf(','), point = s.LastIndexOf('.');
            if (virgule >= 0 && point >= 0)
            {
                var deci = virgule > point ? ',' : '.';
                var milliers = deci == ',' ? '.' : ',';
                if (s.Count(c => c == deci) > 1) return false;
                s = s.Replace(milliers.ToString(), "").Replace(deci, '.');
            }
            else if (virgule >= 0)
            {
                if (s.Count(c => c == ',') > 1) return false;
                s = s.Replace(',', '.');
            }
            else if (point >= 0 && s.Count(c => c == '.') > 1) return false;
            return decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out valeur);
        }
    }

    internal sealed class NombreSoupleBinderProvider : IModelBinderProvider
    {
        private static readonly Type[] Types = { typeof(decimal), typeof(double), typeof(float) };

        public IModelBinder? GetBinder(ModelBinderProviderContext context)
        {
            var t = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
            return Types.Contains(t) ? new NombreSoupleBinder() : null;
        }
    }

    internal sealed class NombreSoupleBinder : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext ctx)
        {
            var r = ctx.ValueProvider.GetValue(ctx.ModelName);
            if (r == ValueProviderResult.None) return Task.CompletedTask;
            ctx.ModelState.SetModelValue(ctx.ModelName, r);

            var texte = r.FirstValue;
            var meta = ctx.ModelMetadata;
            if (string.IsNullOrWhiteSpace(texte))
            {
                if (meta.IsReferenceOrNullableType) ctx.Result = ModelBindingResult.Success(null);
                else ctx.ModelState.TryAddModelError(ctx.ModelName, meta.ModelBindingMessageProvider.ValueMustNotBeNullAccessor(texte ?? ""));
                return Task.CompletedTask;
            }

            if (!CultureFrancaise.EssayerLire(texte, out var d))
            {
                ctx.ModelState.TryAddModelError(ctx.ModelName,
                    meta.ModelBindingMessageProvider.AttemptedValueIsInvalidAccessor(texte, meta.DisplayName ?? meta.Name ?? ctx.ModelName));
                return Task.CompletedTask;
            }

            var t = meta.UnderlyingOrModelType;
            object valeur = t == typeof(decimal) ? d : t == typeof(double) ? (double)d : (float)d;
            ctx.Result = ModelBindingResult.Success(valeur);
            return Task.CompletedTask;
        }
    }
}
