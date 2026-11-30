using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Nova.Pages;

// Panel administrativo. El rol y el estado activo se verifican en cada solicitud
// (NovaSessionPolicy), por eso basta con exigir el rol admin.
[Authorize(Roles = "admin")]
public sealed class IndexModel : PageModel
{
    public void OnGet() { }
}
