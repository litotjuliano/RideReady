using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RideReady.Data;
using RideReady.Services;
using Xunit;

namespace RideReady.Tests.Services
{
    public class WhatsAppProviderSelectionTests
    {
        private static ServiceProvider Build(string dbName, Dictionary<string, string?>? config = null)
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(config ?? new()).Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<RideReadyDbContext>(o => o.UseInMemoryDatabase(dbName));
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            services.AddWhatsAppProviders(configuration);
            return services.BuildServiceProvider();
        }

        private static async Task SaveAsync(ServiceProvider root, Action<WhatsAppSettings> edit)
        {
            using var scope = root.CreateScope();
            var settings = new WhatsAppSettings();
            edit(settings);
            await scope.ServiceProvider.GetRequiredService<WhatsAppSettingsStore>().SaveAsync(settings);
        }

        [Fact]
        public void NoRow_UsesConfigurationAndFacebookSender()
        {
            using var root = Build(Guid.NewGuid().ToString(), new() { ["WhatsAppSettings:OperatorPhone"] = "0192462592" });
            using var scope = root.CreateScope();

            Assert.Equal("0192462592", scope.ServiceProvider.GetRequiredService<IOptions<WhatsAppSettings>>().Value.OperatorPhone);
            Assert.IsType<WhatsAppCloudApiSender>(scope.ServiceProvider.GetRequiredService<IWhatsAppSender>());
        }

        [Fact]
        public async Task RowWithTwilio_ResolvesTwilioSender()
        {
            using var root = Build(Guid.NewGuid().ToString());
            await SaveAsync(root, s => s.Provider = WhatsAppProviders.Twilio);
            using var scope = root.CreateScope();

            Assert.IsType<TwilioWhatsAppSender>(scope.ServiceProvider.GetRequiredService<IWhatsAppSender>());
        }

        [Fact]
        public async Task ChangingTheRow_TakesEffectInNextScopeWithoutRestart()
        {
            using var root = Build(Guid.NewGuid().ToString());
            await SaveAsync(root, s => s.Provider = WhatsAppProviders.Facebook);
            using (var first = root.CreateScope())
            {
                Assert.IsType<WhatsAppCloudApiSender>(first.ServiceProvider.GetRequiredService<IWhatsAppSender>());
            }

            await SaveAsync(root, s => s.Provider = WhatsAppProviders.Twilio);

            using var next = root.CreateScope();
            Assert.Equal(WhatsAppProviders.Twilio, next.ServiceProvider.GetRequiredService<IOptions<WhatsAppSettings>>().Value.Provider);
            Assert.IsType<TwilioWhatsAppSender>(next.ServiceProvider.GetRequiredService<IWhatsAppSender>());
        }

        [Fact]
        public async Task OperatorPhoneFromRow_OverridesConfiguration()
        {
            using var root = Build(Guid.NewGuid().ToString(), new() { ["WhatsAppSettings:OperatorPhone"] = "0192462592" });
            await SaveAsync(root, s => s.OperatorPhone = "0111111111");
            using var scope = root.CreateScope();

            Assert.Equal("0111111111", scope.ServiceProvider.GetRequiredService<IOptions<WhatsAppSettings>>().Value.OperatorPhone);
        }
    }
}
