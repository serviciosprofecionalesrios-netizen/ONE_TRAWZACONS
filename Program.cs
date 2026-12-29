using ITServiceDeskApp.Data;
using ITServiceDeskApp.Models;
using ITServiceDeskApp.Services;
using ITServiceDeskApp.Services.Interfaces;
using ITServiceDeskApp.Security;
using System.Data.Common;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

// The existing SQL Server model stores DateTime without timezone information
// and the application contains both local and UTC values. Keep that established
// behavior when Npgsql writes to PostgreSQL's timestamp-without-time-zone columns.
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();
builder.WebHost.ConfigureKestrel(options =>
{
    // Avoid 400 responses when the browser sends large localhost cookie headers.
    options.Limits.MaxRequestHeadersTotalSize = 128 * 1024;
});

builder.Services.AddScoped<AccessProfileAuthorizationFilter>();
builder.Services.AddScoped<AdditionalMaintenanceScopeFilter>();
builder.Services.AddScoped<AuditTrailFilter>();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddScoped<SiteActivityRecorder>();
builder.Services.AddScoped<SiteActivityFilter>();
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.AddService<AccessProfileAuthorizationFilter>();
    options.Filters.AddService<AdditionalMaintenanceScopeFilter>();
    options.Filters.AddService<AuditTrailFilter>();
    options.Filters.AddService<SiteActivityFilter>();
});
builder.Services.AddHttpClient("PublishedInventory", client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddSingleton<PublishedInventoryService>();
builder.Services.AddSingleton<DriverScoreSourceService>();

var databaseProvider = builder.Configuration["Database:Provider"]?.Trim() ?? "SqlServer";
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "No se encontró la cadena de conexión 'DefaultConnection'. Revisa appsettings.json o variables de entorno.");
}

if (databaseProvider.Equals("Postgres", StringComparison.OrdinalIgnoreCase) ||
    databaseProvider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase))
{
    connectionString = NormalizePostgresConnectionString(connectionString);
    builder.Services.AddDbContext<ApplicationDbContext, PostgresApplicationDbContext>(options =>
        options.UseNpgsql(connectionString, postgresOptions =>
        {
            postgresOptions.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
            postgresOptions.CommandTimeout(30);
        }));
}
else if (databaseProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
{
    var envDbUser = Environment.GetEnvironmentVariable("DB_USER");
    var envDbPassword = Environment.GetEnvironmentVariable("DB_PASSWORD");
    var sqlAuthEnabled = builder.Configuration.GetValue<bool>("SqlAuth:Enabled");
    var selectedUser = !string.IsNullOrWhiteSpace(envDbUser)
        ? envDbUser
        : sqlAuthEnabled ? builder.Configuration["SqlAuth:UserId"] : null;
    var selectedPassword = !string.IsNullOrWhiteSpace(envDbPassword)
        ? envDbPassword
        : sqlAuthEnabled ? builder.Configuration["SqlAuth:Password"] : null;

    if (sqlAuthEnabled && (string.IsNullOrWhiteSpace(selectedUser) || string.IsNullOrWhiteSpace(selectedPassword)))
    {
        throw new InvalidOperationException(
            "SqlAuth está habilitado, pero faltan SqlAuth:UserId o SqlAuth:Password en la configuración.");
    }

    if (!string.IsNullOrWhiteSpace(selectedUser) && !string.IsNullOrWhiteSpace(selectedPassword))
    {
        var connBuilder = new SqlConnectionStringBuilder(connectionString)
        {
            IntegratedSecurity = false,
            UserID = selectedUser,
            Password = selectedPassword,
            Encrypt = true,
            TrustServerCertificate = builder.Environment.IsDevelopment()
        };
        connectionString = connBuilder.ConnectionString;
    }

    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseSqlServer(connectionString, sqlOptions =>
        {
            sqlOptions.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
            sqlOptions.CommandTimeout(30);
        }));
}
else
{
    throw new InvalidOperationException(
        $"Proveedor de base de datos no válido: '{databaseProvider}'. Usa 'SqlServer' o 'Postgres'.");
}

var dataProtectionPath = builder.Configuration["Storage:DataProtectionKeysPath"];
if (!string.IsNullOrWhiteSpace(dataProtectionPath))
{
    Directory.CreateDirectory(dataProtectionPath);
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionPath))
        .SetApplicationName("ITServiceDeskApp");
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IEmailNotificationService, EmailNotificationService>();
builder.Services.AddScoped<IWhatsAppNotificationService, WhatsAppNotificationService>();
builder.Services.AddSingleton<IOperacionesDashboardStore, OperacionesDashboardStore>();
builder.Services.AddScoped<IOperacionesSeguimientoStore, OperacionesSeguimientoStore>();
builder.Services.AddScoped<IOperacionesIngresoPersonalTraceStore, OperacionesIngresoPersonalTraceStore>();
builder.Services.AddScoped<IOperacionesIngresoPersonalRequestStore, OperacionesIngresoPersonalRequestStore>();
builder.Services.AddScoped<IOperacionesIngresoEquipoGondolaTraceStore, OperacionesIngresoEquipoGondolaTraceStore>();
builder.Services.AddScoped<IOperacionesIngresoEquipoGondolaRequestStore, OperacionesIngresoEquipoGondolaRequestStore>();
builder.Services.AddHttpClient("TwilioWhatsApp", client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
});

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization();

