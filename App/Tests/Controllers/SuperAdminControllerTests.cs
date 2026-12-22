using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RideReady.Controllers;
using RideReady.Data;
using RideReady.Services;
using RideReady.Tests.Services;
using RideReady.ViewModels;
using Xunit;

namespace RideReady.Tests.Controllers
{
    public class SuperAdminControllerTests
    {
        private static WhatsAppSettings SavedFacebook() => new()
        {
            Provider = WhatsAppProviders.Facebook,
            ApiUrl = "https://graph.facebook.com/v18.0",
            PhoneNumberId = "123",
            AccessToken = "meta-secret",
            OperatorPhone = "0192462592",
            TwilioAccountSid = "ACabc",
            TwilioAuthToken = "twilio-secret",
            TwilioFromNumber = "+60123456789",
        };

        private sealed record Harness(
            SuperAdminController Controller, Func<WhatsAppSettingsStore> NewStore, RecordingHttpHandler Twilio, RecordingHttpHandler Facebook);

        private static async Task<Harness> BuildAsync(WhatsAppSettings? saved = null, HttpStatusCode twilioStatus = HttpStatusCode.Created, string twilioBody = "{\"sid\":\"SM1\"}", ITemplateCopyService? copier = null, ITwilioApprovalStatusService? statusService = null)
        {
            var db = Guid.NewGuid().ToString();
            var protection = new EphemeralDataProtectionProvider();
            RideReadyDbContext NewContext() => new(new DbContextOptionsBuilder<RideReadyDbContext>().UseInMemoryDatabase(db).Options);
            WhatsAppSettingsStore NewStore() => new(NewContext(), protection);

            saved ??= SavedFacebook();
            await NewStore().SaveAsync(saved);

            var twilio = new RecordingHttpHandler(twilioBody, twilioStatus);
            var facebook = new RecordingHttpHandler("{\"messages\":[{\"id\":\"wamid.1\"}]}");
            var options = Options.Create(saved);
            var controller = new SuperAdminController(
                NewStore(),
                new WhatsAppCloudApiSender(new HttpClient(facebook), options),
                new TwilioWhatsAppSender(new HttpClient(twilio), options),
                copier ?? new FakeTemplateCopyService(),
                statusService ?? new FakeStatusService())
            {
                TempData = new TempDataDictionary(new Microsoft.AspNetCore.Http.DefaultHttpContext(), new NullTempDataProvider())
            };
            return new Harness(controller, NewStore, twilio, facebook);
        }

        private static WhatsAppSettingsViewModel PostedFromSaved(Action<WhatsAppSettingsViewModel>? edit = null)
        {
            var vm = WhatsAppSettingsViewModel.From(SavedFacebook());
            vm.AccessToken = "";
            vm.TwilioAuthToken = "";
            edit?.Invoke(vm);
            return vm;
        }

        [Fact]
        public async Task Get_NeverReturnsSecrets()
        {
            var h = await BuildAsync();

            var model = Assert.IsType<WhatsAppSettingsViewModel>(Assert.IsType<ViewResult>(await h.Controller.Settings()).Model);

            Assert.Equal("", model.AccessToken);
            Assert.Equal("", model.TwilioAuthToken);
            Assert.True(model.HasAccessToken);
            Assert.True(model.HasAuthToken);
            Assert.Equal("ACabc", model.TwilioAccountSid);
        }

        [Fact]
        public async Task Post_IncompleteActiveProvider_ModelStateError_NothingSaved()
        {
            var h = await BuildAsync();
            var vm = PostedFromSaved(m => { m.Provider = WhatsAppProviders.Twilio; m.TwilioAccountSid = ""; });

            var result = await h.Controller.Settings(vm);

            Assert.IsType<ViewResult>(result);
            Assert.False(h.Controller.ModelState.IsValid);
            Assert.Equal(WhatsAppProviders.Facebook, (await h.NewStore().LoadAsync())!.Provider);
        }

