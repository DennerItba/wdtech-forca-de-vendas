using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Integration;

/// <summary>
/// Envelope canônico mapeado diretamente sobre os campos reais de
/// vnd_pedido, vnd_pedido_prod, vnd_pedido_pgto e vnd_pedido_integracao do ANSG (Nereus).
/// </summary>
public sealed record NereusOrderEnvelope(
    string CodigoIntegracao, // OperationUuid (idempotência -> vnd_pedido.codigo_integracao)
    long IdEmp,              // cg_emp.id_emp
    long IdVen,              // fn_pes.id_pes (vendedor)
    long IdCli,              // fn_pes.id_pes (cliente)
    string TipoNereus,       // DAV (pedido) | ORC (orçamento) — valores reais de vnd_pedido.tipo
    DateOnly DtVenda,
    decimal Subtotal,
    decimal VrDesconto,
    decimal PerDesconto,
    decimal VrTotal,
    string? Observacoes,
    IReadOnlyList<NereusOrderItemEnvelope> Itens,
    IReadOnlyList<NereusOrderPaymentEnvelope> Pagamentos);

public sealed record NereusOrderItemEnvelope(
    int Sequencia,
    long IdProd,
    string? Ean13,
    string Unidade,
    decimal Qtde,
    decimal VrVenda,
    decimal PerDesconto,
    decimal VrDesconto,
    decimal VrTotal,
    bool UsaAtacado);

public sealed record NereusOrderPaymentEnvelope(
    long? IdPgto,
    string? Descricao,
    int Parcelas,
    decimal VrPgto);

public sealed record NereusGatewayResponse(
    bool Accepted,
    bool DuplicateDetected,
    string? ErpPedidoId,
    string? ErpNroPedido,
    string? ErpStatus,
    string? ErrorCode,
    string? Message,
    IReadOnlyList<string>? Criticas);

public static class NereusOrderMapper
{
    public static NereusOrderEnvelope MapFromLocalOrder(LocalOrderDto order)
    {
        var tipoNereus = DataSnapProtocolMapper.TryResolveNativeOrderType(order.Tipo, out var resolved, out _)
            ? resolved
            : (order.Tipo ?? string.Empty).Trim().ToUpperInvariant();

        var itens = order.Itens.Select((item, index) =>
        {
            var bruto = Math.Round(item.PrecoUnitario * item.Quantidade, 2);
            var desc = Math.Round(bruto * (item.DescontoPct / 100m), 2);
            var liq = Math.Max(0m, bruto - desc);

            return new NereusOrderItemEnvelope(
                Sequencia: index + 1,
                IdProd: item.IdProd,
                Ean13: item.Ean13,
                Unidade: item.Unidade,
                Qtde: item.Quantidade,
                VrVenda: item.PrecoUnitario,
                PerDesconto: item.DescontoPct,
                VrDesconto: desc,
                VrTotal: liq,
                UsaAtacado: item.UsaAtacado);
        }).ToList();

        var pagamentos = new List<NereusOrderPaymentEnvelope>
        {
            new(
                IdPgto: order.IdPgto,
                Descricao: order.PgtoDescricao,
                Parcelas: Math.Max(1, order.Parcelas),
                VrPgto: order.VrTotal)
        };

        return new NereusOrderEnvelope(
            CodigoIntegracao: order.OperationUuid,
            IdEmp: order.IdEmp,
            IdVen: order.IdVen,
            IdCli: order.IdCli,
            TipoNereus: tipoNereus,
            DtVenda: DateOnly.FromDateTime(order.CreatedAtUtc),
            Subtotal: order.Subtotal,
            VrDesconto: order.VrDesconto,
            PerDesconto: order.PerDesconto,
            VrTotal: order.VrTotal,
            Observacoes: order.Observacoes,
            Itens: itens,
            Pagamentos: pagamentos);
    }
}