builder.Services.AddScoped<ITServiceDeskApp.Services.HsCalendarSource>();
builder.Services.AddSingleton<ITServiceDeskApp.Services.HsAlertInbox>();
builder.Services.AddHostedService<ITServiceDeskApp.Services.HsExpiryMonitor>();
var app = builder.Build();
var allowStartupWithoutDatabase = app.Environment.IsDevelopment();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");

    try
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        var hasher = services.GetRequiredService<IPasswordHasher<User>>();

        context.Database.Migrate();
        OperationalMasterCatalog.Seed(context);
        OperationalBreakdownCatalog.Seed(context);
        var holcimImport = HolcimMasterCatalog.Seed(context, logger);
        logger.LogInformation("Maestros Holcim: {Added} nuevos, {Linked} vinculados y {Ambiguous} por revisar.", holcimImport.Added, holcimImport.Linked, holcimImport.Ambiguous);

        var existingTechnicianNames = context.MaintenanceTechnicians
            .Select(x => x.FullName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var techniciansToAdd = MaintenanceTechnicianCatalog.InitialPersonnel
            .Where(person => !existingTechnicianNames.Contains(person.FullName))
            .Select(person => new MaintenanceTechnician
            {
                FullName = person.FullName,
                Category = person.Specialty,
                Shift = "Diurno",
                MaxActiveOrders = 4,
                PhoneNumber = person.PhoneNumber ?? "No registrado",
                EmergencyContactName = "No registrado",
                EmergencyRelationship = "No registrado",
                EmergencyContactPhone = "No registrado",
                IsAvailable = true,
                IsActive = true,
                Notes = $"Rol: {person.Role}. Especialidad: {person.Specialty}." +
                    (string.IsNullOrWhiteSpace(person.Email) ? string.Empty : $" Correo: {person.Email}"),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            })
            .ToList();
        if (techniciansToAdd.Count > 0)
        {
            context.MaintenanceTechnicians.AddRange(techniciansToAdd);
            context.SaveChanges();
        }

        var bootstrapEmail = builder.Configuration["BootstrapAdmin:Email"]?.Trim().ToLowerInvariant()
            ?? "admin@trawzacons.com";
        var bootstrapPassword = builder.Configuration["BootstrapAdmin:Password"];
        var resetExistingAdminPassword = builder.Configuration.GetValue<bool>("BootstrapAdmin:ResetExistingPassword");

        var admin = context.Users.FirstOrDefault(u => u.Email == bootstrapEmail);
        if (admin == null)
        {
            admin = new User
            {
                FullName = "Administrador",
                Email = bootstrapEmail,
                Role = UserRole.Administrator,
                Department = "IT",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            if (string.IsNullOrWhiteSpace(bootstrapPassword))
            {
                if (!app.Environment.IsDevelopment())
                {
                    throw new InvalidOperationException(
                        "Falta BootstrapAdmin__Password para crear el primer administrador.");
                }

                bootstrapPassword = "Admin123*";
            }

            admin.PasswordHash = hasher.HashPassword(admin, bootstrapPassword);

            context.Users.Add(admin);
            context.SaveChanges();
        }
        else if (resetExistingAdminPassword)
        {
            if (string.IsNullOrWhiteSpace(bootstrapPassword))
            {
                throw new InvalidOperationException(
                    "Falta BootstrapAdmin__Password para restablecer la contraseña del administrador.");
            }

            var verification = hasher.VerifyHashedPassword(admin, admin.PasswordHash, bootstrapPassword);
            if (verification == PasswordVerificationResult.Failed)
            {
                admin.PasswordHash = hasher.HashPassword(admin, bootstrapPassword);
                admin.IsActive = true;
                context.SaveChanges();
                logger.LogInformation("Se restableció la contraseña del administrador configurado.");
            }
        }
    }
    catch (DbException ex)
    {
        logger.LogError(ex,
            "Error al conectar con {DatabaseProvider}. Verifica credenciales, red y cadena de conexión.",
            databaseProvider);
        if (!allowStartupWithoutDatabase)
        {
            Environment.ExitCode = 1;
            return;
        }

        logger.LogWarning("La aplicación continuará en Development sin inicializar la base de datos.");
    }
}

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", async (ApplicationDbContext database, CancellationToken cancellationToken) =>
    await database.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new { status = "ok", database = "connected" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Operaciones}/{action=Dashboard}/{id?}");

app.Run();

static string NormalizePostgresConnectionString(string value)
{
    if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
        (uri.Scheme != "postgres" && uri.Scheme != "postgresql"))
    {
        return value;
    }

    var credentials = uri.UserInfo.Split(':', 2);
    if (credentials.Length != 2)
    {
        throw new InvalidOperationException("La URL de PostgreSQL no contiene usuario y contraseña.");
    }

    var connectionBuilder = new Npgsql.NpgsqlConnectionStringBuilder
    {
        Host = uri.Host,
        Port = uri.IsDefaultPort ? 5432 : uri.Port,
        Database = uri.AbsolutePath.TrimStart('/'),
        Username = Uri.UnescapeDataString(credentials[0]),
        Password = Uri.UnescapeDataString(credentials[1]),
        SslMode = Npgsql.SslMode.Prefer,
        Pooling = true,
        MaxPoolSize = 20,
        Timeout = 15
    };

    return connectionBuilder.ConnectionString;
}