        [Fact]
        public async Task Post_BlankTokens_KeepsStoredTokens()
        {
            var h = await BuildAsync();

            var result = await h.Controller.Settings(PostedFromSaved(m => m.OperatorPhone = "0111111111"));

            Assert.IsType<RedirectToActionResult>(result);
            var loaded = (await h.NewStore().LoadAsync())!;
            Assert.Equal("meta-secret", loaded.AccessToken);
            Assert.Equal("twilio-secret", loaded.TwilioAuthToken);
            Assert.Equal("0111111111", loaded.OperatorPhone);
        }

        // MVC binds an empty input to null, and the page reads .Length on these when it redraws.
        [Fact]
        public async Task Post_Refused_WithEmptyInputsBoundAsNull_ReturnsModelThePageCanRender()
        {
            var h = await BuildAsync();
            var vm = PostedFromSaved(m =>
            {
                m.Provider = WhatsAppProviders.Twilio;
                m.TwilioAccountSid = null!;
                m.TwilioTemplateContentSid = null!;
                m.TwilioDriverDetailsContentSid = null!;
            });

            var model = Assert.IsType<WhatsAppSettingsViewModel>(Assert.IsType<ViewResult>(await h.Controller.Settings(vm)).Model);

            Assert.Equal("", model.TwilioTemplateContentSid);
            Assert.Equal("", model.TwilioDriverDetailsContentSid);
            Assert.Equal("", model.AccessToken);
            Assert.True(model.HasAccessToken);
        }

        [Fact]
        public async Task Post_TamperedProvider_Refused()
        {
            var h = await BuildAsync();

            var result = await h.Controller.Settings(PostedFromSaved(m => m.Provider = "Other"));

            Assert.IsType<ViewResult>(result);
            Assert.Equal(WhatsAppProviders.Facebook, (await h.NewStore().LoadAsync())!.Provider);
        }

        [Fact]
        public async Task Post_Valid_SavesSwitchAndRedirectsWithSuccessMessage()
        {
            var h = await BuildAsync();

            var result = await h.Controller.Settings(PostedFromSaved(m => m.Provider = WhatsAppProviders.Twilio));

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal(nameof(SuperAdminController.Settings), redirect.ActionName);
            Assert.NotNull(h.Controller.TempData["SuccessMessage"]);
            Assert.Equal(WhatsAppProviders.Twilio, (await h.NewStore().LoadAsync())!.Provider);
        }

        [Fact]
        public async Task SendTest_Twilio_PostsToTwilioWithSavedSettings()
        {
            var h = await BuildAsync();

            await h.Controller.SendTest(WhatsAppProviders.Twilio, "0123456789");

            var request = Assert.Single(h.Twilio.Requests).Request;
            Assert.Equal("api.twilio.com", request.RequestUri!.Host);
            Assert.Empty(h.Facebook.Requests);
            Assert.NotNull(h.Controller.TempData["SuccessMessage"]);
        }

        [Fact]
        public async Task SendTest_ProviderError_ShowsErrorTextInTempData()
        {
            var h = await BuildAsync(twilioStatus: HttpStatusCode.BadRequest, twilioBody: "{\"message\":\"Invalid From\"}");

            await h.Controller.SendTest(WhatsAppProviders.Twilio, "0123456789");

            Assert.Contains("Invalid From", (string)h.Controller.TempData["ErrorMessage"]!);
        }

        private sealed class FakeTemplateCopyService : ITemplateCopyService
        {
            public List<TemplateCopyResult> Results { get; } = new();
            public WhatsAppSettings? Received { get; private set; }

            public Task<IReadOnlyList<TemplateCopyResult>> CopyFromFacebookAsync(WhatsAppSettings settings, CancellationToken ct = default)
            {
                Received = settings;
                return Task.FromResult<IReadOnlyList<TemplateCopyResult>>(Results);
            }
        }

        private sealed class FakeStatusService : ITwilioApprovalStatusService
        {
            public Func<string, TwilioApprovalStatus> Respond { get; set; } = sid => new("approved", null);

            public Task<TwilioApprovalStatus> GetAsync(WhatsAppSettings settings, string contentSid, CancellationToken ct = default) =>
                Task.FromResult(string.IsNullOrWhiteSpace(contentSid) ? new TwilioApprovalStatus("not-set", null) : Respond(contentSid));
        }

