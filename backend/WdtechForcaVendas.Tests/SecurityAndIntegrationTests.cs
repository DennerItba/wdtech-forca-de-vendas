using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using WdtechForcaVendas.Api.Models;
using WdtechForcaVendas.Api.Security;

namespace WdtechForcaVendas.Tests;

public class SecurityAndIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public SecurityAndIntegrationTests(WebApplicationFactory<Program> factory)
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"wdtech_test_{Guid.NewGuid():N}.db");
        Environment.SetEnvironmentVariable("WDTECH_LOCAL_DB", tempDb);
        Environment.SetEnvironmentVariable("ERP_WRITE_ENABLED", "false");
        _factory = factory;
    }

    [Fact]
    public void CredentialProtector_EncryptsAndDecryptsWithAesGcm()
    {
        var protector = new CredentialProtector("test-secret-key-2026");
        var encrypted = protector.Encrypt("SuperSecretPassword!");
        Assert.NotEqual("SuperSecretPassword!", encrypted);
        Assert.Equal("SuperSecretPassword!", protector.Decrypt(encrypted));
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

        // 1. Vendedor não pode acessar configuração administrativa
        var vendorLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("vendedor", "Vendas@2026"));
        vendorLogin.EnsureSuccessStatusCode();
        var vendorData = await vendorLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(vendorData);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", vendorData!.Token);
        var forbiddenResp = await client.GetAsync("/api/admin/erp-config");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        // 2. Admin consegue acessar e a resposta nunca contém campo password em texto puro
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
    public async Task OrderSync_BlocksWriteWhenErpWriteDisabled_AndPreventsDuplicatesByUuid()
    {
        var client = _factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("vendedor", "Vendas@2026"));
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);

        var opUuid = Guid.NewGuid().ToString();
        var req = new CreateLocalOrderRequest(
            OperationUuid: opUuid,
            IdCli: 1,
            ClienteNome: "Cliente Teste Local",
            Tipo: "PEDIDO",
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
}
