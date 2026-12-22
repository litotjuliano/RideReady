using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using RideReady.Data;
using RideReady.Services;
using Xunit;

namespace RideReady.Tests.Services
{
    public class WhatsAppSettingsStoreTests
    {
        private static RideReadyDbContext NewContext(string dbName) =>
            new(new DbContextOptionsBuilder<RideReadyDbContext>().UseInMemoryDatabase(dbName).Options);

        private static WhatsAppSettings Full() => new()
        {
            Provider = WhatsAppProviders.Twilio,
            ApiUrl = "https://graph.facebook.com/v18.0",
            PhoneNumberId = "123",
            BusinessAccountId = "waba-9",
            AccessToken = "meta-secret",
            TemplateName = "booking_update",
            TemplateLanguage = "en_US",
            DriverDetailsTemplateName = "driver_details",
            OperatorPhone = "0192462592",
            TwilioAccountSid = "ACabc",
            TwilioAuthToken = "twilio-secret",
            TwilioFromNumber = "+60123456789",
            TwilioTemplateContentSid = "HX1",
            TwilioDriverDetailsContentSid = "HX2",
        };

        [Fact]
        public async Task SaveThenLoad_RoundTripsAllFields()
        {
            var db = Guid.NewGuid().ToString();
            var protection = new EphemeralDataProtectionProvider();
            await new WhatsAppSettingsStore(NewContext(db), protection).SaveAsync(Full());

            var loaded = await new WhatsAppSettingsStore(NewContext(db), protection).LoadAsync();

            Assert.NotNull(loaded);
            Assert.Equivalent(Full(), loaded, strict: true);
        }

        [Fact]
        public async Task Save_StoresTokensEncrypted()
        {
            var db = Guid.NewGuid().ToString();
            await new WhatsAppSettingsStore(NewContext(db), new EphemeralDataProtectionProvider()).SaveAsync(Full());

            var row = await NewContext(db).WhatsAppProviderSettings.SingleAsync();

            Assert.NotEmpty(row.AccessTokenProtected);
            Assert.DoesNotContain("meta-secret", row.AccessTokenProtected);
            Assert.NotEmpty(row.TwilioAuthTokenProtected);
            Assert.DoesNotContain("twilio-secret", row.TwilioAuthTokenProtected);
        }

        [Fact]
        public async Task Save_WithBlankTokens_KeepsStoredTokens()
        {
            var db = Guid.NewGuid().ToString();
            var protection = new EphemeralDataProtectionProvider();
            var store = new WhatsAppSettingsStore(NewContext(db), protection);
            await store.SaveAsync(Full());

            var edit = Full();
            edit.AccessToken = "";
            edit.TwilioAuthToken = "";
            edit.OperatorPhone = "0111111111";
            await new WhatsAppSettingsStore(NewContext(db), protection).SaveAsync(edit);

            var loaded = await new WhatsAppSettingsStore(NewContext(db), protection).LoadAsync();
            Assert.Equal("meta-secret", loaded!.AccessToken);
            Assert.Equal("twilio-secret", loaded.TwilioAuthToken);
            Assert.Equal("0111111111", loaded.OperatorPhone);
        }

        [Fact]
        public async Task SeedIfEmpty_InsertsOnce_SecondCallDoesNotOverwrite()
        {
            var db = Guid.NewGuid().ToString();
            var protection = new EphemeralDataProtectionProvider();
            await new WhatsAppSettingsStore(NewContext(db), protection).SeedIfEmptyAsync(Full());

            var other = Full();
            other.OperatorPhone = "999";
            await new WhatsAppSettingsStore(NewContext(db), protection).SeedIfEmptyAsync(other);

            var loaded = await new WhatsAppSettingsStore(NewContext(db), protection).LoadAsync();
            Assert.Equal("0192462592", loaded!.OperatorPhone);
            Assert.Equal(1, await NewContext(db).WhatsAppProviderSettings.CountAsync());
        }

        [Fact]
        public async Task Load_WithoutRow_ReturnsNull()
        {
            var store = new WhatsAppSettingsStore(NewContext(Guid.NewGuid().ToString()), new EphemeralDataProtectionProvider());

            Assert.Null(await store.LoadAsync());
        }

        [Fact]
        public async Task Load_WhenKeysChanged_ReturnsEmptyTokensAndOtherFields()
        {
            var db = Guid.NewGuid().ToString();
            await new WhatsAppSettingsStore(NewContext(db), new EphemeralDataProtectionProvider()).SaveAsync(Full());

            var loaded = await new WhatsAppSettingsStore(NewContext(db), new EphemeralDataProtectionProvider()).LoadAsync();

            Assert.NotNull(loaded);
            Assert.Equal("", loaded.AccessToken);
            Assert.Equal("", loaded.TwilioAuthToken);
            Assert.Equal("ACabc", loaded.TwilioAccountSid);
            Assert.Equal(WhatsAppProviders.Twilio, loaded.Provider);
        }
    }
}
