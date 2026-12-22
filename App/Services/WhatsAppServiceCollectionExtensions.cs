using Microsoft.Extensions.Options;

namespace RideReady.Services
{
    public static class WhatsAppServiceCollectionExtensions
    {
        /// <summary>
        /// Registers both WhatsApp senders. <see cref="WhatsAppSettings"/> is read per request: configuration first, then the
        /// database row saved from Super Admin (so a provider switch applies to the next message without a restart).
        /// <see cref="IWhatsAppSender"/> resolves to the sender of the active provider.
        /// </summary>
        public static IServiceCollection AddWhatsAppProviders(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<WhatsAppSettings>(configuration.GetSection("WhatsAppSettings"));
            services.AddScoped<WhatsAppSettingsStore>();
            services.AddScoped<IConfigureOptions<WhatsAppSettings>, DbWhatsAppSettingsSetup>();
            // Replaces the singleton IOptions so consumers see the per-request snapshot.
            services.AddScoped<IOptions<WhatsAppSettings>>(sp => sp.GetRequiredService<IOptionsSnapshot<WhatsAppSettings>>());

            services.AddHttpClient<WhatsAppCloudApiSender>();
            services.AddHttpClient<TwilioWhatsAppSender>();
            services.AddScoped<IWhatsAppSender>(sp =>
                sp.GetRequiredService<IOptions<WhatsAppSettings>>().Value.Provider == WhatsAppProviders.Twilio
                    ? sp.GetRequiredService<TwilioWhatsAppSender>()
                    : sp.GetRequiredService<WhatsAppCloudApiSender>());
            return services;
        }
    }
}
