using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GestionCommerciale.Securite
{
    /// <summary>Comptes utilisateurs : chaque méthode retourne la liste des erreurs (vide = réussi). Un administrateur actif reste toujours.</summary>
    public class GestionComptes
    {
        private readonly UserManager<IdentityUser> _users;
        private readonly RoleManager<IdentityRole> _roles;
        private readonly Journal _journal;

        public GestionComptes(UserManager<IdentityUser> users, RoleManager<IdentityRole> roles, Journal journal)
        {
            _journal = journal;
            _users = users;
            _roles = roles;
        }

        public Task<bool> AucunCompteAsync() => _users.Users.AnyAsync().ContinueWith(t => !t.Result);

        public static bool EstDesactive(IdentityUser u) => u.LockoutEnd == DateTimeOffset.MaxValue;

        public async Task<List<string>> CreerAsync(string email, string motDePasse, string role)
        {
            if (!Roles.Tous.Contains(role)) return new() { "Rôle inconnu." };
            foreach (var r in Roles.Tous)
                if (!await _roles.RoleExistsAsync(r)) await _roles.CreateAsync(new IdentityRole(r));

            var user = new IdentityUser { UserName = email?.Trim(), Email = email?.Trim() };
            var creation = await _users.CreateAsync(user, motDePasse ?? "");
            if (!creation.Succeeded) return Messages(creation);
            return await NoterAsync(await _users.AddToRoleAsync(user, role), "Compte créé", $"{user.Email} ({role})");
        }

        public async Task<List<string>> ChangerRoleAsync(string id, string role)
        {
            var user = await _users.FindByIdAsync(id);
            if (user == null) return new() { "Utilisateur introuvable." };
            if (!Roles.Tous.Contains(role)) return new() { "Rôle inconnu." };
            if (role != Roles.Admin && await EstDernierAdminAsync(user)) return new() { "Il doit rester au moins un administrateur actif." };

            await _users.RemoveFromRolesAsync(user, await _users.GetRolesAsync(user));
            var ajout = await _users.AddToRoleAsync(user, role);
            await _users.UpdateSecurityStampAsync(user);
            return await NoterAsync(ajout, "Rôle modifié", $"{user.Email} : {role}");
        }

        public async Task<List<string>> DesactiverAsync(string id)
        {
            var user = await _users.FindByIdAsync(id);
            if (user == null) return new() { "Utilisateur introuvable." };
            if (await EstDernierAdminAsync(user)) return new() { "Il doit rester au moins un administrateur actif." };

            await _users.SetLockoutEnabledAsync(user, true);
            var r = await _users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
            await _users.UpdateSecurityStampAsync(user);
            return await NoterAsync(r, "Compte désactivé", user.Email ?? "");
        }

        public async Task<List<string>> ReactiverAsync(string id)
        {
            var user = await _users.FindByIdAsync(id);
            if (user == null) return new() { "Utilisateur introuvable." };
            await _users.ResetAccessFailedCountAsync(user);
            return await NoterAsync(await _users.SetLockoutEndDateAsync(user, null), "Compte réactivé", user.Email ?? "");
        }

        public async Task<List<string>> ChangerMotDePasseAsync(string id, string motDePasse)
        {
            var user = await _users.FindByIdAsync(id);
            if (user == null) return new() { "Utilisateur introuvable." };
            var jeton = await _users.GeneratePasswordResetTokenAsync(user);
            var r = await _users.ResetPasswordAsync(user, jeton, motDePasse ?? "");
            return await NoterAsync(r, "Mot de passe changé", user.Email ?? "");
        }

        private async Task<List<string>> NoterAsync(IdentityResult r, string action, string detail)
        {
            if (r.Succeeded) await _journal.NoterAsync(action, detail);
            return Messages(r);
        }

        private async Task<bool> EstDernierAdminAsync(IdentityUser user)
        {
            if (!await _users.IsInRoleAsync(user, Roles.Admin)) return false;
            var actifs = (await _users.GetUsersInRoleAsync(Roles.Admin)).Where(u => !EstDesactive(u)).ToList();
            return actifs.Count == 1 && actifs[0].Id == user.Id;
        }

        private static List<string> Messages(IdentityResult r) => r.Succeeded ? new() : r.Errors.Select(e => Traduire(e)).ToList();

        internal static string Traduire(IdentityError e) => e.Code switch
        {
            "PasswordTooShort" => "Le mot de passe doit contenir au moins 10 caractères.",
            "PasswordRequiresDigit" => "Le mot de passe doit contenir un chiffre.",
            "PasswordRequiresUpper" => "Le mot de passe doit contenir une majuscule.",
            "PasswordRequiresLower" => "Le mot de passe doit contenir une minuscule.",
            "DuplicateEmail" or "DuplicateUserName" => "Un compte existe déjà avec cette adresse.",
            "InvalidEmail" or "InvalidUserName" => "Adresse e-mail invalide.",
            _ => e.Description
        };
    }
}
