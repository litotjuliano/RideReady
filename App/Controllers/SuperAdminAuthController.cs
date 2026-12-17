using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RideReady.Services;
using RideReady.ViewModels;

namespace RideReady.Controllers
{
    public class SuperAdminAuthController : Controller
    {
        private readonly SuperAdminCredentialsSettings _credentials;

        public SuperAdminAuthController(IOptions<SuperAdminCredentialsSettings> credentials)
        {
            _credentials = credentials.Value;
        }

        [HttpGet]
        public IActionResult Login() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(AdminLoginViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            if (!CredentialsMatch(_credentials, model.Username, model.Password))
            {
                ModelState.AddModelError(string.Empty, "Invalid username or password");
                return View(model);
            }

            var identity = new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Name, model.Username) },
                CookieAuthenticationDefaults.AuthenticationScheme);

            await HttpContext.SignInAsync("SuperAdminAuth", new ClaimsPrincipal(identity));
            return RedirectToAction("Settings", "SuperAdmin");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(AuthenticationSchemes = "SuperAdminAuth")]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync("SuperAdminAuth");
            return RedirectToAction(nameof(Login));
        }

        /// <summary>Never true while either configured value is empty, so an unconfigured area cannot be signed into.</summary>
        internal static bool CredentialsMatch(SuperAdminCredentialsSettings configured, string username, string password)
        {
            if (string.IsNullOrEmpty(configured.Username) || string.IsNullOrEmpty(configured.Password)) return false;

            // Hash both sides first so the comparison is fixed-length and constant-time.
            var userOk = CryptographicOperations.FixedTimeEquals(Hash(configured.Username), Hash(username));
            var passOk = CryptographicOperations.FixedTimeEquals(Hash(configured.Password), Hash(password));
            return userOk & passOk;
        }

        private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
    }
}