        private static WhatsAppSettings SavedTwilioWithSids() => new()
        {
            Provider = WhatsAppProviders.Twilio,
            TwilioAccountSid = "ACabc", TwilioAuthToken = "tok", TwilioFromNumber = "+60123456789",
            TwilioTemplateContentSid = "HXmain", TwilioDriverDetailsContentSid = "HXdriver",
        };

        [Fact]
        public async Task Get_ShowsStatusOfEachContentSid_AndWarnsWhenTwilioIsActiveAndOneIsNotApproved()
        {
            var status = new FakeStatusService { Respond = sid => sid == "HXmain" ? new("approved", null) : new("pending", null) };
            var h = await BuildAsync(SavedTwilioWithSids(), statusService: status);

            var model = Assert.IsType<WhatsAppSettingsViewModel>(Assert.IsType<ViewResult>(await h.Controller.Settings()).Model);

            Assert.Equal("approved", model.MainStatus.Status);
            Assert.Equal("pending", model.DriverDetailsStatus.Status);
            Assert.True(model.ShowApprovalWarning);
        }

        [Fact]
        public async Task Get_WhenFacebookIsActive_NoApprovalWarningEvenIfPending()
        {
            var saved = SavedTwilioWithSids();
            saved.Provider = WhatsAppProviders.Facebook;
            saved.ApiUrl = "https://graph.facebook.com/v18.0";
            var status = new FakeStatusService { Respond = _ => new("pending", null) };
            var h = await BuildAsync(saved, statusService: status);

            var model = Assert.IsType<WhatsAppSettingsViewModel>(Assert.IsType<ViewResult>(await h.Controller.Settings()).Model);

            Assert.False(model.ShowApprovalWarning);
        }

        [Fact]
        public async Task Get_WhenStatusServiceUnavailable_StillReturnsViewWithoutWarning()
        {
            var status = new FakeStatusService { Respond = _ => new("unavailable", "Twilio is down") };
            var h = await BuildAsync(SavedTwilioWithSids(), statusService: status);

            var model = Assert.IsType<WhatsAppSettingsViewModel>(Assert.IsType<ViewResult>(await h.Controller.Settings()).Model);

            Assert.Equal("unavailable", model.MainStatus.Status);
            Assert.False(model.ShowApprovalWarning);
        }

        [Fact]
        public async Task CopyTemplates_SavesReturnedSidsAndKeepsOtherSettings()
        {
            var copier = new FakeTemplateCopyService();
            copier.Results.Add(new("Main", "booking_update", "Copied", "ok", "HXmain"));
            copier.Results.Add(new("DriverDetails", "driver_details", "Created", "approval failed", "HXdriver"));
            var h = await BuildAsync(copier: copier);

            var result = await h.Controller.CopyTemplates();

            Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("meta-secret", copier.Received!.AccessToken); // the copy runs with the saved (decrypted) settings
            var loaded = (await h.NewStore().LoadAsync())!;
            Assert.Equal("HXmain", loaded.TwilioTemplateContentSid);
            Assert.Equal("HXdriver", loaded.TwilioDriverDetailsContentSid);
            Assert.Equal("0192462592", loaded.OperatorPhone);
            Assert.Equal("twilio-secret", loaded.TwilioAuthToken);
            Assert.Contains("booking_update", (string)h.Controller.TempData["CopyResults"]!);
        }

        [Fact]
        public async Task CopyTemplates_NotCopiedResults_ChangeNothing()
        {
            var copier = new FakeTemplateCopyService();
            copier.Results.Add(new("Main", "booking_update", "NotCopied", "not approved", null));
            var h = await BuildAsync(copier: copier);

            await h.Controller.CopyTemplates();

            Assert.Equal("", (await h.NewStore().LoadAsync())!.TwilioTemplateContentSid);
        }

        [Fact]
        public async Task SendTest_EmptyPhone_SendsNothing()
        {
            var h = await BuildAsync();

            await h.Controller.SendTest(WhatsAppProviders.Twilio, "  ");

            Assert.Empty(h.Twilio.Requests);
            Assert.NotNull(h.Controller.TempData["ErrorMessage"]);
        }
    }
}
