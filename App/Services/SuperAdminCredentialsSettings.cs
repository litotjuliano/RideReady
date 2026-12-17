namespace RideReady.Services
{
    /// <summary>The owner's Super Admin login (SuperAdmin__Username / SuperAdmin__Password). Empty values keep the area locked.</summary>
    public class SuperAdminCredentialsSettings
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}
