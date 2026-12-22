using RideReady.Services;
using Xunit;

namespace RideReady.Tests.Services
{
    public class WhatsAppSettingsValidatorTests
    {
        private static WhatsAppSettings CompleteFacebook() => new()
        {
            Provider = WhatsAppProviders.Facebook,
            ApiUrl = "https://graph.facebook.com/v18.0",
            PhoneNumberId = "123",
            AccessToken = "token",
        };

        private static WhatsAppSettings CompleteTwilio() => new()
        {
            Provider = WhatsAppProviders.Twilio,
            TwilioAccountSid = "ACabc",
            TwilioAuthToken = "token",
            TwilioFromNumber = "+60123456789",
        };

        [Fact]
        public void CompleteFacebook_HasNoErrors() => Assert.Empty(WhatsAppSettingsValidator.Validate(CompleteFacebook()));

        [Fact]
        public void CompleteTwilio_HasNoErrors() => Assert.Empty(WhatsAppSettingsValidator.Validate(CompleteTwilio()));

        [Fact]
        public void Facebook_MissingToken_Errors()
        {
            var s = CompleteFacebook();
            s.AccessToken = "";

            Assert.Contains(WhatsAppSettingsValidator.Validate(s), e => e.Contains("access token", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void Twilio_MissingSid_Errors()
        {
            var s = CompleteTwilio();
            s.TwilioAccountSid = " ";

            Assert.Contains(WhatsAppSettingsValidator.Validate(s), e => e.Contains("Account SID", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void InactiveProviderIncomplete_IsAllowed()
        {
            var s = CompleteFacebook(); // Twilio fields are all empty

            Assert.Empty(WhatsAppSettingsValidator.Validate(s));
        }

        [Fact]
        public void UnknownProvider_Errors()
        {
            var s = CompleteFacebook();
            s.Provider = "Other";

            Assert.NotEmpty(WhatsAppSettingsValidator.Validate(s));
        }

        [Fact]
        public void OverlongValue_Errors()
        {
            var s = CompleteFacebook();
            s.OperatorPhone = new string('1', 501);

            Assert.NotEmpty(WhatsAppSettingsValidator.Validate(s));
        }
    }
}
