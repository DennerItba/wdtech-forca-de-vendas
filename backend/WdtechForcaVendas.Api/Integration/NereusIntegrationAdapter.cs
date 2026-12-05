using WdtechForcaVendas.Api.Configuration;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Integration;

public sealed record NereusIntegrationResult(
    bool Accepted,
    bool BlockedBySafetyFlag,
    string Code,
    string Message,
    string? ErpPedidoId);

public interface INereusIntegrationAdapter
{
    Task<NereusIntegrationResult> SendOrderAsync(LocalOrderDto order, CancellationToken ct);
}

/// <summary>
/// Adaptador preparado para integração nativa com o Nereus (venda de balcão / vnd_pedido_integracao).
/// Enquanto ERP_WRITE_ENABLED=false, bloqueia estritamente qualquer gravação no ANSG
/// e NUNCA simula uma confirmação de pedido integrado.
/// </summary>
public sealed class NereusIntegrationAdapter(AppOptions options, ILogger<NereusIntegrationAdapter> logger)
    : INereusIntegrationAdapter
{
    public Task<NereusIntegrationResult> SendOrderAsync(LocalOrderDto order, CancellationToken ct)
    {
        if (!options.ErpWriteEnabled)
        {
            logger.LogWarning(
                "Bloqueio de segurança ativo (ERP_WRITE_ENABLED=false). Pedido {OperationUuid} não enviado ao Nereus.",
                order.OperationUuid);

            return Task.FromResult(new NereusIntegrationResult(
                Accepted: false,
                BlockedBySafetyFlag: true,
                Code: "ERP_WRITE_DISABLED",
                Message: "Gravação no ANSG/Nereus desabilitada por segurança (ERP_WRITE_ENABLED=false). Pedido preservado na fila local aguardando homologação do serviço intermediário do Nereus.",
                ErpPedidoId: null));
        }

        // Quando homologado (FASE 6), este ponto encaminhará o payload assinado com idempotência (OperationUuid)
        // para o serviço intermediário nativo do Nereus, que permanece responsável pelas regras comerciais,
        // triggers (func_trg_vnd_pedido_mobile_dupli / func_trg_vnd_pedido_verif_status), estoque e faturamento.
        if (string.IsNullOrWhiteSpace(options.NereusIntermediaryBaseUrl))
        {
            return Task.FromResult(new NereusIntegrationResult(
                Accepted: false,
                BlockedBySafetyFlag: false,
                Code: "NEREUS_SERVICE_UNCONFIGURED",
                Message: "Serviço intermediário nativo do Nereus ainda não configurado para homologação.",
                ErpPedidoId: null));
        }

        return Task.FromResult(new NereusIntegrationResult(
            Accepted: false,
            BlockedBySafetyFlag: false,
            Code: "NEREUS_HOMOLOGATION_PENDING",
            Message: "Endpoint nativo do Nereus aguardando validação de protocolo de homologação.",
            ErpPedidoId: null));
    }
}
