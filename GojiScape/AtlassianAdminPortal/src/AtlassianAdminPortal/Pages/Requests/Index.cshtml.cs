using AtlassianAdminPortal.Options;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace AtlassianAdminPortal.Pages.Requests;

public class IndexModel : PageModel
{
    public IndexModel(IOptions<List<RequestTypeOptions>> requestTypes)
    {
        RequestTypes = requestTypes.Value;
    }

    public List<RequestTypeOptions> RequestTypes { get; }

    public void OnGet()
    {
    }
}
