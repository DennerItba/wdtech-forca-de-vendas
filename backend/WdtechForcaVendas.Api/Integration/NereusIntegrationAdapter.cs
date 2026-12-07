using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Data;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Integration;

public sealed record NereusIntegrationResult(
    bool Accepted,
    bool BlockedBySafetyFlag,
    bool DuplicateReconciled,
    string Outcome,
    string Code,
    string Message,
    string? ErpPedidoId,
    int? HttpStatusCode,
    long DurationMs,
    int AttemptsMade,
    string PayloadJson,
    string? ReservedNroPedido = null);

public interface INereusIntegrationAdapter
{
    Task<NereusIntegrationResult> SendOrderAsync(LocalOrderDto order, CancellationToken ct);
}

/// <summary>
/// Cliente C# nativo compatível com Embarcadero Delphi DataSnap REST (anServer.exe :8888):
/// - Invoca POST /datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_TB_PDV/ProcPedido/
///   enviando diretamente o TJSONObject raiz do pedido (formato exato rastreado no balcao1111.apk).
/// - Gerencia autenticação HTTP Basic e sessão DataSnap (Pragma: dssession=...).
/// - NUNCA confirma pedido apenas por HTTP 200: exige confirmação efetiva via IErpOrderConfirmationLookup.
/// - Respeita estritamente ERP_WRITE_ENABLED=false e política no-retry sem idempotência comprovada.
/// </summary>
public sealed class NereusIntegrationAdapter(
    AppOptions options,
    IHttpClientFactory httpClientFactory,
    IErpOrderConfirmationLookup confirmationLookup,
    ILogger<NereusIntegrationAdapter> logger,
    LocalOperationalDb? localDb = null) : INereusIntegrationAdapter
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly object _sessionLock = new();
    private string? _dsSessionId;
    private DateTime _dsSessionExpiresUtc = DateTime.MinValue;

    public async Task<NereusIntegrationResult> SendOrderAsync(LocalOrderDto order, CancellationToken ct)
    {
        var erpCfg = localDb?.GetErpConfig();
        var dsCfgPre = localDb?.GetNereusDataSnapConfig() ?? new NereusDataSnapConfig
        {
            BaseUrl = options.NereusIntermediaryBaseUrl,
            OrderPath = options.NereusOrderPath,
            Username = options.NereusDataSnapUsername,
            Password = options.NereusDataSnapPassword,
            AuthToken = options.NereusAuthToken
        };
        var normalizedPgtos = OrderPaymentValidator.NormalizePayments(
            order.Pagamentos, order.IdPgto, order.PgtoDescricao, order.Parcelas, order.VrTotal);
        var pgtoAgendaMap = new Dictionary<long, long>();
        var pdvPgtoIdMap = new Dictionary<long, long>();
        foreach (var pg in normalizedPgtos)
        {
            if (pg.IdPgto > 0 && !pgtoAgendaMap.ContainsKey(pg.IdPgto))
            {
                var ag = await confirmationLookup.GetPgtoAgendaIdAsync(erpCfg?.EstacaoId, pg.IdPgto, ct)
                    ?? await FetchPgtoAgendaFromDataSnapAsync(dsCfgPre, erpCfg?.EstacaoId, pg.IdPgto, ct);
                if (ag.HasValue && ag.Value > 0)
                    pgtoAgendaMap[pg.IdPgto] = ag.Value;
            }
            if (pg.IdPgto > 0 && !pdvPgtoIdMap.ContainsKey(pg.IdPgto))
            {
                var pdvPgtoId = await confirmationLookup.GetPdvPgtoIdAsync(erpCfg?.EstacaoId, pg.IdPgto, ct);
                if (pdvPgtoId.HasValue && pdvPgtoId.Value > 0)
                    pdvPgtoIdMap[pg.IdPgto] = pdvPgtoId.Value;
            }
        }
        long? idAgendaPgto = normalizedPgtos.FirstOrDefault() is { IdPgto: > 0 } firstPg
            && pgtoAgendaMap.TryGetValue(firstPg.IdPgto, out var firstAg)
            ? firstAg
            : null;
        var prodDptoMap = new Dictionary<long, long>();
        foreach (var item in order.Itens)
        {
            if (!prodDptoMap.ContainsKey(item.IdProd))
            {
                var dpto = await confirmationLookup.GetProdDptoIdAsync(item.IdProd, ct);
                if (dpto.HasValue && dpto.Value > 0)
                    prodDptoMap[item.IdProd] = dpto.Value;
            }
        }
        if (order.IdEmp <= 0 || order.IdCli <= 0 || order.IdVen <= 0)
        {
            var code = order.IdVen <= 0 ? "SELLER_LINK_REQUIRED" : "COMMERCIAL_IDENTITY_INVALID";
            var msg = order.IdVen <= 0
                ? "Usuário sem vendedor válido vinculado no Nereus. Regularize o vínculo do vendedor antes de finalizar a venda."
                : "Identificação comercial incompleta (empresa ou cliente inválido). Revise o pedido antes de finalizar.";
            return new NereusIntegrationResult(
                Accepted: false,
                BlockedBySafetyFlag: false,
                DuplicateReconciled: false,
                Outcome: "REJECTED_BUSINESS",
                Code: code,
                Message: msg,
                ErpPedidoId: null,
                HttpStatusCode: StatusCodes.Status422UnprocessableEntity,
                DurationMs: 0,
                AttemptsMade: 0,
                PayloadJson: "{}");
        }

        if (!DataSnapProtocolMapper.TryResolveNativeOrderType(order.Tipo, out var nativeTipo, out var tipoErr))
        {
            return new NereusIntegrationResult(
                Accepted: false,
                BlockedBySafetyFlag: false,
                DuplicateReconciled: false,
                Outcome: "REJECTED_BUSINESS",
                Code: "INVALID_ORDER_TYPE",
                Message: tipoErr ?? $"Modalidade de pedido '{order.Tipo}' inválida. Utilize DAV, PRE, OS (DAV-OS) ou ORC.",
                ErpPedidoId: null,
                HttpStatusCode: StatusCodes.Status422UnprocessableEntity,
                DurationMs: 0,
                AttemptsMade: 0,
                PayloadJson: "{}");
        }

        var dataSnapInvoke = DataSnapProtocolMapper.BuildProcPedidoInvoke(
            order,
            idPdvOrigem: erpCfg?.EstacaoId,
            idPdvSelecionado: erpCfg?.PdvSelecionadoId,
            idAgendaPgto: idAgendaPgto,
            prodDptoMap: prodDptoMap,
            pgtoAgendaMap: pgtoAgendaMap,
            pdvPgtoIdMap: pdvPgtoIdMap,
            idOpeOverride: order.IdOpe);
        var payloadJson = JsonSerializer.Serialize(dataSnapInvoke, JsonOpts);
        var sw = Stopwatch.StartNew();

        // 1. Trava obrigatória de segurança — NUNCA grava nem simula confirmação enquanto false
        if (!options.ErpWriteEnabled)
        {
            sw.Stop();
            logger.LogWarning(
                "Bloqueio de segurança ativo (ERP_WRITE_ENABLED=false). Pedido {OperationUuid} preservado localmente.",
                order.OperationUuid);

            return new NereusIntegrationResult(
                Accepted: false,
                BlockedBySafetyFlag: true,
                DuplicateReconciled: false,
                Outcome: "BLOCKED_SAFETY",
                Code: "ERP_WRITE_DISABLED",
                Message: "Envio ao Nereus temporariamente pausado pelo administrador. Pedido pendente de envio.",
                ErpPedidoId: null,
                HttpStatusCode: StatusCodes.Status423Locked,
                DurationMs: sw.ElapsedMilliseconds,
                AttemptsMade: 0,
                PayloadJson: payloadJson);
        }

        // 2. Validação do endereço e credenciais cifradas (AES-256-GCM) do anServer DataSnap
        var dsCfg = localDb?.GetNereusDataSnapConfig() ?? new NereusDataSnapConfig
        {
            BaseUrl = options.NereusIntermediaryBaseUrl,
            OrderPath = options.NereusOrderPath,
            Username = options.NereusDataSnapUsername,
            Password = options.NereusDataSnapPassword,
            AuthToken = options.NereusAuthToken
        };

        if (string.IsNullOrWhiteSpace(dsCfg.BaseUrl))
        {
            sw.Stop();
            return new NereusIntegrationResult(
                Accepted: false,
                BlockedBySafetyFlag: false,
                DuplicateReconciled: false,
                Outcome: "UNCONFIGURED",
                Code: "NEREUS_SERVICE_UNCONFIGURED",
                Message: "Aguardando conexão com o servidor.",
                ErpPedidoId: null,
                HttpStatusCode: null,
                DurationMs: sw.ElapsedMilliseconds,
                AttemptsMade: 0,
                PayloadJson: payloadJson);
        }

        var path = string.IsNullOrWhiteSpace(dsCfg.OrderPath)
            ? DataSnapProtocolMapper.DefaultCallMethodPath
            : dsCfg.OrderPath;
        var targetUrl = $"{dsCfg.BaseUrl.TrimEnd('/')}/{path.TrimStart('/')}";
        var maxRetries = Math.Clamp(options.NereusMaxRetries, 0, 4);
        var timeoutSec = Math.Clamp(options.NereusTimeoutSeconds, 2, 60);

        var client = httpClientFactory.CreateClient("NereusIntermediary");

        // 3. Solicita numeração sequencial oficial ao Nereus via PRV_TB_PDV.GenNroPedido (TB_SEQUENCIA FOR UPDATE)
        // Nunca gera numeração paralela, nunca usa MAX+1 e nunca envia NRO_PEDIDO=0.
        // Em recuperação após falha de comunicação, reaproveita numeração oficial já reservada para este UUID.
        string? officialNroPedido = null;
        if (DataSnapProtocolMapper.IsValidCommercialNumber(order.ErpPedidoId)
            && !Guid.TryParse(order.ErpPedidoId, out _))
        {
            officialNroPedido = order.ErpPedidoId!.Trim();
        }
        else
        {
            var (seqOk, generatedNro, seqErr, seqHttp) = await RequestOfficialOrderNumberAsync(
                client, dsCfg, nativeTipo, order.IdEmp, timeoutSec, ct);
            if (!seqOk || !DataSnapProtocolMapper.IsValidCommercialNumber(generatedNro))
            {
                sw.Stop();
                var msg = !string.IsNullOrWhiteSpace(seqErr)
                    ? $"Não foi possível obter a numeração oficial do pedido no Nereus: {seqErr}"
                    : "Não foi possível obter a numeração oficial do pedido no Nereus.";
                logger.LogError(
                    "Falha ao obter numeração oficial via PRV_TB_PDV.GenNroPedido (Tipo={Tipo}, Emp={Emp}, UUID={Uuid}): {Err}",
                    nativeTipo, order.IdEmp, order.OperationUuid, msg);
                return new NereusIntegrationResult(
                    Accepted: false,
                    BlockedBySafetyFlag: false,
                    DuplicateReconciled: false,
                    Outcome: "REJECTED_PROTOCOL",
                    Code: "NEREUS_SEQUENCE_ERROR",
                    Message: msg,
                    ErpPedidoId: null,
                    HttpStatusCode: seqHttp,
                    DurationMs: sw.ElapsedMilliseconds,
                    AttemptsMade: 0,
                    PayloadJson: payloadJson);
            }
            officialNroPedido = generatedNro!.Trim();
        }

        dataSnapInvoke = DataSnapProtocolMapper.BuildProcPedidoInvoke(
            order,
            idPdvOrigem: erpCfg?.EstacaoId,
            idPdvSelecionado: erpCfg?.PdvSelecionadoId,
            idAgendaPgto: idAgendaPgto,
            prodDptoMap: prodDptoMap,
            pgtoAgendaMap: pgtoAgendaMap,
            nroPedido: officialNroPedido,
            pdvPgtoIdMap: pdvPgtoIdMap,
            idOpeOverride: order.IdOpe);
        payloadJson = JsonSerializer.Serialize(dataSnapInvoke, JsonOpts);

        int attempt = 0;

        while (attempt <= maxRetries)
        {
            attempt++;
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, targetUrl)
                {
                    Content = new StringContent(payloadJson, Encoding.UTF8, "text/plain")
                };
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                req.Headers.Add("Idempotency-Key", order.OperationUuid);
                AttachDataSnapAuthAndSession(req, dsCfg);

                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

                using var resp = await client.SendAsync(req, cts.Token);
                var statusCode = (int)resp.StatusCode;
                CaptureDataSnapSession(resp);

                var rawBody = await resp.Content.ReadAsStringAsync(cts.Token);

                // Sessão expirada / 401 -> limpa sessão
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                {
                    ClearSession();
                    sw.Stop();
                    return new NereusIntegrationResult(
                        Accepted: false,
                        BlockedBySafetyFlag: false,
                        DuplicateReconciled: false,
                        Outcome: "REJECTED_BUSINESS",
                        Code: "DATASNAP_UNAUTHORIZED",
                        Message: "Pedido não enviado: falha na autenticação com o servidor Nereus.",
                        ErpPedidoId: null,
                        HttpStatusCode: statusCode,
                        DurationMs: sw.ElapsedMilliseconds,
                        AttemptsMade: attempt,
                        PayloadJson: payloadJson);
                }

                // Resposta 2xx do DataSnap: interpretar {"result":[...]} e CONFIRMAR EFETIVAMENTE NO ERP
                if (resp.IsSuccessStatusCode)
                {
                    var (parsedOk, candidateId, parsedMsg) = ParseDataSnapResult(rawBody, order.OperationUuid.ToUpperInvariant());
                    if (!parsedOk || string.IsNullOrWhiteSpace(candidateId))
                    {
                        sw.Stop();
                        return new NereusIntegrationResult(
                            Accepted: false,
                            BlockedBySafetyFlag: false,
                            DuplicateReconciled: false,
                            Outcome: "REJECTED_PROTOCOL",
                            Code: "ERP_MISSING_ORDER_ID",
                            Message: !string.IsNullOrWhiteSpace(parsedMsg)
                                ? $"Pedido não enviado: {parsedMsg}"
                                : "Aguardando confirmação do Nereus.",
                            ErpPedidoId: null,
                            HttpStatusCode: statusCode,
                            DurationMs: sw.ElapsedMilliseconds,
                            AttemptsMade: attempt,
                            PayloadJson: payloadJson);
                    }

                    // Regra Sprint 6: NUNCA confirmar apenas pelo HTTP 200 — consultar efetivamente o ERP!
                    var confirmation = await confirmationLookup.ConfirmOrderExistsAsync(
                        order.IdEmp,
                        order.OperationUuid,
                        candidateId,
                        ct,
                        expectedNativeTipo: nativeTipo,
                        expectedIdVen: order.IdVen,
                        expectedIdOpe: order.IdOpe);

                    if (!confirmation.ConfirmedInErp
                        || string.IsNullOrWhiteSpace(confirmation.ErpPedidoId)
                        || confirmation.SemNumeracao
                        || confirmation.PendenciaFinanceira
                        || !confirmation.TotaisConciliados
                        || !confirmation.VinculoComercialValido
                        || !confirmation.SituacaoCompativel
                        || !confirmation.TipoCompativel
                        || !confirmation.VendedorCompativel
                        || !confirmation.OperadorCompativel)
                    {
                        sw.Stop();
                        var failCode = !confirmation.TipoCompativel
                            ? "ERP_ORDER_TYPE_MISMATCH"
                            : !confirmation.VendedorCompativel
                                ? "ERP_SELLER_MISMATCH"
                                : !confirmation.OperadorCompativel
                                    ? "ERP_OPERATOR_MISMATCH"
                                    : confirmation.SemNumeracao
                                        ? "ERP_ORDER_NUMBER_ZERO"
                                        : confirmation.PendenciaFinanceira
                                            ? "ERP_FINANCIAL_PENDING"
                                            : !confirmation.TotaisConciliados
                                                ? "ERP_TOTALS_MISMATCH"
                                                : !confirmation.VinculoComercialValido
                                                    ? "ERP_COMMERCIAL_LINK_MISMATCH"
                                                    : !confirmation.SituacaoCompativel
                                                        ? "ERP_STATUS_INCOMPATIBLE"
                                                        : "ERP_CONFIRMATION_NOT_FOUND";
                        var failMsg = !confirmation.TipoCompativel
                            ? $"Modalidade divergente no Nereus: esperado {nativeTipo}, gravado {confirmation.ErpTipo ?? "desconhecido"}. Pedido não marcado como integrado."
                            : !confirmation.VendedorCompativel
                                ? $"Vendedor divergente no Nereus: esperado #{order.IdVen}, gravado #{confirmation.IdVen ?? 0}. Pedido não marcado como integrado."
                                : !confirmation.OperadorCompativel
                                    ? $"Operador divergente no Nereus: esperado #{order.IdOpe ?? order.IdVen}, gravado #{confirmation.IdOpe ?? 0}. Pedido não marcado como integrado."
                                    : confirmation.SemNumeracao
                                        ? "Pedido gravado sem numeração comercial válida no Nereus. Verifique na Gestão de Pedidos."
                                        : confirmation.PendenciaFinanceira
                                            ? "Pedido gravado no Nereus sem pagamento registrado."
                                            : !confirmation.TotaisConciliados
                                                ? "Divergência entre totais de cabeçalho, itens e pagamentos no Nereus."
                                                : "Aguardando confirmação do Nereus.";
                        return new NereusIntegrationResult(
                            Accepted: false,
                            BlockedBySafetyFlag: false,
                            DuplicateReconciled: false,
                            Outcome: "OUTCOME_UNKNOWN_NO_RETRY",
                            Code: failCode,
                            Message: failMsg,
                            ErpPedidoId: null,
                            HttpStatusCode: statusCode,
                            DurationMs: sw.ElapsedMilliseconds,
                            AttemptsMade: attempt,
                            PayloadJson: payloadJson,
                            ReservedNroPedido: officialNroPedido);
                    }

                    sw.Stop();
                    var nroReal = DataSnapProtocolMapper.IsValidCommercialNumber(confirmation.NroPedido)
                        ? confirmation.NroPedido!.Trim()
                        : officialNroPedido;
                    return new NereusIntegrationResult(
                        Accepted: true,
                        BlockedBySafetyFlag: false,
                        DuplicateReconciled: false,
                        Outcome: "CONFIRMED",
                        Code: "ERP_CONFIRMED",
                        Message: $"Pedido enviado com sucesso! Nº Nereus: {nroReal}.",
                        ErpPedidoId: nroReal,
                        HttpStatusCode: statusCode,
                        DurationMs: sw.ElapsedMilliseconds,
                        AttemptsMade: attempt,
                        PayloadJson: payloadJson);
                }

                // Conflito 409: tentar confirmação efetiva de duplicidade no ERP
                if (resp.StatusCode == HttpStatusCode.Conflict)
                {
                    var (_, candidateId, _) = ParseDataSnapResult(rawBody, order.OperationUuid.ToUpperInvariant());
                    var confirmation = await confirmationLookup.ConfirmOrderExistsAsync(
                        order.IdEmp, order.OperationUuid, candidateId, ct,
                        expectedNativeTipo: nativeTipo, expectedIdVen: order.IdVen, expectedIdOpe: order.IdOpe);

                    if (confirmation.ConfirmedInErp && !string.IsNullOrWhiteSpace(confirmation.ErpPedidoId))
                    {
                        sw.Stop();
                        return new NereusIntegrationResult(
                            Accepted: true,
                            BlockedBySafetyFlag: false,
                            DuplicateReconciled: true,
                            Outcome: "DUPLICATE_RECONCILED",
                            Code: "ERP_DUPLICATE_RECONCILED",
                            Message: $"Duplicidade reconciliada e confirmada efetivamente no ERP ({confirmation.ErpPedidoId}).",
                            ErpPedidoId: confirmation.ErpPedidoId,
                            HttpStatusCode: statusCode,
                            DurationMs: sw.ElapsedMilliseconds,
                            AttemptsMade: attempt,
                            PayloadJson: payloadJson);
                    }
                }

                // Erro 4xx de negócio (sem retry)
                if (statusCode >= 400 && statusCode < 500 && statusCode != 408 && statusCode != 429)
                {
                    var dsErr4xx = TryExtractDataSnapError(rawBody);
                    logger.LogWarning(
                        "ProcPedido recusado (HTTP {Status}) em {DurationMs}ms para {Uuid}: {Error}",
                        statusCode, sw.ElapsedMilliseconds, order.OperationUuid, dsErr4xx ?? rawBody);
                    sw.Stop();
                    return new NereusIntegrationResult(
                        Accepted: false,
                        BlockedBySafetyFlag: false,
                        DuplicateReconciled: false,
                        Outcome: "REJECTED_BUSINESS",
                        Code: $"DATASNAP_HTTP_{statusCode}",
                        Message: !string.IsNullOrWhiteSpace(dsErr4xx)
                            ? $"Pedido não enviado: {dsErr4xx}"
                            : $"Pedido não enviado: recusado pelo Nereus (código {statusCode}).",
                        ErpPedidoId: null,
                        HttpStatusCode: statusCode,
                        DurationMs: sw.ElapsedMilliseconds,
                        AttemptsMade: attempt,
                        PayloadJson: payloadJson);
                }

                // Erro 5xx do DataSnap: logar erro real, verificar se gravou no ANSG e devolver causa exata
                var dsErr5xx = TryExtractDataSnapError(rawBody);
                logger.LogError(
                    "ProcPedido retornou HTTP {Status} em {DurationMs}ms para {Uuid}. URL={Url}. Resposta={Body}",
                    statusCode, sw.ElapsedMilliseconds, order.OperationUuid, targetUrl,
                    rawBody.Length > 1000 ? rawBody[..1000] : rawBody);

                var postErrConfirm = await confirmationLookup.ConfirmOrderExistsAsync(
                    order.IdEmp, order.OperationUuid, order.OperationUuid.ToUpperInvariant(), ct,
                    expectedNativeTipo: nativeTipo, expectedIdVen: order.IdVen, expectedIdOpe: order.IdOpe);
                if (postErrConfirm.ConfirmedInErp && !string.IsNullOrWhiteSpace(postErrConfirm.ErpPedidoId))
                {
                    sw.Stop();
                    var nroConf = !string.IsNullOrWhiteSpace(postErrConfirm.NroPedido)
                        ? postErrConfirm.NroPedido
                        : postErrConfirm.ErpPedidoId;
                    return new NereusIntegrationResult(
                        Accepted: true,
                        BlockedBySafetyFlag: false,
                        DuplicateReconciled: true,
                        Outcome: "CONFIRMED",
                        Code: "ERP_CONFIRMED",
                        Message: $"Pedido enviado com sucesso! Nº Nereus: {nroConf}.",
                        ErpPedidoId: nroConf,
                        HttpStatusCode: statusCode,
                        DurationMs: sw.ElapsedMilliseconds,
                        AttemptsMade: attempt,
                        PayloadJson: payloadJson);
                }

                // Se o DataSnap retornou mensagem explícita {"error":"..."} e o pedido NÃO existe no ANSG,
                // trata como rejeição diagnóstica (não trava em resultado_desconhecido)
                if (!string.IsNullOrWhiteSpace(dsErr5xx))
                {
                    sw.Stop();
                    return new NereusIntegrationResult(
                        Accepted: false,
                        BlockedBySafetyFlag: false,
                        DuplicateReconciled: false,
                        Outcome: "REJECTED_BUSINESS",
                        Code: $"DATASNAP_HTTP_{statusCode}",
                        Message: $"Pedido não enviado: {dsErr5xx}",
                        ErpPedidoId: null,
                        HttpStatusCode: statusCode,
                        DurationMs: sw.ElapsedMilliseconds,
                        AttemptsMade: attempt,
                        PayloadJson: payloadJson);
                }

                // Resultado desconhecido (5xx sem corpo de erro) — sem retry automático enquanto NereusIdempotencyVerified=false
                if (options.NereusIdempotencyVerified && attempt <= maxRetries)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), ct);
                    continue;
                }

                sw.Stop();
                var unknownNoRetry = !options.NereusIdempotencyVerified && statusCode >= 500;
                return new NereusIntegrationResult(
                    Accepted: false,
                    BlockedBySafetyFlag: false,
                    DuplicateReconciled: false,
                    Outcome: unknownNoRetry ? "OUTCOME_UNKNOWN_NO_RETRY" : "ERROR_TRANSPORT",
                    Code: unknownNoRetry ? "NEREUS_OUTCOME_UNKNOWN" : $"DATASNAP_HTTP_{statusCode}",
                    Message: unknownNoRetry
                        ? "Aguardando confirmação do Nereus."
                        : "Aguardando conexão com o servidor.",
                    ErpPedidoId: null,
                    HttpStatusCode: statusCode,
                    DurationMs: sw.ElapsedMilliseconds,
                    AttemptsMade: attempt,
                    PayloadJson: payloadJson,
                    ReservedNroPedido: officialNroPedido);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                if (options.NereusIdempotencyVerified && attempt <= maxRetries)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), ct);
                    continue;
                }

                sw.Stop();
                var noRetry = !options.NereusIdempotencyVerified;
                return new NereusIntegrationResult(
                    Accepted: false,
                    BlockedBySafetyFlag: false,
                    DuplicateReconciled: false,
                    Outcome: noRetry ? "OUTCOME_UNKNOWN_NO_RETRY" : "TIMEOUT",
                    Code: noRetry ? "NEREUS_TIMEOUT_NO_RETRY" : "NEREUS_TIMEOUT",
                    Message: "Aguardando conexão com o servidor.",
                    ErpPedidoId: null,
                    HttpStatusCode: StatusCodes.Status504GatewayTimeout,
                    DurationMs: sw.ElapsedMilliseconds,
                    AttemptsMade: attempt,
                    PayloadJson: payloadJson,
                    ReservedNroPedido: officialNroPedido);
            }
            catch (HttpRequestException)
            {
                if (options.NereusIdempotencyVerified && attempt <= maxRetries)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), ct);
                    continue;
                }

                sw.Stop();
                var noRetry = !options.NereusIdempotencyVerified;
                return new NereusIntegrationResult(
                    Accepted: false,
                    BlockedBySafetyFlag: false,
                    DuplicateReconciled: false,
                    Outcome: noRetry ? "OUTCOME_UNKNOWN_NO_RETRY" : "ERROR_TRANSPORT",
                    Code: noRetry ? "NEREUS_NETWORK_NO_RETRY" : "NEREUS_UNREACHABLE",
                    Message: "Aguardando conexão com o servidor.",
                    ErpPedidoId: null,
                    HttpStatusCode: StatusCodes.Status503ServiceUnavailable,
                    DurationMs: sw.ElapsedMilliseconds,
                    AttemptsMade: attempt,
                    PayloadJson: payloadJson,
                    ReservedNroPedido: officialNroPedido);
            }
        }

        sw.Stop();
        return new NereusIntegrationResult(
            Accepted: false,
            BlockedBySafetyFlag: false,
            DuplicateReconciled: false,
            Outcome: "OUTCOME_UNKNOWN_NO_RETRY",
            Code: "NEREUS_RETRY_EXHAUSTED",
            Message: "Tentativas de integração esgotadas.",
            ErpPedidoId: null,
            HttpStatusCode: null,
            DurationMs: sw.ElapsedMilliseconds,
            AttemptsMade: attempt,
            PayloadJson: payloadJson);
    }

    private async Task<long?> FetchPgtoAgendaFromDataSnapAsync(
        NereusDataSnapConfig dsCfg,
        long? idPdv,
        long idPgto,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(dsCfg.BaseUrl) || !idPdv.HasValue || idPdv.Value <= 0)
            return null;
        try
        {
            var critJson = JsonSerializer.Serialize(DataSnapProtocolMapper.BuildPagamentosByPdvCriteria(idPdv.Value));
            var url = $"{dsCfg.BaseUrl.TrimEnd('/')}{DataSnapProtocolMapper.DefaultSearchDbxReaderPath}/{Uri.EscapeDataString(critJson)}/";
            var client = httpClientFactory.CreateClient("NereusIntermediary");
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            AttachDataSnapAuthAndSession(req, dsCfg);
            using var resp = await client.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("result", out var res) || res.GetArrayLength() == 0)
                return null;
            var tbl = res[0];
            if (!tbl.TryGetProperty("ID_PGTO", out var pgArr) || !tbl.TryGetProperty("ID_AGENDA", out var agArr))
                return null;
            for (var i = 0; i < pgArr.GetArrayLength() && i < agArr.GetArrayLength(); i++)
            {
                if (pgArr[i].TryGetInt64(out var pId) && pId == idPgto && agArr[i].TryGetInt64(out var aId))
                    return aId;
            }
        }
        catch
        {
            // fallback silencioso
        }
        return null;
    }

    /// <summary>
    /// Invoca a rotina oficial do Nereus (anServer.exe -> PRV_TB_PDV.GenNroPedido)
    /// que executa TRN_CD_SEQUENCIA sobre TB_SEQUENCIA com SELECT ... FOR UPDATE.
    /// Seguro para vendas simultâneas e aplicável a PRE, DAV, ORC e DAV-OS.
    /// </summary>
    public async Task<(bool Ok, string? NroPedido, string? Error, int? HttpStatus)> RequestOfficialOrderNumberAsync(
        HttpClient client,
        NereusDataSnapConfig dsCfg,
        string nativeTipo,
        long idEmp,
        int timeoutSec,
        CancellationToken ct)
    {
        var genUrl = $"{dsCfg.BaseUrl.TrimEnd('/')}/{DataSnapProtocolMapper.DefaultGenNroPedidoPath.TrimStart('/')}";
        // Ordem posicional exata lida por GenNroPedido (TJSONObject.Get(0)=TABELA, Get(1)=ID_EMP)
        var reqBody = $"{{\"TABELA\":\"{nativeTipo}\",\"ID_EMP\":\"{idEmp}\"}}";
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, genUrl)
            {
                Content = new StringContent(reqBody, Encoding.UTF8, "application/json")
            };
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            AttachDataSnapAuthAndSession(req, dsCfg);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

            using var resp = await client.SendAsync(req, cts.Token);
            var status = (int)resp.StatusCode;
            CaptureDataSnapSession(resp);
            var raw = await resp.Content.ReadAsStringAsync(cts.Token);

            if (resp.StatusCode == HttpStatusCode.Unauthorized)
            {
                ClearSession();
                return (false, null, "Falha de autenticação DataSnap ao solicitar número do pedido.", status);
            }
            if (!resp.IsSuccessStatusCode)
            {
                return (false, null, $"Servidor Nereus retornou HTTP {status} em GenNroPedido.", status);
            }

            var (ok, nro, err) = DataSnapProtocolMapper.ParseGenNroPedidoResponse(raw);
            return (ok, nro, err, status);
        }
        catch (TaskCanceledException)
        {
            return (false, null, "Tempo limite excedido ao obter numeração sequencial no Nereus.", null);
        }
        catch (HttpRequestException ex)
        {
            return (false, null, $"Sem comunicação com o servidor Nereus para gerar numeração ({ex.Message}).", null);
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message, null);
        }
    }

    private void AttachDataSnapAuthAndSession(HttpRequestMessage req, NereusDataSnapConfig dsCfg)
    {
        if (!string.IsNullOrWhiteSpace(dsCfg.Username))
        {
            var creds = $"{dsCfg.Username}:{dsCfg.Password}";
            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(creds));
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        }
        else if (!string.IsNullOrWhiteSpace(dsCfg.AuthToken))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", dsCfg.AuthToken);
        }
        else
        {
            // Comportamento padrão nativo do DSRESTConnection.java (balcao1111.apk linha 392)
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", "Og==");
        }

        lock (_sessionLock)
        {
            if (!string.IsNullOrWhiteSpace(_dsSessionId) && DateTime.UtcNow < _dsSessionExpiresUtc)
            {
                req.Headers.TryAddWithoutValidation("Pragma", $"dssession={_dsSessionId}");
            }
        }
    }

    private void CaptureDataSnapSession(HttpResponseMessage resp)
    {
        if (!resp.Headers.TryGetValues("Pragma", out var pragmas))
            return;

        var (sid, exp) = DataSnapProtocolMapper.ParsePragmaSession(pragmas);
        if (string.IsNullOrWhiteSpace(sid)) return;

        lock (_sessionLock)
        {
            _dsSessionId = sid;
            _dsSessionExpiresUtc = exp ?? DateTime.UtcNow.AddMinutes(15);
        }
    }

    private void ClearSession()
    {
        lock (_sessionLock)
        {
            _dsSessionId = null;
            _dsSessionExpiresUtc = DateTime.MinValue;
        }
    }

    /// <summary>
    /// Interpreta o envelope padrão Embarcadero DataSnap REST: {"result": [ { "ID_PEDIDO": "...", ... } ]}.
    /// Quando ProcPedido retorna {"result":[{}]} ou {"result":[null]} sem "error", utiliza o UUID enviado
    /// como candidato EXCLUSIVAMENTE para confirmação efetiva na tabela public.vnd_pedido.
    /// </summary>
    private static (bool Ok, string? CandidateId, string? Message) ParseDataSnapResult(
        string rawJson,
        string? sentOrderUuidUpper = null)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
            return (false, null, "Resposta vazia do DataSnap.");

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;

            if (root.TryGetProperty("error", out var errEl))
                return (false, null, errEl.GetString() ?? "Erro retornado pelo DataSnap.");

            JsonElement payload = root;
            bool hasResultArray = root.TryGetProperty("result", out var resArr)
                && resArr.ValueKind == JsonValueKind.Array
                && resArr.GetArrayLength() > 0;

            if (hasResultArray)
            {
                payload = resArr[0];
            }

            if (payload.ValueKind == JsonValueKind.Object)
            {
                string? id = TryGetStringIgnoreCase(payload, "ID_PEDIDO")
                    ?? TryGetStringIgnoreCase(payload, "erpPedidoId")
                    ?? TryGetStringIgnoreCase(payload, "id_pedido");
                string? msg = TryGetStringIgnoreCase(payload, "MENSAGEM")
                    ?? TryGetStringIgnoreCase(payload, "message");
                if (!string.IsNullOrWhiteSpace(id))
                    return (true, id, msg);

                if (hasResultArray && !string.IsNullOrWhiteSpace(sentOrderUuidUpper))
                    return (true, sentOrderUuidUpper, msg);

                return (false, null, msg);
            }

            if (payload.ValueKind == JsonValueKind.String)
            {
                var val = payload.GetString();
                return (!string.IsNullOrWhiteSpace(val), val, null);
            }

            if (hasResultArray && (payload.ValueKind == JsonValueKind.Null || payload.ValueKind == JsonValueKind.True)
                && !string.IsNullOrWhiteSpace(sentOrderUuidUpper))
            {
                return (true, sentOrderUuidUpper, null);
            }

            return (false, null, "Formato de resposta DataSnap não reconhecido.");
        }
        catch
        {
            return (false, null, "Resposta DataSnap não é um JSON válido.");
        }
    }

    private static string? TryExtractDataSnapError(string rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody)) return null;
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            if (doc.RootElement.TryGetProperty("error", out var err))
                return err.GetString()?.Trim();
            if (doc.RootElement.TryGetProperty("message", out var msg))
                return msg.GetString()?.Trim();
        }
        catch
        {
            // Se não for JSON, devolve trecho de texto plano sem HTML longo
            var trimmed = rawBody.Trim();
            if (!trimmed.StartsWith('<') && trimmed.Length <= 240)
                return trimmed;
        }
        return null;
    }

    private static string? TryGetStringIgnoreCase(JsonElement obj, string name)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return prop.Value.ValueKind switch
                {
                    JsonValueKind.String => prop.Value.GetString(),
                    JsonValueKind.Number => prop.Value.GetRawText(),
                    _ => null
                };
            }
        }
        return null;
    }
}
