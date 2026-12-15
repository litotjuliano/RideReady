using Microsoft.Extensions.Options;
using RideReady.Data;
using RideReady.Jobs;
using RideReady.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using Quartz;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews(options =>
{
    // Plain-words messages for values that can't even be read (for example text typed into a number box),
    // in the same voice as the validation messages on the forms.
    var messages = options.ModelBindingMessageProvider;
    messages.SetValueIsInvalidAccessor(_ => "That doesn't look right. Please check it and try again.");
    messages.SetAttemptedValueIsInvalidAccessor((_, field) => $"Please check the {field.ToLowerInvariant()}.");
    messages.SetValueMustBeANumberAccessor(field => $"Please enter the {field.ToLowerInvariant()} as a number.");
    messages.SetValueMustNotBeNullAccessor(_ => "Please fill in this field.");
    messages.SetMissingBindRequiredValueAccessor(field => $"Please fill in the {field.ToLowerInvariant()}.");
    messages.SetMissingKeyOrValueAccessor(() => "Please fill in this field.");
});

// Persist data-protection keys (antiforgery tokens, auth cookies) across container restarts/deploys.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrEmpty(keysPath))
{
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// Configure DbContext with PostgreSQL
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<RideReadyDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddMemoryCache();
builder.Services.Configure<GoogleMapsSettings>(builder.Configuration.GetSection("GoogleMapsSettings"));
builder.Services.AddHttpClient<GoogleMapsLocationService>(client =>
{
    // GetQuoteAsync (and CreateBookingAsync's transaction) waits on this call;
    // bound how long a slow/hung Directions API response can block it.
    client.Timeout = TimeSpan.FromSeconds(10);
});

// Register booking services
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<ILocationService>(sp => sp.GetRequiredService<GoogleMapsLocationService>());
builder.Services.AddScoped<IDriverAssignmentService, DriverAssignmentService>();
builder.Services.AddScoped<IDriverAvailabilityService, DriverAvailabilityService>();
builder.Services.AddScoped<IDriverPortalService, DriverPortalService>();

// Register notification services (Email, WhatsApp, Google Calendar)
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("EmailSettings"));
builder.Services.Configure<GoogleCalendarSettings>(builder.Configuration.GetSection("GoogleCalendarSettings"));

builder.Services.AddWhatsAppProviders(builder.Configuration);
builder.Services.AddHttpClient<ITemplateCopyService, TemplateCopyService>();
builder.Services.AddHttpClient<ITwilioApprovalStatusService, TwilioApprovalStatusService>();
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<ICalendarSyncService, GoogleCalendarSyncService>();
builder.Services.AddScoped<INotificationService, NotificationService>();

// Register Quartz background jobs (notification retries, unassigned-booking reminders, no-show detection)
builder.Services.AddQuartz(q =>
{
    var retryKey = new JobKey("NotificationRetryJob");
    q.AddJob<NotificationRetryJob>(opts => opts.WithIdentity(retryKey));
    q.AddTrigger(opts => opts
        .ForJob(retryKey)
        .WithIdentity("NotificationRetryJob-trigger")
        .WithSimpleSchedule(s => s.WithIntervalInMinutes(5).RepeatForever()));

    var reminderKey = new JobKey("ReminderEscalationJob");
    q.AddJob<ReminderEscalationJob>(opts => opts.WithIdentity(reminderKey));
    q.AddTrigger(opts => opts
        .ForJob(reminderKey)
        .WithIdentity("ReminderEscalationJob-trigger")
        .WithSimpleSchedule(s => s.WithIntervalInMinutes(5).RepeatForever()));

    var noShowKey = new JobKey("NoShowDetectionJob");
    q.AddJob<NoShowDetectionJob>(opts => opts.WithIdentity(noShowKey));
    q.AddTrigger(opts => opts
        .ForJob(noShowKey)
        .WithIdentity("NoShowDetectionJob-trigger")
        .WithSimpleSchedule(s => s.WithIntervalInMinutes(5).RepeatForever()));
});
builder.Services.AddQuartzHostedService(opts => opts.WaitForJobsToComplete = true);

builder.Services.Configure<AdminCredentialsSettings>(builder.Configuration.GetSection("AdminCredentials"));
builder.Services.Configure<SuperAdminCredentialsSettings>(builder.Configuration.GetSection("SuperAdmin"));

// Signed sign-in links in the admin and driver messages (see MagicLinkService). App:PublicBaseUrl is the site address.
builder.Services.Configure<AppSettings>(builder.Configuration.GetSection("App"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(LinkSigningKey.LoadOrCreate(builder.Configuration["DataProtection:KeysPath"]));
builder.Services.AddSingleton<IMagicLinkService, MagicLinkService>();

builder.Services.AddAuthentication()
    .AddCookie("AdminAuth", options =>
    {
        options.Cookie.Name = "RideReady.AdminAuth";
        options.LoginPath = "/AdminAuth/Login";
        options.AccessDeniedPath = "/AdminAuth/Login";
    })
    .AddCookie("SuperAdminAuth", options =>
    {
        options.Cookie.Name = "RideReady.SuperAdminAuth";
        options.LoginPath = "/SuperAdminAuth/Login";
        options.AccessDeniedPath = "/SuperAdminAuth/Login";
    })
    .AddCookie("DriverAuth", options =>
    {
        options.Cookie.Name = "RideReady.DriverAuth";
        options.LoginPath = "/DriverAuth/Login";
        options.AccessDeniedPath = "/DriverAuth/Login";
    });
builder.Services.AddAuthorization();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<RideReadyDbContext>();

var app = builder.Build();

// Apply pending EF Core migrations automatically on startup.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<RideReadyDbContext>();
    await db.Database.MigrateAsync();

    // First run only: copy the WhatsApp values from the environment into the database (Facebook stays active); after that Super Admin owns them.
    await scope.ServiceProvider.GetRequiredService<WhatsAppSettingsStore>()
        .SeedIfEmptyAsync(scope.ServiceProvider.GetRequiredService<IOptions<WhatsAppSettings>>().Value);
}

// Behind the droplet's nginx TLS proxy: trust X-Forwarded-Proto/For so the app sees https.
var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
forwardedHeaders.KnownNetworks.Clear();
forwardedHeaders.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeaders);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
