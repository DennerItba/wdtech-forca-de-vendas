using System.Text.Json.Serialization;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Integration;

/// <summary>
/// Estruturas nativas do protocolo Embarcadero DataSnap REST identificadas no aplicativo
/// de balcão original (balcao1111.apk) e correlacionadas com C:\Nereus\Server\anServer.exe (:8888).
/// </summary>
public sealed record DataSnapRestInvokeEnvelope(
    [property: JsonPropertyName("_parameters")] IReadOnlyList<object> Parameters);

public sealed record DataSnapProcPedidoPayload(
    [property: JsonPropertyName("VND_PEDIDO")] DataSnapVndPedidoHeader VndPedido,
    [property: JsonPropertyName("VND_PEDIDO_PROD")] IReadOnlyList<DataSnapVndPedidoProdItem> VndPedidoProd,
    [property: JsonPropertyName("VND_PEDIDO_PGTO")] IReadOnlyList<DataSnapVndPedidoPgtoItem> VndPedidoPgto);

public sealed record DataSnapVndPedidoHeader(
    [property: JsonPropertyName("ID_EMP")] long IdEmp,
    [property: JsonPropertyName("ID_PDV")] long? IdPdv,
    [property: JsonPropertyName("ID_CLI")] long IdCli,
    [property: JsonPropertyName("ID_VEN")] long IdVen,
    [property: JsonPropertyName("TIPO")] string Tipo, // DAV | ORC
    [property: JsonPropertyName("DT_VENDA")] string DtVenda,
    [property: JsonPropertyName("HR_VENDA")] string HrVenda,
    [property: JsonPropertyName("VR_DESCONTO")] decimal VrDesconto,
    [property: JsonPropertyName("PER_DESCONTO")] decimal PerDesconto,
    [property: JsonPropertyName("VR_TOTAL")] decimal VrTotal,
    [property: JsonPropertyName("OBS")] string? Obs,
    [property: JsonPropertyName("CODIGO_INTEGRACAO")] string CodigoIntegracao);

public sealed record DataSnapVndPedidoProdItem(
    [property: JsonPropertyName("SEQUENCIA")] int Sequencia,
    [property: JsonPropertyName("ID_PDV")] long? IdPdv,
    [property: JsonPropertyName("ID_PROD")] long IdProd,
    [property: JsonPropertyName("EAN13")] string? Ean13,
    [property: JsonPropertyName("QTDE")] decimal Qtde,
    [property: JsonPropertyName("VR_VENDA")] decimal VrVenda,
    [property: JsonPropertyName("PER_DESCONTO")] decimal PerDesconto,
    [property: JsonPropertyName("VR_DESCONTO")] decimal VrDesconto,
    [property: JsonPropertyName("VR_TOTAL")] decimal VrTotal);

public sealed record DataSnapVndPedidoPgtoItem(
    [property: JsonPropertyName("SEQUENCIA")] int Sequencia,
    [property: JsonPropertyName("ID_PDV")] long? IdPdv,
    [property: JsonPropertyName("ID_PGTO")] long? IdPgto,
    [property: JsonPropertyName("PARCELAS")] int Parcelas,
    [property: JsonPropertyName("VR_PGTO")] decimal VrPgto,
    [property: JsonPropertyName("VR_PGTO_D")] decimal VrPgtoD = 0m,
    [property: JsonPropertyName("VR_PGTO_A")] decimal VrPgtoA = 0m,
    [property: JsonPropertyName("VR_PGTO_T")] decimal VrPgtoT = 0m);

public sealed record DataSnapCriteriaParameterValue(
    [property: JsonPropertyName("DataType")] int DataType,
    [property: JsonPropertyName("Value")] string Value);

public sealed record DataSnapCriteriaParameter(
    [property: JsonPropertyName("ClassName")] string ClassName,
    [property: JsonPropertyName("PropName")] string PropName,
    [property: JsonPropertyName("Value")] DataSnapCriteriaParameterValue Value);

public sealed record DataSnapCriteriaEnvelope(
    [property: JsonPropertyName("ClassName")] string ClassName,
    [property: JsonPropertyName("SearchName")] string SearchName,
    [property: JsonPropertyName("CritList")] IReadOnlyList<DataSnapCriteriaParameter> CritList,
    [property: JsonPropertyName("OrdList")] IReadOnlyList<object> OrdList);

