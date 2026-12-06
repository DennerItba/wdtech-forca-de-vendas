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
    string PayloadJson);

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
        var dataSnapInvoke = DataSnapProtocolMapper.BuildProcPedidoInvoke(
            order,
            idPdvOrigem: erpCfg?.EstacaoId,
            idPdvSelecionado: erpCfg?.PdvSelecionadoId);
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
                Message: "Gravação no ANSG/Nereus desabilitada por segurança (ERP_WRITE_ENABLED=false). Pedido preservado na fila local aguardando instância Nereus de homologação isolada.",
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
                Message: "URL base do serviço DataSnap anServer (homologação isolada) não configurada.",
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
                        Message: "Autenticação Basic/Sessão DataSnap recusada pelo anServer (HTTP 401).",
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
                            Message: parsedMsg ?? "O DataSnap respondeu 2xx sem retornar identificador efetivo do pedido (ID_PEDIDO). Confirmação recusada.",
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
                        ct);

                    if (!confirmation.ConfirmedInErp || string.IsNullOrWhiteSpace(confirmation.ErpPedidoId))
                    {
                        sw.Stop();
                        return new NereusIntegrationResult(
                            Accepted: false,
                            BlockedBySafetyFlag: false,
                            DuplicateReconciled: false,
                            Outcome: "OUTCOME_UNKNOWN_NO_RETRY",
                            Code: "ERP_CONFIRMATION_NOT_FOUND",
                            Message: $"O DataSnap respondeu HTTP {statusCode} (candidato {candidateId}), porém a consulta efetiva no ERP não localizou o pedido. Marcado como 'resultado_desconhecido' para reconciliação.",
                            ErpPedidoId: null,
                            HttpStatusCode: statusCode,
                            DurationMs: sw.ElapsedMilliseconds,
                            AttemptsMade: attempt,
                            PayloadJson: payloadJson);
                    }

                    sw.Stop();
                    return new NereusIntegrationResult(
                        Accepted: true,
                        BlockedBySafetyFlag: false,
                        DuplicateReconciled: false,
                        Outcome: "CONFIRMED",
                        Code: "ERP_CONFIRMED",
                        Message: $"Pedido confirmado efetivamente no ERP Nereus (ID: {confirmation.ErpPedidoId}, Nro: {confirmation.NroPedido ?? "-"}, Status: {confirmation.ErpStatus ?? "-"}).",
                        ErpPedidoId: confirmation.ErpPedidoId,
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
                        order.IdEmp, order.OperationUuid, candidateId, ct);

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
                    sw.Stop();
                    return new NereusIntegrationResult(
                        Accepted: false,
                        BlockedBySafetyFlag: false,
                        DuplicateReconciled: false,
                        Outcome: "REJECTED_BUSINESS",
                        Code: $"DATASNAP_HTTP_{statusCode}",
                        Message: $"Rejeição comercial do anServer DataSnap (HTTP {statusCode}).",
                        ErpPedidoId: null,
                        HttpStatusCode: statusCode,
                        DurationMs: sw.ElapsedMilliseconds,
                        AttemptsMade: attempt,
                        PayloadJson: payloadJson);
                }

                // Resultado desconhecido (5xx) — sem retry automático enquanto NereusIdempotencyVerified=false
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
                        ? $"Resultado desconhecido do anServer (HTTP {statusCode}). Reenvio automático bloqueado até reconciliação."
                        : $"Falha no serviço DataSnap anServer após {attempt} tentativa(s) (HTTP {statusCode}).",
                    ErpPedidoId: null,
                    HttpStatusCode: statusCode,
                    DurationMs: sw.ElapsedMilliseconds,
                    AttemptsMade: attempt,
                    PayloadJson: payloadJson);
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
                    Message: noRetry
                        ? $"Timeout ({timeoutSec}s) com resultado desconhecido. Reenvio bloqueado até reconciliação no ERP."
                        : $"Timeout ({timeoutSec}s) ao comunicar com o DataSnap anServer após {attempt} tentativa(s).",
                    ErpPedidoId: null,
                    HttpStatusCode: StatusCodes.Status504GatewayTimeout,
                    DurationMs: sw.ElapsedMilliseconds,
                    AttemptsMade: attempt,
                    PayloadJson: payloadJson);
            }
            catch (HttpRequestException ex)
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
                    Message: noRetry
                        ? $"Falha de rede com resultado desconhecido ({ex.Message}). Reenvio bloqueado até reconciliação."
                        : $"Serviço DataSnap anServer inacessível após {attempt} tentativa(s): {ex.Message}",
                    ErpPedidoId: null,
                    HttpStatusCode: StatusCodes.Status503ServiceUnavailable,
                    DurationMs: sw.ElapsedMilliseconds,
                    AttemptsMade: attempt,
                    PayloadJson: payloadJson);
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
