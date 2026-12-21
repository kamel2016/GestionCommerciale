using GestionCommerciale.Services.Interface;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GestionCommerciale.Pages.Avoirs
{
    public class PdfModel : PageModel
    {
        private readonly IFacturePdfService _pdf;
        public PdfModel(IFacturePdfService pdf) => _pdf = pdf;

        public async Task<IActionResult> OnGetAsync(int id)
        {
            try
            {
                return File(await _pdf.GenererAvoirAsync(id), "application/pdf");
            }
            catch (InvalidOperationException)
            {
                return NotFound();
            }
        }
    }
}
