namespace RideReady.Services
{
    public static class WhatsAppSettingsValidator
    {
        private const int MaxLength = 500;

        /// <summary>Error messages for settings that must not be saved; empty when they are fine. Only the active provider must be complete.</summary>
        public static IReadOnlyList<string> Validate(WhatsAppSettings s)
        {
            var errors = new List<string>();

            if (s.Provider != WhatsAppProviders.Facebook && s.Provider != WhatsAppProviders.Twilio)
            {
                errors.Add("Choose Facebook or Twilio.");
                return errors;
            }

            foreach (var property in typeof(WhatsAppSettings).GetProperties()
                         .Where(p => p.PropertyType == typeof(string) && p.CanWrite))
            {
                if (((string?)property.GetValue(s))?.Length > MaxLength)
                {
                    errors.Add($"{property.Name} is too long (maximum {MaxLength} characters).");
                }
            }

            if (s.Provider == WhatsAppProviders.Facebook)
            {
                Require(errors, s.ApiUrl, "Facebook needs the API URL.");
                Require(errors, s.PhoneNumberId, "Facebook needs the phone number ID.");
                Require(errors, s.AccessToken, "Facebook needs the access token.");
            }
            else
            {
                Require(errors, s.TwilioAccountSid, "Twilio needs the Account SID.");
                Require(errors, s.TwilioAuthToken, "Twilio needs the Auth token.");
                Require(errors, s.TwilioFromNumber, "Twilio needs the From number.");
            }

            return errors;
        }

        private static void Require(List<string> errors, string value, string message)
        {
            if (string.IsNullOrWhiteSpace(value)) errors.Add(message);
        }
    }
}
