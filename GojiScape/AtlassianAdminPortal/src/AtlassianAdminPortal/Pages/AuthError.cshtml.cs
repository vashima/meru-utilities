using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AtlassianAdminPortal.Pages;

public class AuthErrorModel : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? Message { get; set; }

    public void OnGet()
    {
    }
}
