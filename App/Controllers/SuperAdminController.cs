using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RideReady.Controllers
{
    [Authorize(AuthenticationSchemes = "SuperAdminAuth")]
    public class SuperAdminController : Controller
    {
        public IActionResult Index() => RedirectToAction(nameof(Settings));

        public IActionResult Settings() => View();
    }
}
