using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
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
            builder.UseSetting("App:AllowDevSeed", "true");
        });
    }

    private static LocalOrderDto BuildSampleOrder(string tipo = "DAV") => new(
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
        Observacoes: "Teste de contrato DataSnap isolado",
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

    private sealed class StubConfirmationLookup(ErpOrderConfirmation result) : IErpOrderConfirmationLookup
    {
        public int LookupCalls { get; private set; }
        public string? LastExpectedNativeTipo { get; private set; }
        public long? LastExpectedIdVen { get; private set; }
        public long? LastExpectedIdOpe { get; private set; }

        public Task<ErpOrderConfirmation> ConfirmOrderExistsAsync(
            long idEmp,
            string operationUuid,
            string? candidateErpPedidoId,
            CancellationToken ct,
            string? expectedNativeTipo = null,
            long? expectedIdVen = null,
            long? expectedIdOpe = null)
        {
            LookupCalls++;
            LastExpectedNativeTipo = expectedNativeTipo;
            LastExpectedIdVen = expectedIdVen;
            LastExpectedIdOpe = expectedIdOpe;
            return Task.FromResult(result);
        }
    }

    [Fact]
    public void DataSnapProtocolMapper_BuildsExactProcPedidoDocument_FromBalcaoApk()
    {
        var order = BuildSampleOrder("PRE");
        var doc = DataSnapProtocolMapper.BuildProcPedidoInvoke(order, idPdvOrigem: 28, idPdvSelecionado: null);
        var json = JsonSerializer.Serialize(doc);

        Assert.Contains($"\"ID_PEDIDO\":\"{order.OperationUuid.ToUpperInvariant()}\"", json);
        Assert.Contains("\"ID_PDV\":\"28\"", json);
        Assert.Contains("\"ID_PDV_ORIGEM\":\"28\"", json);
        Assert.Contains("\"ID_PDV_DIU\":\"28\"", json);
        Assert.Contains("\"ID_PDV_FILTRA\":\"28\"", json);
        Assert.Contains("\"ID_PDV_SELECIONADO\":null", json);
        Assert.Contains("\"TIPO\":\"PRE\"", json);
        Assert.Contains("\"TIPO_VENDA\":\"L\"", json);
        Assert.Contains("\"SITUACAO\":\"PRONTO\"", json);
        Assert.Contains("\"STATUS\":\"ABERTO\"", json);
        Assert.Contains("\"VND_PEDIDO_PROD\"", json);
        Assert.Contains("\"VND_PEDIDO_PGTO\"", json);
        Assert.Contains("\"VR_PGTO\":\"90,00\"", json);
        Assert.Contains($"\"CODIGO_INTEGRACAO\":\"{order.OperationUuid}\"", json);

        // Quando PDV selecionado explícito é configurado
        var docComPdvSel = DataSnapProtocolMapper.BuildProcPedidoInvoke(order, idPdvOrigem: 28, idPdvSelecionado: 1);
        Assert.Equal("1", docComPdvSel.IdPdvSelecionado);

        // Critérios literais C_MB_TB_PDV e C_MB_FN_PGTO (ID_PDV DataType=24)
        var pdvCrit = JsonSerializer.Serialize(DataSnapProtocolMapper.BuildEstacoesCriteria());
        Assert.Contains("\"SearchName\":\"C_MB_TB_PDV\"", pdvCrit);

        var pgtoCrit = JsonSerializer.Serialize(DataSnapProtocolMapper.BuildPagamentosByPdvCriteria(28));
        Assert.Contains("\"SearchName\":\"C_MB_FN_PGTO\"", pgtoCrit);
        Assert.Contains("\"PropName\":\"ID_PDV\"", pgtoCrit);
        Assert.Contains("\"DataType\":24", pgtoCrit);
        Assert.Contains("\"Value\":\"28\"", pgtoCrit);
    }

    [Fact]
    public void CommercialRulesEngine_AllowsNegativeStock_WhenNereusParamIsSim()
    {
        var policy = NereusCommercialRulesEngine.ParseNegativeStockPolicy("SIM", "SIM");
        Assert.Equal(NegativeStockPolicy.Allow, policy);

        var rules = new NereusCompanyCommercialRules(1, "SIM", "SIM", policy, true);
        var eval = NereusCommercialRulesEngine.EvaluateStockShortage(rules, 10, "BOLHA CRISTAL", 5m, 11m, false);

        Assert.False(eval.BlocksOrder);
        Assert.False(eval.RequiresManagerApproval);
        Assert.Equal("WARNING", eval.Issue.Severity);
    }

    [Fact]
    public void CommercialRulesEngine_BlocksNegativeStock_WhenNereusParamIsNao()
    {
        var policy = NereusCommercialRulesEngine.ParseNegativeStockPolicy("NAO", "NAO");
        Assert.Equal(NegativeStockPolicy.Block, policy);

        var rules = new NereusCompanyCommercialRules(1, "NAO", "NAO", policy, true);
        var eval = NereusCommercialRulesEngine.EvaluateStockShortage(rules, 10, "BOLHA CRISTAL", 5m, 11m, false);

        Assert.True(eval.BlocksOrder);
        Assert.Equal("ERROR", eval.Issue.Severity);
    }

    [Fact]
    public void CommercialRulesEngine_RequiresManagerApproval_WhenNereusParamIsSenha()
    {
        var policy = NereusCommercialRulesEngine.ParseNegativeStockPolicy("SENHA", "NAO");
        Assert.Equal(NegativeStockPolicy.RequireManagerApproval, policy);

        var rules = new NereusCompanyCommercialRules(1, "SENHA", "NAO", policy, true);
        var denied = NereusCommercialRulesEngine.EvaluateStockShortage(rules, 10, "BOLHA CRISTAL", 5m, 11m, hasValidManagerApproval: false);
        Assert.True(denied.BlocksOrder);
        Assert.True(denied.RequiresManagerApproval);
        Assert.Equal("ERROR", denied.Issue.Severity);

        var approved = NereusCommercialRulesEngine.EvaluateStockShortage(rules, 10, "BOLHA CRISTAL", 5m, 11m, hasValidManagerApproval: true);
        Assert.False(approved.BlocksOrder);
        Assert.True(approved.RequiresManagerApproval);
        Assert.Equal("WARNING", approved.Issue.Severity);
    }

    [Fact]
    public void CommercialRulesEngine_BlocksPreventively_WhenConfigUnavailable()
    {
        var policy = NereusCommercialRulesEngine.ParseNegativeStockPolicy(null, null);
        Assert.Equal(NegativeStockPolicy.UnknownDefaultBlock, policy);

        var rules = new NereusCompanyCommercialRules(1, null, null, policy, false);
        var eval = NereusCommercialRulesEngine.EvaluateStockShortage(rules, 10, "BOLHA CRISTAL", 5m, 11m, false);

        Assert.True(eval.BlocksOrder);
        Assert.Equal("ERROR", eval.Issue.Severity);
        Assert.Equal("INSUFFICIENT_STOCK_POLICY_UNAVAILABLE", eval.Issue.Code);
    }

    [Fact]
    public async Task Adapter_BlocksImmediately_WhenErpWriteDisabled_WithoutCallingHttp()
    {
        var handler = new StubHttpHandler((_, _) => throw new InvalidOperationException("Não deveria chamar HTTP!"));
        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(false, null, null, null));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = false, NereusIntermediaryBaseUrl = "http://localhost:8889" },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.True(res.BlockedBySafetyFlag);
        Assert.Equal("BLOCKED_SAFETY", res.Outcome);
        Assert.Equal("ERP_WRITE_DISABLED", res.Code);
        Assert.Equal(0, handler.CallCount);
        Assert.Equal(0, lookup.LookupCalls);
    }

    [Fact]
    public async Task DataSnapAdapter_SendsBasicAuthAndSessionPragma_AndConfirmsViaEffectiveErpLookup()
    {
        var capturedAuth = string.Empty;
        var secondRequestPragma = string.Empty;

        var seq = 100;
        var handler = new StubHttpHandler((req, call) =>
        {
            capturedAuth = req.Headers.Authorization?.ToString() ?? string.Empty;
            if (call >= 2 && req.Headers.TryGetValues("Pragma", out var pragmas))
                secondRequestPragma = string.Join(";", pragmas);

            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
            {
                var nextSeq = Interlocked.Increment(ref seq);
                var seqResp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"result":[{"Result":"{{nextSeq}}"}]}""", Encoding.UTF8, "application/json")
                };
                seqResp.Headers.TryAddWithoutValidation("Pragma", "dssession=SESSION_ABC_123,dssessionexpires=1200000");
                return Task.FromResult(seqResp);
            }

            Assert.Contains("/datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_TB_PDV/ProcPedido/", req.RequestUri!.AbsoluteUri);
            var resp = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":[{"ID_PEDIDO":"DAV-2026-001","MENSAGEM":"OK"}]}""", Encoding.UTF8, "application/json")
            };
            resp.Headers.TryAddWithoutValidation("Pragma", "dssession=SESSION_ABC_123,dssessionexpires=1200000");
            return Task.FromResult(resp);
        });

        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(true, "DAV-2026-001", "001", "ABERTO"));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions
            {
                ErpWriteEnabled = true,
                NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888",
                NereusDataSnapUsername = "integracao",
                NereusDataSnapPassword = "segredo_homolog"
            },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res1 = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);
        var res2 = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.True(res1.Accepted);
        Assert.Equal("CONFIRMED", res1.Outcome);
        Assert.Equal("001", res1.ErpPedidoId);
        Assert.StartsWith("Basic ", capturedAuth);
        Assert.Contains("dssession=SESSION_ABC_123", secondRequestPragma);
        Assert.Equal(2, lookup.LookupCalls);
        Assert.True(res2.Accepted);
    }

    [Fact]
    public async Task DataSnapAdapter_RefusesConfirmation_WhenHttp200ButErpLookupDoesNotFindOrder()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"501"}]}""", Encoding.UTF8, "application/json")
                });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":[{"ID_PEDIDO":"CANDIDATO-999"}]}""", Encoding.UTF8, "application/json")
            });
        });

        // ERP não confirma existência do pedido mesmo após HTTP 200!
        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(false, null, null, null));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.Equal("ERP_CONFIRMATION_NOT_FOUND", res.Code);
        Assert.Equal("OUTCOME_UNKNOWN_NO_RETRY", res.Outcome);
        Assert.Null(res.ErpPedidoId);
        Assert.Equal(1, lookup.LookupCalls);
    }

    [Fact]
    public async Task DataSnapAdapter_ReconcilesDuplicate_On409OnlyWhenErpLookupConfirms()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"502"}]}""", Encoding.UTF8, "application/json")
                });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content = new StringContent("""{"result":[{"ID_PEDIDO":"NER-EXISTENTE-999"}]}""", Encoding.UTF8, "application/json")
            });
        });

        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(true, "NER-EXISTENTE-999", "999", "ABERTO"));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            lookup,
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
        var procCalls = 0;
        var handler = new StubHttpHandler((req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"503"}]}""", Encoding.UTF8, "application/json")
                });
            Interlocked.Increment(ref procCalls);
            throw new TaskCanceledException("Timeout");
        });
        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(false, null, null, null));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions
            {
                ErpWriteEnabled = true,
                NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888",
                NereusMaxRetries = 2,
                NereusTimeoutSeconds = 2,
                NereusIdempotencyVerified = false
            },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.Equal("OUTCOME_UNKNOWN_NO_RETRY", res.Outcome);
        Assert.Equal("NEREUS_TIMEOUT_NO_RETRY", res.Code);
        Assert.Equal(1, procCalls);
    }

    [Fact]
    public async Task Adapter_RetriesTransientTimeout_OnlyWhenIdempotencyExplicitlyVerified()
    {
        var procCalls = 0;
        var handler = new StubHttpHandler((req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"504"}]}""", Encoding.UTF8, "application/json")
                });
            Interlocked.Increment(ref procCalls);
            throw new TaskCanceledException("Timeout");
        });
        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(false, null, null, null));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions
            {
                ErpWriteEnabled = true,
                NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888",
                NereusMaxRetries = 2,
                NereusTimeoutSeconds = 2,
                NereusIdempotencyVerified = true
            },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.Equal("TIMEOUT", res.Outcome);
        Assert.Equal("NEREUS_TIMEOUT", res.Code);
        Assert.Equal(3, procCalls);
    }

    [Fact]
    public async Task AdminMonitorEndpoints_RequirePrivilegedRole_AndTrackBlockedAttempts()
    {
        var client = _factory.CreateClient();

        var venLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("vendedor", "Vendas@2026"));
        var venAuth = await venLogin.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", venAuth!.Token);
        var forbidden = await client.GetAsync("/api/admin/integracoes/resumo");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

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

        var panelResp = await client.GetAsync("/api/admin/painel");
        panelResp.EnsureSuccessStatusCode();
        Assert.Equal("nosniff", panelResp.Headers.GetValues("X-Content-Type-Options").First());
        Assert.Equal("DENY", panelResp.Headers.GetValues("X-Frame-Options").First());
        var panel = await panelResp.Content.ReadFromJsonAsync<AdminSystemPanelDto>();
        Assert.NotNull(panel);
        Assert.Equal("ONLINE", panel!.ApiStatus);
        Assert.False(panel.ErpWriteEnabled);
        Assert.True(panel.UsuariosAtivos >= 1);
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
            opUuid, 1, "Cliente Restart", "DAV", 1, "PIX", 1, "Teste crash", false, null, null,
            [new OrderItemInputDto(10, "Prod", null, "UN", 1, 20m, 0, 5, false)]);
        var reval = new OrderRevalidationResultDto(true, false, 20m, 0m, 20m, []);

        var db1 = new WdtechForcaVendas.Api.Data.LocalOperationalDb(opts, protector, erpCfg);
        db1.UpsertLocalOrder(req, 1, 1, reval);
        Assert.True(db1.TryMarkOrderInFlight(opUuid));
        Assert.False(db1.TryMarkOrderInFlight(opUuid));

        var db2 = new WdtechForcaVendas.Api.Data.LocalOperationalDb(opts, protector, erpCfg);
        var recovered = db2.GetLocalOrder(opUuid, 1, isPrivileged: true, idVen: 1);

        Assert.NotNull(recovered);
        Assert.Equal("resultado_desconhecido", recovered!.Status);
        Assert.False(recovered.ErpIntegrado);
        Assert.False(db2.TryMarkOrderInFlight(opUuid));
    }

    [Fact]
    public async Task FormasPagamento_WithoutPdvSelected_ReturnsEmptyWithoutUnsafeFallback()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"wdtech_nopdv_{Guid.NewGuid():N}.db");
        var opts = new AppOptions { LocalDatabasePath = tempDb };
        var protector = new WdtechForcaVendas.Api.Security.CredentialProtector("strong-test-key-nopdv-payments-2026!!");
        var erpCfg = new ErpConnectionConfig { EstacaoId = null };
        var db = new WdtechForcaVendas.Api.Data.LocalOperationalDb(opts, protector, erpCfg);
        var repo = new WdtechForcaVendas.Api.Data.AnsgReadOnlyRepository(db, opts);

        var result = await repo.GetFormasPagamentoAsync(CancellationToken.None, idPdv: null);
        Assert.Empty(result);

        var resultZero = await repo.GetFormasPagamentoAsync(CancellationToken.None, idPdv: 0);
        Assert.Empty(resultZero);
    }

    private static List<FormaPagamentoDto> BuildAuthorizedPdvPayments() =>
    [
        new FormaPagamentoDto(1, "DINHEIRO", "AVISTA", 1, 1, 0, 0, 0m, 0m, 0m, 0m, 0m),
        new FormaPagamentoDto(12, "CARTAO", "POS", 6, 1, 30, 30, 0m, 0m, 0m, 0m, 30m),
        new FormaPagamentoDto(14, "CONVENIO", "RECEBER", 3, 1, 30, 30, 0m, 0m, 0m, 0m, 50m),
        new FormaPagamentoDto(19, "PIX", "PIX", 1, 1, 0, 0, 0m, 0m, 0m, 0m, 0m)
    ];

    [Fact]
    public void PaymentValidator_BlocksSale_WhenNoPaymentProvided()
    {
        var res = OrderPaymentValidator.Validate(
            "DAV", isDraft: false, 100.00m,
            configuredEstacaoId: 3,
            Array.Empty<OrderPaymentInputDto>(),
            BuildAuthorizedPdvPayments());

        Assert.False(res.IsValid);
        Assert.Contains(res.Issues, i => i.Code == "PAYMENT_REQUIRED");
        Assert.Equal(100.00m, res.SaldoRestante);
    }

    [Fact]
    public void PaymentValidator_AllowsOrcamentoAndDraft_WithoutPayment()
    {
        var orc = OrderPaymentValidator.Validate(
            "ORCAMENTO", isDraft: false, 100.00m,
            configuredEstacaoId: 3,
            Array.Empty<OrderPaymentInputDto>(),
            BuildAuthorizedPdvPayments());
        Assert.True(orc.IsValid);

        var draft = OrderPaymentValidator.Validate(
            "DAV", isDraft: true, 100.00m,
            configuredEstacaoId: 3,
            Array.Empty<OrderPaymentInputDto>(),
            BuildAuthorizedPdvPayments());
        Assert.True(draft.IsValid);
    }

    [Fact]
    public void PaymentValidator_BlocksPartialPayment_AndComputesRemainingBalance()
    {
        var res = OrderPaymentValidator.Validate(
            "DAV", isDraft: false, 104.70m,
            configuredEstacaoId: 3,
            [new OrderPaymentInputDto(12, "CARTAO", 50.00m, 1)],
            BuildAuthorizedPdvPayments());

        Assert.False(res.IsValid);
        Assert.Contains(res.Issues, i => i.Code == "PAYMENT_UNDERPAID");
        Assert.Equal(54.70m, res.SaldoRestante);
        Assert.Equal(0m, res.Troco);
    }

    [Fact]
    public void PaymentValidator_AcceptsFullAndMultiplePayments_AndEmitsAllInProcPedido()
    {
        var payments = new List<OrderPaymentInputDto>
        {
            new(19, "PIX", 40.00m, 1),
            new(12, "CARTAO", 64.70m, 2)
        };

        var res = OrderPaymentValidator.Validate(
            "DAV", isDraft: false, 104.70m,
            configuredEstacaoId: 3,
            payments,
            BuildAuthorizedPdvPayments());

        Assert.True(res.IsValid);
        Assert.Empty(res.Issues);
        Assert.Equal(104.70m, res.TotalPagamentos);
        Assert.Equal(0m, res.SaldoRestante);
        Assert.Equal(0m, res.Troco);

        var order = BuildSampleOrder() with
        {
            VrTotal = 104.70m,
            IdPgto = 19,
            PgtoDescricao = "PIX",
            Parcelas = 1,
            Pagamentos = payments
        };

        var doc = DataSnapProtocolMapper.BuildProcPedidoInvoke(
            order,
            idPdvOrigem: 3,
            idPdvSelecionado: 3,
            pgtoAgendaMap: new Dictionary<long, long> { [19] = 23, [12] = 24 });

        Assert.Equal(2, doc.VndPedidoPgto.Count);
        Assert.Equal(19, doc.VndPedidoPgto[0].IdPgto);
        Assert.Equal(23L, doc.VndPedidoPgto[0].ExtraFields!["ID_AGENDA"]);
        Assert.Equal("40,00", doc.VndPedidoPgto[0].VrPgto);
        Assert.Equal(12, doc.VndPedidoPgto[1].IdPgto);
        Assert.Equal(24L, doc.VndPedidoPgto[1].ExtraFields!["ID_AGENDA"]);
        Assert.Equal("64,70", doc.VndPedidoPgto[1].VrPgto);
        Assert.Equal(2, doc.VndPedidoPgto[1].Parcelas);
        Assert.Equal(0m, doc.VrTroco);
    }

    [Fact]
    public void PaymentValidator_BlocksUnauthorizedOrInvalidPayment_AndInvalidInstallments()
    {
        var unauth = OrderPaymentValidator.Validate(
            "DAV", isDraft: false, 100.00m,
            configuredEstacaoId: 3,
            [new OrderPaymentInputDto(999, "CHEQUE NÃO AUTORIZADO", 100.00m, 1)],
            BuildAuthorizedPdvPayments());
        Assert.False(unauth.IsValid);
        Assert.Contains(unauth.Issues, i => i.Code == "PAYMENT_NOT_AUTHORIZED_FOR_PDV");

        var badParc = OrderPaymentValidator.Validate(
            "DAV", isDraft: false, 100.00m,
            configuredEstacaoId: 3,
            [new OrderPaymentInputDto(19, "PIX", 100.00m, 3)],
            BuildAuthorizedPdvPayments());
        Assert.False(badParc.IsValid);
        Assert.Contains(badParc.Issues, i => i.Code == "INVALID_INSTALLMENTS");

        var minParc = OrderPaymentValidator.Validate(
            "DAV", isDraft: false, 50.00m,
            configuredEstacaoId: 3,
            [new OrderPaymentInputDto(12, "CARTAO", 50.00m, 3)],
            BuildAuthorizedPdvPayments());
        Assert.False(minParc.IsValid);
        Assert.Contains(minParc.Issues, i => i.Code == "MIN_INSTALLMENT_VALUE");
    }

    [Fact]
    public void PaymentValidator_AllowsCashChange_AndBlocksNonCashOverpayment()
    {
        var cashChange = OrderPaymentValidator.Validate(
            "DAV", isDraft: false, 85.00m,
            configuredEstacaoId: 3,
            [new OrderPaymentInputDto(1, "DINHEIRO", 100.00m, 1)],
            BuildAuthorizedPdvPayments());

        Assert.True(cashChange.IsValid);
        Assert.Equal(15.00m, cashChange.Troco);
        Assert.Equal(0m, cashChange.SaldoRestante);

        var orderWithChange = BuildSampleOrder() with
        {
            VrTotal = 85.00m,
            IdPgto = 1,
            PgtoDescricao = "DINHEIRO",
            Pagamentos = [new OrderPaymentInputDto(1, "DINHEIRO", 100.00m, 1)]
        };
        var doc = DataSnapProtocolMapper.BuildProcPedidoInvoke(
            orderWithChange,
            idPdvOrigem: 3,
            idPdvSelecionado: 3,
            pgtoAgendaMap: new Dictionary<long, long> { [1] = 23 });
        Assert.Equal(15.00m, doc.VrTroco);

        var cardOverpay = OrderPaymentValidator.Validate(
            "DAV", isDraft: false, 85.00m,
            configuredEstacaoId: 3,
            [new OrderPaymentInputDto(12, "CARTAO", 100.00m, 1)],
            BuildAuthorizedPdvPayments());

        Assert.False(cardOverpay.IsValid);
        Assert.Contains(cardOverpay.Issues, i => i.Code == "PAYMENT_OVERPAID_NO_CHANGE");
    }

    [Fact]
    public void PaymentValidator_BlocksWhenStationMissing()
    {
        var res = OrderPaymentValidator.Validate(
            "DAV", isDraft: false, 50.00m,
            configuredEstacaoId: null,
            [new OrderPaymentInputDto(1, "DINHEIRO", 50.00m, 1)],
            BuildAuthorizedPdvPayments());

        Assert.False(res.IsValid);
        Assert.Contains(res.Issues, i => i.Code == "STATION_REQUIRED");
    }

    [Fact]
    public void DataSnapProtocol_NeverFallsBackToSeller3771_AndSupportsPreDavOrcOs()
    {
        var baseOrder = BuildSampleOrder() with { IdVen = 2900 };
        var preDoc = DataSnapProtocolMapper.BuildProcPedidoInvoke(baseOrder with { Tipo = "PRE" }, 3, 3, nroPedido: "17");
        var davDoc = DataSnapProtocolMapper.BuildProcPedidoInvoke(baseOrder with { Tipo = "DAV" }, 3, 3, nroPedido: "351410");
        var orcDoc = DataSnapProtocolMapper.BuildProcPedidoInvoke(baseOrder with { Tipo = "ORCAMENTO" }, 3, 3, nroPedido: "3");
        var osDoc = DataSnapProtocolMapper.BuildProcPedidoInvoke(baseOrder with { Tipo = "OS" }, 3, 3, nroPedido: "2");

        Assert.Equal(2900, preDoc.IdVen);
        Assert.Equal(2900, preDoc.IdOpe);
        Assert.Equal("PRE", preDoc.Tipo);
        Assert.Equal("17", preDoc.NroPedido);

        Assert.Equal("DAV", davDoc.Tipo);
        Assert.Equal("351410", davDoc.NroPedido);

        Assert.Equal("ORC", orcDoc.Tipo);
        Assert.Equal("3", orcDoc.NroPedido);

        Assert.Equal("DAV-OS", osDoc.Tipo);
        Assert.Equal("2", osDoc.NroPedido);

        // Nunca cai silenciosamente em 3771 (BALCAO) quando IdVen=1
        var adminOrder = BuildSampleOrder() with { IdVen = 1 };
        var adminDoc = DataSnapProtocolMapper.BuildProcPedidoInvoke(adminOrder, 3, 3, nroPedido: "18");
        Assert.NotEqual(3771, adminDoc.IdVen);
        Assert.Equal(1, adminDoc.IdVen);
    }

    [Fact]
    public async Task DataSnapAdapter_BlocksTransmission_WhenGenNroPedidoReturnsZeroOrFails()
    {
        var procPedidoCalled = 0;
        var handler = new StubHttpHandler((req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"0"}]}""", Encoding.UTF8, "application/json")
                });
            }
            Interlocked.Increment(ref procPedidoCalled);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(false, null, null, null));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.Equal("NEREUS_SEQUENCE_ERROR", res.Code);
        Assert.Equal(0, procPedidoCalled);
    }

    [Fact]
    public async Task DataSnapAdapter_BlocksWhenSellerIdMissingOrInvalid()
    {
        var handler = new StubHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(false, null, null, null));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder() with { IdVen = 0 }, CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.Equal("SELLER_LINK_REQUIRED", res.Code);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task DataSnapAdapter_ConcurrentOrders_ReceiveDistinctSequentialNumbersFromGenNroPedido()
    {
        var seqCounter = 1000;
        var capturedNumbers = new System.Collections.Concurrent.ConcurrentBag<string>();

        var handler = new StubHttpHandler(async (req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
            {
                var next = Interlocked.Increment(ref seqCounter);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($$"""{"result":[{"Result":"{{next}}"}]}""", Encoding.UTF8, "application/json")
                };
            }

            var body = await req.Content!.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            var nro = doc.RootElement.GetProperty("NRO_PEDIDO").GetString()!;
            capturedNumbers.Add(nro);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"result":[{"ID_PEDIDO":"PED-{{nro}}"}]}""", Encoding.UTF8, "application/json")
            };
        });

        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(true, "PED-OK", "1001", "ABERTO"));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var tasks = Enumerable.Range(0, 10)
            .Select(_ => adapter.SendOrderAsync(BuildSampleOrder() with { OperationUuid = Guid.NewGuid().ToString() }, CancellationToken.None))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.True(r.Accepted));
        Assert.Equal(10, capturedNumbers.Count);
        Assert.Equal(10, capturedNumbers.Distinct().Count());
        Assert.DoesNotContain("0", capturedNumbers);
    }

    [Fact]
    public void BuildProcPedidoInvoke_Uses1BasedPaymentSequenceAndRealIdPdvPgto()
    {
        var order = BuildSampleOrder() with
        {
            Pagamentos =
            [
                new OrderPaymentInputDto(1, "DINHEIRO", 50m, 1),
                new OrderPaymentInputDto(12, "CARTAO", 50m, 2)
            ]
        };
        var pdvPgtoMap = new Dictionary<long, long> { [1] = 7, [12] = 8 };
        var agendaMap = new Dictionary<long, long> { [1] = 23, [12] = 24 };

        var doc = DataSnapProtocolMapper.BuildProcPedidoInvoke(
            order,
            idPdvOrigem: 3,
            pgtoAgendaMap: agendaMap,
            nroPedido: "17",
            pdvPgtoIdMap: pdvPgtoMap);

        Assert.Equal("17", doc.NroPedido);
        Assert.Equal(2, doc.VndPedidoPgto.Count);
        Assert.Equal(1, doc.VndPedidoPgto[0].Sequencia);
        Assert.Equal(7L, doc.VndPedidoPgto[0].IdPdvPgto);
        Assert.Equal(2, doc.VndPedidoPgto[1].Sequencia);
        Assert.Equal(8L, doc.VndPedidoPgto[1].IdPdvPgto);
    }

    [Fact]
    public async Task DataSnapAdapter_PreservesReservedNumberAfterCommunicationFailureAndReusesOnRetry()
    {
        var genCalls = 0;
        var procCalls = 0;
        string? secondProcNro = null;

        var handler = new StubHttpHandler(async (req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
            {
                genCalls++;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"77"}]}""", Encoding.UTF8, "application/json")
                };
            }

            procCalls++;
            var body = await req.Content!.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            var nro = doc.RootElement.GetProperty("NRO_PEDIDO").GetString();

            if (procCalls == 1)
                throw new HttpRequestException("Simulated network drop");

            secondProcNro = nro;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":[{"ID_PEDIDO":"OK-77"}]}""", Encoding.UTF8, "application/json")
            };
        });

        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(true, "OK-77", "77", "ABERTO"));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var order = BuildSampleOrder();
        var first = await adapter.SendOrderAsync(order, CancellationToken.None);
        Assert.False(first.Accepted);
        Assert.Null(first.ErpPedidoId);
        Assert.Equal("77", first.ReservedNroPedido); // número oficial preservado para recuperação
        Assert.Equal(1, genCalls);

        // Retry usando o número oficial preservado no pedido local -> NÃO chama GenNroPedido novamente
        var second = await adapter.SendOrderAsync(order with { ErpPedidoId = first.ReservedNroPedido }, CancellationToken.None);
        Assert.True(second.Accepted);
        Assert.Equal("77", second.ErpPedidoId);
        Assert.Equal("77", secondProcNro);
        Assert.Equal(1, genCalls);
    }

    [Fact]
    public async Task DataSnapAdapter_RejectsConfirmationWhenTotalsOrStatusIncompatible()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"88"}]}""", Encoding.UTF8, "application/json")
                });
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":[{"ID_PEDIDO":"OK-88"}]}""", Encoding.UTF8, "application/json")
            });
        });

        var mismatchLookup = new StubConfirmationLookup(new ErpOrderConfirmation(
            ConfirmedInErp: false,
            ErpPedidoId: "OK-88",
            NroPedido: "88",
            ErpStatus: "ABERTO",
            ItensCount: 1,
            PagamentosCount: 1,
            PagamentosTotal: 50m,
            PendenciaFinanceira: false,
            SemNumeracao: false,
            HeaderTotal: 100m,
            ItemsTotal: 100m,
            TotaisConciliados: false));

        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            mismatchLookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(), CancellationToken.None);
        Assert.False(res.Accepted);
        Assert.Equal("ERP_TOTALS_MISMATCH", res.Code);
    }

    [Fact]
    public void PaymentValidator_AllowsOrcCodeWithoutPaymentAndRejectsPastDueDate()
    {
        var pdvFormas = new[]
        {
            new FormaPagamentoDto(12, "CARTAO", "PRAZO", 6, 1, 30, 30, 0, 0, 0, 0, 10m)
        };

        var orcRes = OrderPaymentValidator.Validate("ORC", false, 150m, 3, Array.Empty<OrderPaymentInputDto>(), pdvFormas);
        Assert.True(orcRes.IsValid);

        var pastDue = OrderPaymentValidator.Validate(
            "PRE",
            false,
            150m,
            3,
            [new OrderPaymentInputDto(12, "CARTAO", 150m, 2, "2020-01-01")],
            pdvFormas);
        Assert.False(pastDue.IsValid);
        Assert.Contains(pastDue.Issues, i => i.Code == "PAST_DUE_DATE");
    }

    [Theory]
    [InlineData("DAV", "DAV")]
    [InlineData("PRE", "PRE")]
    [InlineData("OS", "DAV-OS")]
    [InlineData("DAV-OS", "DAV-OS")]
    [InlineData("ORC", "ORC")]
    [InlineData("ORCAMENTO", "ORC")]
    public void Modality_ResolvesStrictlyWithoutFallbackToPre(string input, string expected)
    {
        Assert.True(DataSnapProtocolMapper.TryResolveNativeOrderType(input, out var resolved, out var err));
        Assert.Equal(expected, resolved);
        Assert.Null(err);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("PEDIDO")]
    [InlineData("INVALIDA")]
    public async Task Modality_RejectsInvalidTypes_WithoutCallingHttpOrFallingBackToPre(string? invalidTipo)
    {
        Assert.False(DataSnapProtocolMapper.TryResolveNativeOrderType(invalidTipo, out _, out var err));
        Assert.False(string.IsNullOrWhiteSpace(err));

        var handler = new StubHttpHandler((_, _) => throw new InvalidOperationException("Não deve chamar HTTP para modalidade inválida!"));
        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(false, null, null, null));
        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(invalidTipo ?? ""), CancellationToken.None);
        Assert.False(res.Accepted);
        Assert.Equal("REJECTED_BUSINESS", res.Outcome);
        Assert.Equal("INVALID_ORDER_TYPE", res.Code);
        Assert.Equal(0, handler.CallCount);
    }

    [Theory]
    [InlineData("DAV", "DAV")]
    [InlineData("PRE", "PRE")]
    [InlineData("OS", "DAV-OS")]
    [InlineData("ORC", "ORC")]
    public async Task DataSnapAdapter_PreservesExactModality_AcrossGenNroPedidoProcPedidoAndLookup(
        string requestedTipo,
        string expectedNativeTipo)
    {
        string? genTabela = null;
        string? procTipo = null;

        var handler = new StubHttpHandler(async (req, _) =>
        {
            var body = await req.Content!.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
            {
                genTabela = doc.RootElement.GetProperty("TABELA").GetString();
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"12345"}]}""", Encoding.UTF8, "application/json")
                };
            }

            procTipo = doc.RootElement.GetProperty("TIPO").GetString();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":[{"ID_PEDIDO":"OK-MOD"}]}""", Encoding.UTF8, "application/json")
            };
        });

        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(
            ConfirmedInErp: true,
            ErpPedidoId: "OK-MOD",
            NroPedido: "12345",
            ErpStatus: "ABERTO",
            ErpTipo: expectedNativeTipo,
            TipoCompativel: true));

        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder(requestedTipo), CancellationToken.None);

        Assert.True(res.Accepted);
        Assert.Equal(expectedNativeTipo, genTabela);
        Assert.Equal(expectedNativeTipo, procTipo);
        Assert.Equal(expectedNativeTipo, lookup.LastExpectedNativeTipo);
    }

    [Fact]
    public async Task DataSnapAdapter_RejectsIntegration_WhenErpModalityMismatchesRequestedModality()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"999"}]}""", Encoding.UTF8, "application/json")
                });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":[{"ID_PEDIDO":"OK-MISMATCH"}]}""", Encoding.UTF8, "application/json")
            });
        });

        // Solicitou DAV mas ERP gravou PRE -> NUNCA pode confirmar como integrado!
        var lookup = new StubConfirmationLookup(new ErpOrderConfirmation(
            ConfirmedInErp: false,
            ErpPedidoId: "OK-MISMATCH",
            NroPedido: "999",
            ErpStatus: "ABERTO",
            ErpTipo: "PRE",
            TipoCompativel: false));

        var adapter = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            lookup,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res = await adapter.SendOrderAsync(BuildSampleOrder("DAV"), CancellationToken.None);

        Assert.False(res.Accepted);
        Assert.Equal("ERP_ORDER_TYPE_MISMATCH", res.Code);
        Assert.Contains("DAV", res.Message);
        Assert.Contains("PRE", res.Message);
    }

    [Fact]
    public void DataSnapProtocol_FillsIdVenOnHeaderAndAllItems_AndKeepsIdOpeSeparate()
    {
        var order = BuildSampleOrder("DAV") with
        {
            IdVen = 2900,
            IdOpe = 42,
            Itens =
            [
                new OrderItemInputDto(101, "Item 1", null, "UN", 1, 50m, 0, 10, false),
                new OrderItemInputDto(102, "Item 2", null, "UN", 2, 20m, 0, 10, false)
            ]
        };

        var doc = DataSnapProtocolMapper.BuildProcPedidoInvoke(
            order, idPdvOrigem: 3, nroPedido: "351410", idOpeOverride: order.IdOpe);

        Assert.Equal(2900, doc.IdVen);
        Assert.Equal(42, doc.IdOpe);
        Assert.All(doc.VndPedidoProd, item => Assert.Equal(2900, item.IdVen));
    }

    [Fact]
    public void LocalOperationalDb_PreservesOfflineOrderModalitySellerAndOperator()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"wdtech_offline_mod_{Guid.NewGuid():N}.db");
        var opts = new AppOptions { LocalDatabasePath = tempDb };
        var protector = new WdtechForcaVendas.Api.Security.CredentialProtector("strong-test-key-offline-mod-2026!!");
        var db = new WdtechForcaVendas.Api.Data.LocalOperationalDb(opts, protector, new ErpConnectionConfig());

        var opUuid = Guid.NewGuid().ToString();
        var req = new CreateLocalOrderRequest(
            opUuid, 205, "Cliente Offline", "DAV", 1, "DINHEIRO", 1, "Pedido offline", false, null, null,
            [new OrderItemInputDto(10, "Prod", null, "UN", 1, 50m, 0, 5, false)],
            IdVen: 2900,
            IdOpe: 42);
        var reval = new OrderRevalidationResultDto(true, false, 50m, 0m, 50m, []);

        db.UpsertLocalOrder(req, idEmp: 1, idVen: 2900, reval, idOpe: 42);
        var loaded = db.GetLocalOrder(opUuid, idEmp: 1, isPrivileged: true, idVen: 2900);

        Assert.NotNull(loaded);
        Assert.Equal("DAV", loaded!.Tipo);
        Assert.Equal(2900, loaded.IdVen);
        Assert.Equal(42, loaded.IdOpe);
    }

    [Fact]
    public async Task DataSnapAdapter_RejectsIntegration_WhenErpSellerOrOperatorMismatches()
    {
        var handler = new StubHttpHandler((req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("/PRV_TB_PDV/GenNroPedido/"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"result":[{"Result":"700"}]}""", Encoding.UTF8, "application/json")
                });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"result":[{"ID_PEDIDO":"OK-700"}]}""", Encoding.UTF8, "application/json")
            });
        });

        // Vendedor divergente no ERP
        var sellerMismatch = new StubConfirmationLookup(new ErpOrderConfirmation(
            ConfirmedInErp: false,
            ErpPedidoId: "OK-700",
            NroPedido: "700",
            ErpStatus: "ABERTO",
            IdVen: 3771,
            ErpTipo: "DAV",
            TipoCompativel: true,
            IdOpe: 326,
            VendedorCompativel: false,
            OperadorCompativel: true));

        var adapter1 = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            sellerMismatch,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res1 = await adapter1.SendOrderAsync(BuildSampleOrder("DAV") with { IdVen = 326, IdOpe = 326 }, CancellationToken.None);
        Assert.False(res1.Accepted);
        Assert.Equal("ERP_SELLER_MISMATCH", res1.Code);
        Assert.Equal(326L, sellerMismatch.LastExpectedIdVen);
        Assert.Equal(326L, sellerMismatch.LastExpectedIdOpe);

        // Operador divergente no ERP
        var opeMismatch = new StubConfirmationLookup(new ErpOrderConfirmation(
            ConfirmedInErp: false,
            ErpPedidoId: "OK-700",
            NroPedido: "700",
            ErpStatus: "ABERTO",
            IdVen: 326,
            ErpTipo: "DAV",
            TipoCompativel: true,
            IdOpe: 999,
            VendedorCompativel: true,
            OperadorCompativel: false));

        var adapter2 = new NereusIntegrationAdapter(
            new AppOptions { ErpWriteEnabled = true, NereusIntermediaryBaseUrl = "http://homolog-anserver.local:8888" },
            new StubHttpClientFactory(handler),
            opeMismatch,
            NullLogger<NereusIntegrationAdapter>.Instance);

        var res2 = await adapter2.SendOrderAsync(BuildSampleOrder("DAV") with { IdVen = 326, IdOpe = 326 }, CancellationToken.None);
        Assert.False(res2.Accepted);
        Assert.Equal("ERP_OPERATOR_MISMATCH", res2.Code);
    }
}
