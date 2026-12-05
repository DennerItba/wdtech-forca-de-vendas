using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using WdtechForcaVendas.Api.Configuration;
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
/// Adaptador de integração nativa preparado para o serviço intermediário do Nereus.
/// - Respeita estritamente ERP_WRITE_ENABLED=false sem abrir conexão nem simular confirmação.
/// - Exige ErpPedidoId efetivo devolvido pelo serviço intermediário para confirmar integração.
/// - Trata timeout, falhas transitórias com backoff exponencial, duplicidade (HTTP 409) e rejeições comerciais (4xx).
/// </summary>
public sealed class NereusIntegrationAdapter(
    AppOptions options,
    IHttpClientFactory httpClientFactory,
    ILogger<NereusIntegrationAdapter> logger) : INereusIntegrationAdapter
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public async Task<NereusIntegrationResult> SendOrderAsync(LocalOrderDto order, CancellationToken ct)
    {
        var envelope = NereusOrderMapper.MapFromLocalOrder(order);
        var payloadJson = JsonSerializer.Serialize(envelope, JsonOpts);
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
                Message: "Gravação no ANSG/Nereus desabilitada por segurança (ERP_WRITE_ENABLED=false). Pedido preservado na fila local aguardando homologação do serviço intermediário nativo do Nereus.",
                ErpPedidoId: null,
                HttpStatusCode: StatusCodes.Status423Locked,
                DurationMs: sw.ElapsedMilliseconds,
                AttemptsMade: 0,
                PayloadJson: payloadJson);
        }

        // 2. Validação de configuração do serviço intermediário (sem inventar endpoint!)
        if (string.IsNullOrWhiteSpace(options.NereusIntermediaryBaseUrl)
            || string.IsNullOrWhiteSpace(options.NereusOrderPath))
        {
            sw.Stop();
            return new NereusIntegrationResult(
                Accepted: false,
                BlockedBySafetyFlag: false,
                DuplicateReconciled: false,
                Outcome: "UNCONFIGURED",
                Code: "NEREUS_SERVICE_UNCONFIGURED",
                Message: "Endpoint nativo do serviço intermediário do Nereus ainda não configurado para homologação.",
                ErpPedidoId: null,
                HttpStatusCode: null,
                DurationMs: sw.ElapsedMilliseconds,
                AttemptsMade: 0,
                PayloadJson: payloadJson);
        }

        var maxRetries = Math.Clamp(options.NereusMaxRetries, 0, 4);
        var timeoutSec = Math.Clamp(options.NereusTimeoutSeconds, 2, 60);
        var targetUrl = $"{options.NereusIntermediaryBaseUrl.TrimEnd('/')}/{options.NereusOrderPath.TrimStart('/')}";

        var client = httpClientFactory.CreateClient("NereusIntermediary");
        int attempt = 0;

        while (attempt <= maxRetries)
        {
            attempt++;
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, targetUrl)
                {
                    Content = JsonContent.Create(envelope, options: JsonOpts)
                };
                req.Headers.Add("Idempotency-Key", order.OperationUuid);
                req.Headers.Add("X-WDTECH-Empresa", order.IdEmp.ToString());
                req.Headers.Add("X-WDTECH-Vendedor", order.IdVen.ToString());
                if (!string.IsNullOrWhiteSpace(options.NereusAuthToken))
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.NereusAuthToken);

                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

                using var resp = await client.SendAsync(req, cts.Token);
                var statusCode = (int)resp.StatusCode;
                NereusGatewayResponse? body = null;
                try
                {
                    body = await resp.Content.ReadFromJsonAsync<NereusGatewayResponse>(JsonOpts, cts.Token);
                }
                catch
                {
                    // Corpo não-JSON será tratado abaixo
                }

                // Caso 1: Sucesso (2xx) — exige ErpPedidoId efetivo devolvido pelo Nereus!
                if (resp.IsSuccessStatusCode)
                {
                    if (body is null || !body.Accepted || string.IsNullOrWhiteSpace(body.ErpPedidoId))
                    {
                        sw.Stop();
                        return new NereusIntegrationResult(
                            Accepted: false,
                            BlockedBySafetyFlag: false,
                            DuplicateReconciled: false,
                            Outcome: "REJECTED_PROTOCOL",
                            Code: "ERP_MISSING_ORDER_ID",
                            Message: "O serviço intermediário respondeu 2xx mas não retornou um identificador efetivo de pedido (ErpPedidoId). Confirmação recusada por segurança.",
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
                        DuplicateReconciled: body.DuplicateDetected,
                        Outcome: body.DuplicateDetected ? "DUPLICATE_RECONCILED" : "CONFIRMED",
                        Code: body.DuplicateDetected ? "ERP_DUPLICATE_RECONCILED" : "ERP_CONFIRMED",
                        Message: body.Message ?? $"Pedido confirmado no ERP Nereus (ID: {body.ErpPedidoId}).",
                        ErpPedidoId: body.ErpPedidoId,
                        HttpStatusCode: statusCode,
                        DurationMs: sw.ElapsedMilliseconds,
                        AttemptsMade: attempt,
                        PayloadJson: payloadJson);
                }

                // Caso 2: Duplicidade (409 Conflict) com ErpPedidoId já existente -> reconciliação idempotente
                if (resp.StatusCode == HttpStatusCode.Conflict && !string.IsNullOrWhiteSpace(body?.ErpPedidoId))
                {
                    sw.Stop();
                    return new NereusIntegrationResult(
                        Accepted: true,
                        BlockedBySafetyFlag: false,
                        DuplicateReconciled: true,
                        Outcome: "DUPLICATE_RECONCILED",
                        Code: "ERP_DUPLICATE_RECONCILED",
                        Message: body.Message ?? $"Duplicidade reconciliada de forma idempotente com pedido já existente no ERP ({body.ErpPedidoId}).",
                        ErpPedidoId: body.ErpPedidoId,
                        HttpStatusCode: statusCode,
                        DurationMs: sw.ElapsedMilliseconds,
                        AttemptsMade: attempt,
                        PayloadJson: payloadJson);
                }

                // Caso 3: Erro de negócio / validação 4xx (exceto 408/429) — NÃO fazer retry
                if (statusCode >= 400 && statusCode < 500 && statusCode != 408 && statusCode != 429)
                {
                    sw.Stop();
                    var criticas = body?.Criticas is { Count: > 0 } ? $" Críticas: {string.Join("; ", body.Criticas)}" : string.Empty;
                    return new NereusIntegrationResult(
                        Accepted: false,
                        BlockedBySafetyFlag: false,
                        DuplicateReconciled: false,
                        Outcome: "REJECTED_BUSINESS",
                        Code: body?.ErrorCode ?? $"NEREUS_HTTP_{statusCode}",
                        Message: (body?.Message ?? $"Rejeição comercial do Nereus (HTTP {statusCode}).") + criticas,
                        ErpPedidoId: null,
                        HttpStatusCode: statusCode,
                        DurationMs: sw.ElapsedMilliseconds,
                        AttemptsMade: attempt,
                        PayloadJson: payloadJson);
                }

                // Caso 4: Falha transitória / resultado desconhecido (5xx / 408 / 429)
                // Regra Sprint 4: NÃO repetir automaticamente sem comprovação formal de idempotência no Nereus!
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
                    Code: body?.ErrorCode ?? (unknownNoRetry ? "NEREUS_OUTCOME_UNKNOWN" : $"NEREUS_HTTP_{statusCode}"),
                    Message: body?.Message ?? (unknownNoRetry
                        ? $"Resultado desconhecido (HTTP {statusCode}). Reenvio automático bloqueado porque a idempotência no Nereus ainda não foi comprovada."
                        : $"Falha no serviço intermediário Nereus após {attempt} tentativa(s) (HTTP {statusCode})."),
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
                        ? $"Timeout ({timeoutSec}s) com resultado desconhecido. Reenvio automático desabilitado até comprovação de idempotência no Nereus."
                        : $"Timeout ({timeoutSec}s) ao comunicar com o serviço intermediário Nereus após {attempt} tentativa(s).",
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
                        ? $"Falha de rede com resultado desconhecido ({ex.Message}). Reenvio automático desabilitado até comprovação de idempotência no Nereus."
                        : $"Serviço intermediário Nereus inacessível após {attempt} tentativa(s): {ex.Message}",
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
            Outcome: "ERROR_TRANSPORT",
            Code: "NEREUS_RETRY_EXHAUSTED",
            Message: "Tentativas de integração esgotadas.",
            ErpPedidoId: null,
            HttpStatusCode: null,
            DurationMs: sw.ElapsedMilliseconds,
            AttemptsMade: attempt,
            PayloadJson: payloadJson);
    }
}