public sealed record ErpOrderConfirmation(
    bool ConfirmedInErp,
    string? ErpPedidoId,
    string? NroPedido,
    string? ErpStatus);

/// <summary>
/// Consulta efetiva de confirmação no ERP Nereus (somente leitura).
/// Um pedido NUNCA é confirmado apenas por resposta HTTP 200 do serviço intermediário.
/// </summary>
public interface IErpOrderConfirmationLookup
{
    Task<ErpOrderConfirmation> ConfirmOrderExistsAsync(
        long idEmp,
        string operationUuid,
        string? candidateErpPedidoId,
        CancellationToken ct);
}

public static class DataSnapProtocolMapper
{
    public const string DefaultCallMethodPath = "/datasnap/rest/TDynamicServerModuleSession/CallMethodOnServerJSON";
    public const string DefaultSearchXmlPath = "/datasnap/rest/TDynamicServerModuleSession/SearchToXML";
    public const string ProcPedidoMethodName = "ProcPedido";

    public static DataSnapRestInvokeEnvelope BuildProcPedidoInvoke(LocalOrderDto order, long? idPdv = null)
    {
        var canonical = NereusOrderMapper.MapFromLocalOrder(order);

        var header = new DataSnapVndPedidoHeader(
            IdEmp: canonical.IdEmp,
            IdPdv: idPdv,
            IdCli: canonical.IdCli,
            IdVen: canonical.IdVen,
            Tipo: canonical.TipoNereus,
            DtVenda: canonical.DtVenda.ToString("yyyy-MM-dd"),
            HrVenda: DateTime.Now.ToString("HH:mm:ss"),
            VrDesconto: Math.Round(canonical.VrDesconto, 2),
            PerDesconto: Math.Round(canonical.PerDesconto, 4),
            VrTotal: Math.Round(canonical.VrTotal, 2),
            Obs: canonical.Observacoes,
            CodigoIntegracao: canonical.CodigoIntegracao);

        var itens = canonical.Itens.Select(i => new DataSnapVndPedidoProdItem(
            Sequencia: i.Sequencia,
            IdPdv: idPdv,
            IdProd: i.IdProd,
            Ean13: i.Ean13,
            Qtde: i.Qtde,
            VrVenda: i.VrVenda,
            PerDesconto: i.PerDesconto,
            VrDesconto: i.VrDesconto,
            VrTotal: i.VrTotal)).ToList();

        var pgtos = canonical.Pagamentos.Select((p, idx) => new DataSnapVndPedidoPgtoItem(
            Sequencia: idx + 1,
            IdPdv: idPdv,
            IdPgto: p.IdPgto,
            Parcelas: p.Parcelas,
            VrPgto: p.VrPgto)).ToList();

        var payload = new DataSnapProcPedidoPayload(header, itens, pgtos);
        return new DataSnapRestInvokeEnvelope([ProcPedidoMethodName, payload]);
    }

    public static DataSnapCriteriaEnvelope BuildOrderLookupCriteria(long idEmp, string candidateErpPedidoId) =>
        new(
            ClassName: "TCriteria",
            SearchName: "C_MB_VND_PEDIDOS",
            CritList:
            [
                new DataSnapCriteriaParameter("TParameter", "ID_EMP", new DataSnapCriteriaParameterValue(24, idEmp.ToString())),
                new DataSnapCriteriaParameter("TParameter", "ID_PEDIDO", new DataSnapCriteriaParameterValue(24, candidateErpPedidoId))
            ],
            OrdList: []);

    public static (string? SessionId, DateTime? ExpiresAtUtc) ParsePragmaSession(IEnumerable<string> pragmaHeaders)
    {
        string? sessionId = null;
        DateTime? expiresAt = null;

        foreach (var raw in pragmaHeaders)
        {
            foreach (var part in raw.Split(',', ';'))
            {
                var trimmed = part.Trim();
                if (trimmed.StartsWith("dssession=", StringComparison.OrdinalIgnoreCase))
                {
                    sessionId = trimmed["dssession=".Length..].Trim();
                }
                else if (trimmed.StartsWith("dssessionexpires=", StringComparison.OrdinalIgnoreCase)
                    && long.TryParse(trimmed["dssessionexpires=".Length..].Trim(), out var ms) && ms > 0)
                {
                    expiresAt = DateTime.UtcNow.AddMilliseconds(ms);
                }
            }
        }

        return (sessionId, expiresAt);
    }
}
