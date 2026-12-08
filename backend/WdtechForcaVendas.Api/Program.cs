using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Integration;
using WdtechForcaVendas.Api.Security;

// Carrega .env.local na raiz do workspace (somente no servidor local; nunca enviado ao frontend ou Git)
LoadDotEnvIfPresent();

var builder = WebApplication.CreateBuilder(args);

// Suporte nativo a Serviço Windows
builder.Host.UseWindowsService(options =>
{
    options.ServiceName = "WDTECH Forca de Vendas API";
});

// Serilog estruturado (console + arquivo rotativo local)
var logsDir = Environment.GetEnvironmentVariable("WDTECH_LOGS_DIR")
    ?? Path.Combine(Directory.GetCurrentDirectory(), "logs");
Directory.CreateDirectory(logsDir);

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File(
        path: Path.Combine(logsDir, "wdtech-api-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30)
    .CreateLogger();

builder.Host.UseSerilog();

var localDbPath = Environment.GetEnvironmentVariable("WDTECH_LOCAL_DB")
    ?? builder.Configuration["App:LocalDatabasePath"]
    ?? Path.Combine(Directory.GetCurrentDirectory(), "local-data", "wdtech_local.db");

var (resolvedJwtSecret, resolvedEncKey) = LocalSecretKeyStore.ResolveOrGenerateKeys(localDbPath);

var appOptions = new AppOptions
{
    // Regra de segurança obrigatória: default FALSE até homologação com o Nereus
    ErpWriteEnabled = string.Equals(
        Environment.GetEnvironmentVariable("ERP_WRITE_ENABLED") ?? builder.Configuration["App:ErpWriteEnabled"],
        "true",
        StringComparison.OrdinalIgnoreCase),
    LocalDatabasePath = localDbPath,
    JwtSecret = resolvedJwtSecret,
    ConfigEncryptionKey = resolvedEncKey,
    NereusIntermediaryBaseUrl = Environment.GetEnvironmentVariable("NEREUS_INTERMEDIARY_URL")
        ?? builder.Configuration["App:NereusIntermediaryBaseUrl"]
        ?? string.Empty,
    NereusOrderPath = Environment.GetEnvironmentVariable("NEREUS_ORDER_PATH")
        ?? builder.Configuration["App:NereusOrderPath"]
        ?? DataSnapProtocolMapper.DefaultCallMethodPath,
    NereusDataSnapUsername = Environment.GetEnvironmentVariable("NEREUS_DATASNAP_USER")
        ?? builder.Configuration["App:NereusDataSnapUsername"]
        ?? string.Empty,
    NereusDataSnapPassword = Environment.GetEnvironmentVariable("NEREUS_DATASNAP_PASSWORD")
        ?? builder.Configuration["App:NereusDataSnapPassword"]
        ?? string.Empty,
    NereusAuthToken = Environment.GetEnvironmentVariable("NEREUS_AUTH_TOKEN")
        ?? builder.Configuration["App:NereusAuthToken"]
        ?? string.Empty,
    NereusTimeoutSeconds = int.TryParse(Environment.GetEnvironmentVariable("NEREUS_TIMEOUT_SECONDS"), out var ts) ? ts : 15,
    NereusMaxRetries = int.TryParse(Environment.GetEnvironmentVariable("NEREUS_MAX_RETRIES"), out var mr) ? mr : 2,
    NereusIdempotencyVerified = string.Equals(
        Environment.GetEnvironmentVariable("NEREUS_IDEMPOTENCY_VERIFIED") ?? builder.Configuration["App:NereusIdempotencyVerified"],
        "true",
        StringComparison.OrdinalIgnoreCase),
    AllowDevSeed = builder.Environment.IsDevelopment()
        || string.Equals(Environment.GetEnvironmentVariable("WDTECH_ALLOW_DEV_SEED") ?? builder.Configuration["App:AllowDevSeed"], "true", StringComparison.OrdinalIgnoreCase),
    SwaggerEnabled = builder.Environment.IsDevelopment()
        || string.Equals(Environment.GetEnvironmentVariable("SWAGGER_ENABLED") ?? builder.Configuration["App:SwaggerEnabled"], "true", StringComparison.OrdinalIgnoreCase),
    BackupRootPath = Environment.GetEnvironmentVariable("WDTECH_BACKUP_ROOT")
        ?? builder.Configuration["App:BackupRootPath"]
        ?? @"C:\WDTECH\ForcaVendas\Backups"
};

var initialErpConfig = new ErpConnectionConfig
{
    Host = Environment.GetEnvironmentVariable("PGHOST") ?? "localhost",
    Port = int.TryParse(Environment.GetEnvironmentVariable("PGPORT"), out var port) ? port : 5432,
    Database = Environment.GetEnvironmentVariable("PGDATABASE") ?? "ansg",
    Username = Environment.GetEnvironmentVariable("PGUSER") ?? "postgres",
    Password = Environment.GetEnvironmentVariable("PGPASSWORD") ?? string.Empty,
    EmpresaId = long.TryParse(Environment.GetEnvironmentVariable("WDTECH_EMPRESA_ID"), out var emp) ? emp : 1
};

builder.Services.AddSingleton(appOptions);
builder.Services.AddSingleton(initialErpConfig);
builder.Services.AddSingleton(new CredentialProtector(appOptions.ConfigEncryptionKey));
builder.Services.AddSingleton<OrderConcurrencyGuard>();
builder.Services.AddSingleton<LoginRateLimiter>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<LocalOperationalDb>();
builder.Services.AddHttpClient("NereusIntermediary");
builder.Services.AddSingleton<AnsgReadOnlyRepository>();
builder.Services.AddSingleton<AnsgClienteMaintenanceService>();
builder.Services.AddSingleton<IErpOrderConfirmationLookup>(sp => sp.GetRequiredService<AnsgReadOnlyRepository>());
builder.Services.AddSingleton<INereusIntegrationAdapter, NereusIntegrationAdapter>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = appOptions.JwtIssuer,
            ValidAudience = appOptions.JwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(appOptions.JwtSecret))
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = ctx =>
            {
                var principal = ctx.Principal;
                var id = principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? principal?.FindFirst("sub")?.Value;
                var stamp = principal?.FindFirst("credential_stamp")?.Value;
                var db = ctx.HttpContext.RequestServices.GetRequiredService<LocalOperationalDb>();
                var user = long.TryParse(id, out var userId) ? db.FindActiveUserById(userId) : null;
                if (user is null || stamp != JwtTokenService.CredentialStamp(user)
                    || principal?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value != user.Role
                    || principal?.FindFirst("id_emp")?.Value != user.IdEmp.ToString()
                    || principal?.FindFirst("id_ven")?.Value != user.IdVen.ToString())
                    ctx.Fail("Sessão revogada. Faça login novamente.");
                return Task.CompletedTask;
            },
            OnAuthenticationFailed = ctx =>
            {
                if (ctx.Exception is SecurityTokenExpiredException)
                {
                    ctx.HttpContext.Items["JwtExpired"] = true;
                }
                return Task.CompletedTask;
            },
            OnChallenge = async ctx =>
            {
                ctx.HandleResponse();
                var expired = ctx.HttpContext.Items.TryGetValue("JwtExpired", out var flag) && flag is true;
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                var payload = expired
                    ? new
                    {
                        code = "APP_SESSION_EXPIRED",
                        source = "APP_AUTH",
                        message = "Sua sessão no aplicativo expirou. Faça login novamente para acessar esta área."
                    }
                    : new
                    {
                        code = "APP_AUTH_REQUIRED",
                        source = "APP_AUTH",
                        message = "Autenticação do aplicativo necessária ou token JWT inválido. Faça login novamente."
                    };
                await ctx.Response.WriteAsJsonAsync(payload);
            },
            OnForbidden = async ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                await ctx.Response.WriteAsJsonAsync(new
                {
                    code = "APP_FORBIDDEN",
                    source = "APP_AUTH",
                    message = "Permissão insuficiente: esta operação administrativa exige perfil de Administrador."
                });
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "WDTECH Força de Vendas API",
        Version = "v1",
        Description = "API local .NET 10 LTS integrada em modo somente leitura ao PostgreSQL ANSG (Nereus)."
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Informe o token JWT no formato: Bearer {token}",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("LocalFrontend", policy =>
    {
        policy.WithOrigins(
                "http://localhost:5173",
                "http://127.0.0.1:5173",
                "http://localhost:5174",
                "http://127.0.0.1:5174",
                "http://localhost:4173",
                "capacitor://localhost",
                "https://localhost")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

// Cabeçalhos de segurança obrigatórios
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "camera=(self), geolocation=()";
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers.CacheControl = "no-store";
    }
    await next();
});

