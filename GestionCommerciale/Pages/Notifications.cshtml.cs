using GestionCommerciale.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages
{
    /// <summary>S59 : liste des notifications (page) et flux JSON lu par la cloche toutes les minutes.</summary>
    public class NotificationsModel : PageModel
    {
        private readonly NotificationService _service;
        public NotificationsModel(NotificationService service) => _service = service;

        public IReadOnlyList<Notification> Liste { get; private set; } = [];

        public async Task OnGetAsync() => Liste = await _service.ListeAsync(User.IsInRole, DateTime.Now);

        public async Task<IActionResult> OnGetJsonAsync()
        {
            Response.Headers.CacheControl = "no-store";
            var liste = await _service.ListeAsync(User.IsInRole, DateTime.Now);
            return new JsonResult(new
            {
                maintenant = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
                elements = liste.Select(n => new { n.Type, date = n.Date.ToString("yyyy-MM-ddTHH:mm:ss"), quand = Quand(n.Date, DateTime.Now), n.Titre, n.Detail, n.Lien, n.Icone })
            });
        }

        /// <summary>« à l'instant », « il y a 5 min », « il y a 3 h », « hier 14:05 », « 12/12 09:30 ».</summary>
        public static string Quand(DateTime date, DateTime maintenant)
        {
            var ecart = maintenant - date;
            if (ecart.TotalMinutes < 1) return "à l'instant";
            if (ecart.TotalMinutes < 60) return $"il y a {(int)ecart.TotalMinutes} min";
            if (date.Date == maintenant.Date) return $"il y a {(int)ecart.TotalHours} h";
            if (date.Date == maintenant.Date.AddDays(-1)) return "hier " + date.ToString("HH:mm");
            return date.ToString("dd/MM HH:mm");
        }
    }
}
