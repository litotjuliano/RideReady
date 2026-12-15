using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using RideReady.Controllers;
using RideReady.Services;
using Xunit;

namespace RideReady.Tests.Controllers
{
    public class SuperAdminAuthControllerTests
    {
        private static SuperAdminCredentialsSettings Creds(string user = "owner", string pass = "s3cret") =>
            new() { Username = user, Password = pass };

        [Fact]
        public void CredentialsMatch_WithCorrectValues_IsTrue() =>
            Assert.True(SuperAdminAuthController.CredentialsMatch(Creds(), "owner", "s3cret"));

        [Theory]
        [InlineData("owner", "wrong")]
        [InlineData("other", "s3cret")]
        [InlineData("OWNER", "s3cret")]
        public void CredentialsMatch_WithWrongValues_IsFalse(string user, string pass) =>
            Assert.False(SuperAdminAuthController.CredentialsMatch(Creds(), user, pass));

        [Fact]
        public void CredentialsMatch_ConfiguredEmpty_IsFalseEvenForEmptyInput() =>
            Assert.False(SuperAdminAuthController.CredentialsMatch(Creds("", ""), "", ""));

        [Theory]
        [InlineData("owner", "")]
        [InlineData("", "s3cret")]
        public void CredentialsMatch_OnlyOneValueConfigured_IsFalse(string user, string pass) =>
            Assert.False(SuperAdminAuthController.CredentialsMatch(Creds(user, pass), user, pass));

        // Same antiforgery reason as AdminAuthControllerTests: with several cookie schemes and no default,
        // Logout only works if the scheme is named on the action.
        [Fact]
        public void Logout_RequiresSuperAdminAuthScheme()
        {
            var attribute = typeof(SuperAdminAuthController).GetMethod(nameof(SuperAdminAuthController.Logout))!
                .GetCustomAttributes<AuthorizeAttribute>().SingleOrDefault();

            Assert.Equal("SuperAdminAuth", attribute?.AuthenticationSchemes);
        }

        [Fact]
        public void SuperAdminController_RequiresSuperAdminAuthScheme()
        {
            var attribute = typeof(SuperAdminController).GetCustomAttributes<AuthorizeAttribute>().SingleOrDefault();

            Assert.Equal("SuperAdminAuth", attribute?.AuthenticationSchemes);
        }

        [Fact]
        public void AdminController_UsesAdminAuthScheme_SoAnAdminCookieCannotOpenSuperAdmin()
        {
            var attribute = typeof(AdminController).GetCustomAttributes<AuthorizeAttribute>().SingleOrDefault();

            Assert.Equal("AdminAuth", attribute?.AuthenticationSchemes);
        }
    }
}
