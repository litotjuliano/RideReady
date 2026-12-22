using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using RideReady.Data;
using RideReady.Models;

namespace RideReady.Services
{
    /// <summary>Reads and writes the WhatsApp provider settings row; tokens are encrypted with Data Protection.</summary>
    public class WhatsAppSettingsStore
    {
        private readonly RideReadyDbContext _context;
        private readonly IDataProtector _protector;

        public WhatsAppSettingsStore(RideReadyDbContext context, IDataProtectionProvider protection)
        {
            _context = context;
            _protector = protection.CreateProtector("RideReady.WhatsAppSettings");
        }

        /// <summary>Null when nothing has been saved yet. Tokens come back empty if they can no longer be decrypted (keys lost).</summary>
        public async Task<WhatsAppSettings?> LoadAsync()
        {
            var row = await _context.WhatsAppProviderSettings.AsNoTracking().FirstOrDefaultAsync(r => r.Id == 1);
            return row == null ? null : new WhatsAppSettings
            {
                Provider = row.ActiveProvider,
                ApiUrl = row.ApiUrl,
                PhoneNumberId = row.PhoneNumberId,
                BusinessAccountId = row.BusinessAccountId,
                AccessToken = Unprotect(row.AccessTokenProtected),
                TemplateName = row.TemplateName,
                TemplateLanguage = row.TemplateLanguage,
                DriverDetailsTemplateName = row.DriverDetailsTemplateName,
                OperatorPhone = row.OperatorPhone,
                TwilioAccountSid = row.TwilioAccountSid,
                TwilioAuthToken = Unprotect(row.TwilioAuthTokenProtected),
                TwilioFromNumber = row.TwilioFromNumber,
                TwilioTemplateContentSid = row.TwilioTemplateContentSid,
                TwilioDriverDetailsContentSid = row.TwilioDriverDetailsContentSid,
            };
        }

        /// <summary>Saves the settings; an empty AccessToken or TwilioAuthToken keeps the stored one.</summary>
        public async Task SaveAsync(WhatsAppSettings s)
        {
            var row = await _context.WhatsAppProviderSettings.FirstOrDefaultAsync(r => r.Id == 1);
            if (row == null)
            {
                row = new WhatsAppProviderSetting { Id = 1 };
                _context.WhatsAppProviderSettings.Add(row);
            }

            row.ActiveProvider = s.Provider;
            row.ApiUrl = s.ApiUrl;
            row.PhoneNumberId = s.PhoneNumberId;
            row.BusinessAccountId = s.BusinessAccountId;
            if (!string.IsNullOrEmpty(s.AccessToken)) row.AccessTokenProtected = _protector.Protect(s.AccessToken);
            row.TemplateName = s.TemplateName;
            row.TemplateLanguage = s.TemplateLanguage;
            row.DriverDetailsTemplateName = s.DriverDetailsTemplateName;
            row.OperatorPhone = s.OperatorPhone;
            row.TwilioAccountSid = s.TwilioAccountSid;
            if (!string.IsNullOrEmpty(s.TwilioAuthToken)) row.TwilioAuthTokenProtected = _protector.Protect(s.TwilioAuthToken);
            row.TwilioFromNumber = s.TwilioFromNumber;
            row.TwilioTemplateContentSid = s.TwilioTemplateContentSid;
            row.TwilioDriverDetailsContentSid = s.TwilioDriverDetailsContentSid;
            row.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
        }

        public async Task SeedIfEmptyAsync(WhatsAppSettings seed)
        {
            if (!await _context.WhatsAppProviderSettings.AnyAsync()) await SaveAsync(seed);
        }

        private string Unprotect(string protectedValue)
        {
            if (string.IsNullOrEmpty(protectedValue)) return string.Empty;
            try { return _protector.Unprotect(protectedValue); }
            catch (CryptographicException) { return string.Empty; }
        }
    }
}
