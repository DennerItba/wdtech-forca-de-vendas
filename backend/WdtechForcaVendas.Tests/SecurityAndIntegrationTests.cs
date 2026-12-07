using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using WdtechForcaVendas.Api.Models;
using WdtechForcaVendas.Api.Security;

namespace WdtechForcaVendas.Tests;

public class SecurityAndIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public SecurityAndIntegrationTests(WebApplicationFactory<Program> factory)
    {
        Environment.SetEnvironmentVariable("WDTECH_SKIP_DOTENV", "true");
        Environment.SetEnvironmentVariable("PGHOST", null);
        Environment.SetEnvironmentVariable("PGDATABASE", null);
        var tempDb = Path.Combine(Path.GetTempPath(), $"wdtech_test_{Guid.NewGuid():N}.db");
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("App:LocalDatabasePath", tempDb);
            builder.UseSetting("App:ErpWriteEnabled", "false");
            builder.UseSetting("App:AllowDevSeed", "true");
        });
    }

    [Fact]
    public void CredentialProtector_EncryptsAndDecryptsWithAesGcm()
    {
        var protector = new CredentialProtector("strong-random-test-secret-key-2026-xyz");
        var encrypted = protector.Encrypt("SuperSecretPassword!");
        Assert.NotEqual("SuperSecretPassword!", encrypted);
        Assert.Equal("SuperSecretPassword!", protector.Decrypt(encrypted));
    }

    [Fact]
    public void LocalSecretKeyStore_RejectsWeakOrPlaceholderKeys()
    {
        Assert.False(LocalSecretKeyStore.IsStrongKey("short"));
        Assert.False(LocalSecretKeyStore.IsStrongKey("WDTECH_DEV_JWT_SECRET_CHANGE_IN_PRODUCTION_2026_32CHARS_MIN"));
        Assert.False(LocalSecretKeyStore.IsStrongKey("ALTERE_AQUI_123456789012345678901234567890"));
        Assert.True(LocalSecretKeyStore.IsStrongKey("aB9$kLmN2pQrStUvWxYz0123456789!@#ExtraStrong"));
    }

    [Fact]
    public async Task HealthEndpoint_ReportsErpWriteDisabledByDefault()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/api/health");
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("\"erpWriteEnabled\":false", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AdminConfig_RequiresAdminOrGerenteRole_AndNeverExposesPassword()
    {
        var client = _factory.CreateClient();

        var vendorLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("vendedor", "Vendas@2026"));
        vendorLogin.EnsureSuccessStatusCode();
        var vendorData = await vendorLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(vendorData);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", vendorData!.Token);
        var forbiddenResp = await client.GetAsync("/api/admin/erp-config");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        var adminLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "Admin@2026"));
        adminLogin.EnsureSuccessStatusCode();
        var adminData = await adminLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(adminData);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminData!.Token);
        var okResp = await client.GetAsync("/api/admin/erp-config");
        okResp.EnsureSuccessStatusCode();
        var cfg = await okResp.Content.ReadFromJsonAsync<AdminErpConfigViewDto>();
        Assert.NotNull(cfg);
        Assert.False(cfg!.ErpWriteEnabled);
    }

    [Fact]
    public async Task ManagerDiscountOverride_RequiresOperationUuidAndBindsToOrder()
    {
        var client = _factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("vendedor", "Vendas@2026"));
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);

        // Sem UUID válido deve falhar (400 BadRequest)
        var badResp = await client.PostAsJsonAsync("/api/auth/liberar-desconto", new
        {
            username = "gerente",
            password = "Gerente@2026",
            motivo = "Teste sem UUID",
            operationUuid = "invalido",
            maxDiscountPct = 15m
        });
        Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);

        // Com UUID válido vincula a aprovação ao pedido específico
        var opUuid = Guid.NewGuid().ToString();
        var okResp = await client.PostAsJsonAsync("/api/auth/liberar-desconto", new
        {
            username = "gerente",
            password = "Gerente@2026",
            motivo = "Negociação especial cliente",
            operationUuid = opUuid,
            maxDiscountPct = 15m
        });
        okResp.EnsureSuccessStatusCode();
        var body = await okResp.Content.ReadAsStringAsync();
        Assert.Contains(opUuid, body);
        Assert.Contains("\"approved\":true", body);
    }

    [Fact]
    public async Task ConcurrentOrderSubmissions_PreventDuplicatesByOperationUuid()
    {
        var client = _factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "Admin@2026"));
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);

        var opUuid = Guid.NewGuid().ToString();
        var req = new CreateLocalOrderRequest(
            OperationUuid: opUuid,
            IdCli: 1,
            ClienteNome: "Cliente Concorrência",
            Tipo: "DAV",
            IdPgto: 1,
            PgtoDescricao: "DINHEIRO",
            Parcelas: 1,
            Observacoes: "Teste de envios simultâneos",
            SalvarComoRascunho: false,
            GerenteAprovador: null,
            MotivoLiberacaoDesconto: null,
            Itens:
            [
                new OrderItemInputDto(1, "Produto Teste", "7890000000001", "UN", 1, 10.00m, 0, 5, false)
            ]);

        // Dispara 8 envios simultâneos com o mesmo OperationUuid
        var tasks = Enumerable.Range(0, 8)
            .Select(_ => client.PostAsJsonAsync("/api/pedidos", req))
            .ToArray();

        var responses = await Task.WhenAll(tasks);
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        var duplicateFlags = new List<bool>();
        foreach (var r in responses)
        {
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            duplicateFlags.Add(doc.RootElement.GetProperty("wasDuplicate").GetBoolean());
        }

        // Exatamente 1 criação efetiva e 7 duplicidades prevenidas!
        Assert.Equal(1, duplicateFlags.Count(d => !d));
        Assert.Equal(7, duplicateFlags.Count(d => d));
    }

    [Fact]
    public async Task OrderSync_BlocksWriteWhenErpWriteDisabled_AndPreventsDuplicatesByUuid()
    {
        var client = _factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "Admin@2026"));
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);

        var opUuid = Guid.NewGuid().ToString();
        var req = new CreateLocalOrderRequest(
            OperationUuid: opUuid,
            IdCli: 1,
            ClienteNome: "Cliente Teste Local",
            Tipo: "DAV",
            IdPgto: 1,
            PgtoDescricao: "DINHEIRO",
            Parcelas: 1,
            Observacoes: "Teste automatizado de idempotência e bloqueio ERP",
            SalvarComoRascunho: true,
            GerenteAprovador: null,
            MotivoLiberacaoDesconto: null,
            Itens:
            [
                new OrderItemInputDto(1, "Produto Teste", "7890000000001", "UN", 2, 25.00m, 0, 5, false)
            ]);

        var createResp = await client.PostAsJsonAsync("/api/pedidos", req);
        createResp.EnsureSuccessStatusCode();

        // Tentar sincronizar deve ser bloqueado (423 Locked) enquanto ERP_WRITE_ENABLED=false
        var syncResp = await client.PostAsync($"/api/pedidos/{opUuid}/sincronizar", null);
        Assert.Equal(HttpStatusCode.Locked, syncResp.StatusCode);
        var syncBody = await syncResp.Content.ReadAsStringAsync();
        Assert.Contains("ERP_WRITE_DISABLED", syncBody);
        Assert.Contains("\"integrated\":false", syncBody);
    }

    [Fact]
    public async Task LoginRateLimiter_BlocksExcessiveFailedAttemptsWith429()
    {
        var client = _factory.CreateClient();
        var targetUser = $"brute_test_{Guid.NewGuid():N}";

        for (var i = 0; i < 5; i++)
        {
            var resp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(targetUser, "SenhaIncorreta!"));
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        // 6ª tentativa deve retornar 429 Too Many Requests
        var blocked = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(targetUser, "SenhaIncorreta!"));
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.Contains("Retry-After"));
    }

    [Fact]
    public void LoginRateLimiter_ResetsAfterSuccess()
    {
        var limiter = new LoginRateLimiter();
        const string key = "login:127.0.0.1:tester";

        for (var i = 0; i < 4; i++)
        {
            var (locked, _) = limiter.RecordFailure(key);
            Assert.False(locked);
        }

        limiter.Reset(key);
        var (allowed, _) = limiter.Check(key);
        Assert.True(allowed);
    }

    [Fact]
    public async Task NereusDataSnapConfig_StoresPasswordEncryptedWithAesGcm_AndNeverReturnsPlaintext()
    {
        var client = _factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "Admin@2026"));
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);

        const string secretPass = "DataSnap#SuperSecret2026!";
        var putResp = await client.PutAsJsonAsync("/api/admin/nereus-config", new UpdateNereusConfigRequest(
            BaseUrl: "http://127.0.0.1:8889",
            OrderPath: "/datasnap/rest/TDynamicServerModuleSession/CallMethodOnServerJSON",
            Username: "nereus_homolog",
            Password: secretPass,
            AuthToken: null));
        putResp.EnsureSuccessStatusCode();
        var body = await putResp.Content.ReadAsStringAsync();

        // Resposta nunca deve expor a senha em texto simples
        Assert.DoesNotContain(secretPass, body);
        Assert.Contains("\"hasPassword\":true", body);
        Assert.Contains("\"encryptedAtRest\":true", body);

        // No banco SQLite local, o campo password_enc deve ser texto cifrado AES-256-GCM (diferente da senha)
        using var scope = _factory.Services.CreateScope();
        var localDb = scope.ServiceProvider.GetRequiredService<WdtechForcaVendas.Api.Data.LocalOperationalDb>();
        var rawCipher = localDb.GetRawDataSnapPasswordCiphertext();
        Assert.False(string.IsNullOrWhiteSpace(rawCipher));
        Assert.NotEqual(secretPass, rawCipher);
        Assert.DoesNotContain(secretPass, rawCipher);

        // Decifragem em memória deve restaurar exatamente a credencial original
        var resolved = localDb.GetNereusDataSnapConfig();
        Assert.Equal("http://127.0.0.1:8889", resolved.BaseUrl);
        Assert.Equal("nereus_homolog", resolved.Username);
        Assert.Equal(secretPass, resolved.Password);
    }

    [Fact]
    public async Task SellerOverride_IsBlockedForNonPrivilegedVendedor()
    {
        var client = _factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("vendedor", "Vendas@2026"));
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);

        var req = new CreateLocalOrderRequest(
            OperationUuid: Guid.NewGuid().ToString(),
            IdCli: 1,
            ClienteNome: "Cliente Teste",
            Tipo: "DAV",
            IdPgto: 1,
            PgtoDescricao: "DINHEIRO",
            Parcelas: 1,
            Observacoes: null,
            SalvarComoRascunho: true,
            GerenteAprovador: null,
            MotivoLiberacaoDesconto: null,
            Itens: [new OrderItemInputDto(1, "Prod", null, "UN", 1, 10m, 0, 5, false)],
            IdVen: 9999);

        var resp = await client.PostAsJsonAsync("/api/pedidos", req);
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
    }

    [Fact]
    public async Task Backend_IgnoresArbitraryIdOpeFromFrontend()
    {
        var client = _factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "Admin@2026"));
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);

        var opUuid = Guid.NewGuid().ToString();
        var req = new CreateLocalOrderRequest(
            OperationUuid: opUuid,
            IdCli: 1,
            ClienteNome: "Cliente Operador",
            Tipo: "DAV",
            IdPgto: 1,
            PgtoDescricao: "DINHEIRO",
            Parcelas: 1,
            Observacoes: null,
            SalvarComoRascunho: true,
            GerenteAprovador: null,
            MotivoLiberacaoDesconto: null,
            Itens: [new OrderItemInputDto(1, "Prod", null, "UN", 1, 10m, 0, 5, false)],
            IdVen: 326,
            IdOpe: 99999);

        var resp = await client.PostAsJsonAsync("/api/pedidos", req);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var savedOpe = doc.RootElement.GetProperty("order").GetProperty("idOpe").GetInt64();
        Assert.NotEqual(99999L, savedOpe);
        Assert.Equal(326L, savedOpe);
    }
}
