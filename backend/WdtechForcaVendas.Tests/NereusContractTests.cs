using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Integration;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Tests;

public class NereusContractTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public NereusContractTests(WebApplicationFactory<Program> factory)
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"wdtech_contract_{Guid.NewGuid():N}.db");
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("App:LocalDatabasePath", tempDb);
            builder.UseSetting("App:ErpWriteEnabled", "false");
        });
    }

    private static LocalOrderDto BuildSampleOrder(string tipo = "PEDIDO") => new(
        OperationUuid: Guid.NewGuid().ToString(),
        IdEmp: 1,
        IdVen: 10,
        IdCli: 205,
        ClienteNome: "Cliente Contrato Isolado",
        Tipo: tipo,
        Status: "pendente",
        IdPgto: 1,
        PgtoDescricao: "DINHEIRO",
        Parcelas: 2,
        Observacoes: "Teste de contrato isolado",
        Subtotal: 100m,
        VrDesconto: 10m,
        PerDesconto: 10m,
        VrTotal: 90m,
        Itens:
        [
            new OrderItemInputDto(5001, "Produto A", "7891234567890", "UN", 2m, 50m, 10m, 15m, false)
        ],
        UltimaRevalidacao: null,
        ErpPedidoId: null,
        ErpMensagem: null,
        ErpIntegrado: false,
        CreatedAtUtc: DateTime.UtcNow,
        UpdatedAtUtc: DateTime.UtcNow,
        SyncedAtUtc: null);

    private sealed class StubHttpHandler(Func<HttpRequestMessage, int, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        public int CallCount { get; private set; }
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequest = request;
            return handler(request, CallCount);
        }
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    [Fact]
    public void Mapper_MapsRealAnsgOrderTypes_ItemsAndPayments()
    {
        var dav = NereusOrderMapper.MapFromLocalOrder(BuildSampleOrder("PEDIDO"));
        Assert.Equal("DAV", dav.TipoNereus);
        Assert.Single(dav.Itens);
        Assert.Equal(1, dav.Itens[0].Sequencia);
        Assert.Equal(90m, dav.Itens[0].VrTotal);
        Assert.Single(dav.Pagamentos);
        Assert.Equal(2, dav.Pagamentos[0].Parcelas);

        var orc = NereusOrderMapper.MapFromLocalOrder(BuildSampleOrder("ORCAMENTO"));
        Assert.Equal("ORC", orc.TipoNereus);
    }

    [Fact]
    public async Task Adapter_BlocksImmediately_WhenErpWriteDisabled_WithoutCallingHttp()
    {
        var handler = new StubHttpHandler((_, _) => throw new InvalidOperationException("Não deveria chamar HTTP!"));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = false, NereusIntermediaryBaseUrl = "http://localhost:9999", NereusOrderPath = "/pedidos" },
            new StubHttpClientFactory(handler),
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.True(res.BlockedBySafetyFlag);
        Assert.Equal("BLOCKED_SAFETY", res.Outcome);
        Assert.Equal("ERP_WRITE_DISABLED", res.Code);
        Assert.Null(res.ErpPedidoId);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task Adapter_ConfirmsEffectiveErpOrderId_On200WithValidPayload()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            Assert.True(req.Headers.Contains("Idempotency-Key"));
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new NereusGatewayResponse(
                    Accepted: true,
                    DuplicateDetected: false,
                    ErpPedidoId: "NER-2026-000123",
                    ErpNroPedido: "123",
                    ErpStatus: "ABERTO",
                    ErrorCode: null,
                    Message: "Pedido aceito em homologação isolada.",
                    Criticas: null))
            };
            return Task.FromResult(resp);
        });

        var adapter = new NereusIntegrationAdapter(
            new AppOptions
            {
                ErpWriteEnabled = true,
                NereusIntermediaryBaseUrl = "http://homolog-isolado.local",
                NereusOrderPath = "/api/pedidos",
                NereusMaxRetries = 1
            },
            new StubHttpClientFactory(handler),
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.True(res.Accepted);
        Assert.Equal("CONFIRMED", res.Outcome);
        Assert.Equal("NER-2026-000123", res.ErpPedidoId);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Adapter_RejectsConfirmation_WhenErpDoesNotReturnOrderId()
    {
        var handler = new StubHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new NereusGatewayResponse(
                Accepted: true,
                DuplicateDetected: false,
                ErpPedidoId: null,
                ErpNroPedido: null,
                ErpStatus: null,
                ErrorCode: null,
                Message: "OK sem ID",
                Criticas: null))
        }));

        var adapter = new NereusIntegrationAdapter(
            new AppOptions
            {
                ErpWriteEnabled = true,
                NereusIntermediaryBaseUrl = "http://homolog-isolado.local",
                NereusOrderPath = "/api/pedidos"
            },
            new StubHttpClientFactory(handler),
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.Equal("ERP_MISSING_ORDER_ID", res.Code);
        Assert.Equal("REJECTED_PROTOCOL", res.Outcome);
    }

    [Fact]
    public async Task Adapter_ReconcilesDuplicate_On409ConflictWithExistingErpPedidoId()
    {
        var handler = new StubHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = JsonContent.Create(new NereusGatewayResponse(
                Accepted: false,
                DuplicateDetected: true,
                ErpPedidoId: "NER-EXISTENTE-999",
                ErpNroPedido: "999",
                ErpStatus: "ABERTO",
                ErrorCode: "DUPLICATE",
                Message: "Pedido já integrado anteriormente.",
                Criticas: null))
        }));

        var adapter = new NereusIntegrationAdapter(
            new AppOptions
            {
                ErpWriteEnabled = true,
                NereusIntermediaryBaseUrl = "http://homolog-isolado.local",
                NereusOrderPath = "/api/pedidos"
            },
            new StubHttpClientFactory(handler),
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.True(res.Accepted);
        Assert.True(res.DuplicateReconciled);
        Assert.Equal("DUPLICATE_RECONCILED", res.Outcome);
        Assert.Equal("NER-EXISTENTE-999", res.ErpPedidoId);
    }

    [Fact]
    public async Task Adapter_DoesNotRetryUnknownOutcome_WhenIdempotencyNotVerified()
    {
        var handler = new StubHttpHandler((_, _) =>
            throw new TaskCanceledException("Simulated timeout with unknown outcome"));

        var adapter = new NereusIntegrationAdapter(
            new AppOptions
            {
                ErpWriteEnabled = true,
                NereusIntermediaryBaseUrl = "http://homolog-isolado.local",
                NereusOrderPath = "/api/pedidos",
                NereusMaxRetries = 2,
                NereusTimeoutSeconds = 2,
                NereusIdempotencyVerified = false
            },
            new StubHttpClientFactory(handler),
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.Equal("OUTCOME_UNKNOWN_NO_RETRY", res.Outcome);
        Assert.Equal("NEREUS_TIMEOUT_NO_RETRY", res.Code);
        Assert.Equal(1, handler.CallCount); // ZERO retries quando idempotência não foi comprovada!
    }

    [Fact]
    public async Task Adapter_RetriesTransientTimeout_OnlyWhenIdempotencyExplicitlyVerified()
    {
        var handler = new StubHttpHandler((_, _) =>
            throw new TaskCanceledException("Simulated timeout"));

        var adapter = new NereusIntegrationAdapter(
            new AppOptions
            {
                ErpWriteEnabled = true,
                NereusIntermediaryBaseUrl = "http://homolog-isolado.local",
                NereusOrderPath = "/api/pedidos",
                NereusMaxRetries = 2,
                NereusTimeoutSeconds = 2,
                NereusIdempotencyVerified = true
            },
            new StubHttpClientFactory(handler),
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.Equal("TIMEOUT", res.Outcome);
        Assert.Equal("NEREUS_TIMEOUT", res.Code);
        Assert.Equal(3, handler.CallCount); // 1 inicial + 2 retries somente com idempotência comprovada
    }

    [Fact]
    public async Task AdminMonitorEndpoints_RequirePrivilegedRole_AndTrackBlockedAttempts()
    {
        var client = _factory.CreateClient();

        // Vendedor não pode acessar monitor administrativo
        var venLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("vendedor", "Vendas@2026"));
        var venAuth = await venLogin.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", venAuth!.Token);
        var forbidden = await client.GetAsync("/api/admin/integracoes/resumo");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // Admin acessa resumo e tentativas
        var admLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "Admin@2026"));
        var admAuth = await admLogin.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admAuth!.Token);

        var summaryResp = await client.GetAsync("/api/admin/integracoes/resumo");
        summaryResp.EnsureSuccessStatusCode();
        var summary = await summaryResp.Content.ReadFromJsonAsync<IntegrationMonitorSummaryDto>();
        Assert.NotNull(summary);
        Assert.False(summary!.ErpWriteEnabled);
        Assert.Contains("ERP_WRITE_ENABLED=false", summary.ProtocolStatus);

        var attemptsResp = await client.GetAsync("/api/admin/integracoes/tentativas");
        attemptsResp.EnsureSuccessStatusCode();
    }

    [Fact]
    public void RestartRecovery_TransitionsInFlightOrderToResultadoDesconhecido()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"wdtech_restart_{Guid.NewGuid():N}.db");
        var opts = new AppOptions { LocalDatabasePath = tempDb };
        var protector = new WdtechForcaVendas.Api.Security.CredentialProtector("strong-test-key-restart-recovery-2026!!");
        var erpCfg = new ErpConnectionConfig();

        var opUuid = Guid.NewGuid().ToString();
        var req = new CreateLocalOrderRequest(
            opUuid, 1, "Cliente Restart", "PEDIDO", 1, "PIX", 1, "Teste crash", false, null, null,
            [new OrderItemInputDto(10, "Prod", null, "UN", 1, 20m, 0, 5, false)]);
        var reval = new OrderRevalidationResultDto(true, false, 20m, 0m, 20m, []);

        var db1 = new WdtechForcaVendas.Api.Data.LocalOperationalDb(opts, protector, erpCfg);
        db1.UpsertLocalOrder(req, 1, 1, reval);
        Assert.True(db1.TryMarkOrderInFlight(opUuid));
        // Segunda tentativa concorrente enquanto in-flight deve ser bloqueada
        Assert.False(db1.TryMarkOrderInFlight(opUuid));

        // Simula reinicialização da API abrindo nova instância sobre o mesmo SQLite
        var db2 = new WdtechForcaVendas.Api.Data.LocalOperationalDb(opts, protector, erpCfg);
        var recovered = db2.GetLocalOrder(opUuid, 1, isPrivileged: true, idVen: 1);

        Assert.NotNull(recovered);
        Assert.Equal("resultado_desconhecido", recovered!.Status);
        Assert.False(recovered.ErpIntegrado);
        Assert.False(db2.TryMarkOrderInFlight(opUuid)); // Não pode ser reenviado sem reconciliação!
    }
}