app.UseSerilogRequestLogging();
app.UseCors("LocalFrontend");

// Swagger habilitado apenas em desenvolvimento ou quando explicitamente autorizado localmente (nunca via túnel público)
if (appOptions.SwaggerEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "WDTECH Força de Vendas API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var name = ctx.File.Name;
        if (name.Equals("index.html", StringComparison.OrdinalIgnoreCase)
            || name.Equals("sw.js", StringComparison.OrdinalIgnoreCase)
            || name.Equals("registerSW.js", StringComparison.OrdinalIgnoreCase)
            || name.Equals("manifest.webmanifest", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("workbox-", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
            ctx.Context.Response.Headers.Pragma = "no-cache";
            ctx.Context.Response.Headers.Expires = "0";
        }
    }
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", (AppOptions opts) => Results.Ok(new
{
    service = "WDTECH Força de Vendas API",
    version = opts.AppVersion,
    status = "healthy",
    erpWriteEnabled = opts.ErpWriteEnabled,
    uptimeSeconds = Math.Max(0, (long)(DateTime.UtcNow - opts.StartedAtUtc).TotalSeconds),
    timestampUtc = DateTime.UtcNow
}));

app.MapControllers();

// Fallback SPA para servir o frontend React/PWA pelo mesmo endereço do serviço Windows (sem cache de index.html)
app.MapFallback(async context =>
{
    // Rotas de API inexistentes devem retornar erro, nunca a pagina HTML do PWA.
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsJsonAsync(new { code = "API_NOT_FOUND", message = "Rota da API inexistente." });
        return;
    }
    var indexPath = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html");
    if (!File.Exists(indexPath))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
    context.Response.Headers.Pragma = "no-cache";
    context.Response.Headers.Expires = "0";
    context.Response.ContentType = "text/html; charset=utf-8";
    await context.Response.SendFileAsync(indexPath);
});

app.Run();

static void LoadDotEnvIfPresent()
{
    if (string.Equals(Environment.GetEnvironmentVariable("WDTECH_SKIP_DOTENV"), "true", StringComparison.OrdinalIgnoreCase))
        return;

    var customEnvFile = Environment.GetEnvironmentVariable("WDTECH_ENV_FILE");
    var candidates = !string.IsNullOrWhiteSpace(customEnvFile)
        ? new[] { customEnvFile }
        : new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), ".env.local"),
            Path.Combine(Directory.GetCurrentDirectory(), "..", ".env.local"),
            Path.Combine(Directory.GetCurrentDirectory(), "..", "..", ".env.local")
        };

    foreach (var path in candidates)
    {
        if (!File.Exists(path)) continue;
        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;
            var idx = line.IndexOf('=');
            if (idx <= 0) continue;
            var key = line[..idx].Trim();
            var value = line[(idx + 1)..].Trim();
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                Environment.SetEnvironmentVariable(key, value);
        }
        break;
    }
}

public partial class Program;
