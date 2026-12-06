using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Integration;

/// <summary>
/// Estruturas nativas do protocolo Embarcadero DataSnap REST rastreadas diretamente
/// no APK original (balcao1111.apk -> DSProxy.java, DSRESTConnection.java,
/// ConfigPreVenda.java, Venda.java, ConfigurarActivity.java e Atualizacao.java).
///
/// Evidências confirmadas na descompilação:
/// - Invocação: POST /datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_TB_PDV/ProcPedido/
/// - Corpo HTTP: TJSONObject raiz do pedido diretamente (sem wrapper _parameters, pois pProvider e MethodName vão na URL)
/// - ID_PEDIDO / ID_PEDIDO_PROD / ID_PEDIDO_PGTO: UUID em MAIÚSCULAS
/// - ID_PDV, ID_PDV_ORIGEM, ID_PDV_DIU, ID_PDV_FILTRA: ID da estação/PDV configurada
/// - ID_PDV_SELECIONADO: null por padrão (ou PDV destino quando selecionado explicitamente)
/// - VR_COBRADO / VR_PGTO / VR_PGTO_D / VR_PGTO_A: string numérica com vírgula decimal ("0,00")
/// - Consultas nativas: C_MB_TB_PDV (sem filtros) e C_MB_FN_PGTO (parâmetro ID_PDV DataType=24)
/// </summary>
public sealed record DataSnapProcPedidoDocument(
    [property: JsonPropertyName("ID_PEDIDO")] string IdPedido,
    [property: JsonPropertyName("ID_EMP")] long IdEmp,
    [property: JsonPropertyName("ID_EMP_ORIGEM")] long IdEmpOrigem,
    [property: JsonPropertyName("ID_PDV")] string? IdPdv,
    [property: JsonPropertyName("ID_PDV_ORIGEM")] string? IdPdvOrigem,
    [property: JsonPropertyName("ID_PDV_DIU")] string? IdPdvDiu,
    [property: JsonPropertyName("ID_PDV_FILTRA")] string? IdPdvFiltra,
    [property: JsonPropertyName("ID_PDV_SELECIONADO")] string? IdPdvSelecionado,
    [property: JsonPropertyName("ID_CLI")] long IdCli,
    [property: JsonPropertyName("ADC_NOME")] string AdcNome,
    [property: JsonPropertyName("ID_OPE")] long IdOpe,
    [property: JsonPropertyName("ID_VEN")] long IdVen,
    [property: JsonPropertyName("ID_PGTO")] long? IdPgto,
    [property: JsonPropertyName("TIPO")] string Tipo,
    [property: JsonPropertyName("TIPO_VENDA")] string TipoVenda,
    [property: JsonPropertyName("SITUACAO")] string Situacao,
    [property: JsonPropertyName("STATUS")] string Status,
    [property: JsonPropertyName("PEDIDO_TP_ORCA")] string PedidoTpOrca,
    [property: JsonPropertyName("DT_VENDA")] string DtVenda,
    [property: JsonPropertyName("HR_VENDA")] string HrVenda,
    [property: JsonPropertyName("HR_VENDA_FECHAMENTO")] string HrVendaFechamento,
    [property: JsonPropertyName("NRO_PEDIDO")] int NroPedido,
    [property: JsonPropertyName("VR_DESCONTO")] decimal VrDesconto,
    [property: JsonPropertyName("PER_DESCONTO")] decimal PerDesconto,
    [property: JsonPropertyName("VR_ACRESCIMO")] decimal VrAcrescimo,
    [property: JsonPropertyName("PER_ACRESCIMO")] decimal PerAcrescimo,
    [property: JsonPropertyName("VR_TROCO")] decimal VrTroco,
    [property: JsonPropertyName("VR_TAXA_SERVICO")] decimal VrTaxaServico,
    [property: JsonPropertyName("VR_BRINDE")] decimal VrBrinde,
    [property: JsonPropertyName("VR_ENTREGA")] decimal VrEntrega,
    [property: JsonPropertyName("VR_ANTECIPADO")] decimal VrAntecipado,
    [property: JsonPropertyName("VR_TOTAL")] decimal VrTotal,
    [property: JsonPropertyName("CNC")] string Cnc,
    [property: JsonPropertyName("CNCS")] string Cncs,
    [property: JsonPropertyName("AUTOMATICO")] string Automatico,
    [property: JsonPropertyName("SELECIONADO")] string Selecionado,
    [property: JsonPropertyName("NSU")] int Nsu,
    [property: JsonPropertyName("OBS")] string? Obs,
    [property: JsonPropertyName("CODIGO_INTEGRACAO")] string CodigoIntegracao,
    [property: JsonPropertyName("VND_PEDIDO_PROD")] IReadOnlyList<DataSnapVndPedidoProdItem> VndPedidoProd,
    [property: JsonPropertyName("VND_PEDIDO_PGTO")] IReadOnlyList<DataSnapVndPedidoPgtoItem> VndPedidoPgto,
    [property: JsonPropertyName("VND_PEDIDO_FNZ")] IReadOnlyList<object> VndPedidoFnz,
    [property: JsonPropertyName("VND_PEDIDO_PBM")] IReadOnlyList<object> VndPedidoPbm,
    [property: JsonPropertyName("VND_PEDIDO_AGE")] IReadOnlyList<object> VndPedidoAge,
    [property: JsonPropertyName("VND_PEDIDO_ENT")] IReadOnlyList<object> VndPedidoEnt,
    [property: JsonPropertyName("VND_PEDIDO_PROD_ENTREGA_FUTURA")] IReadOnlyList<object> VndPedidoProdEntregaFutura,
    [property: JsonPropertyName("VND_PEDIDO_PROMO_LOG")] IReadOnlyList<object> VndPedidoPromoLog,
    [property: JsonPropertyName("VND_PEDIDO_ADICIONAL")] IReadOnlyList<object> VndPedidoAdicional,
    [property: JsonPropertyName("VND_PEDIDO_HISTORICO")] IReadOnlyList<object> VndPedidoHistorico);

public sealed record DataSnapVndPedidoProdItem(
    [property: JsonPropertyName("ID_PEDIDO_PROD")] string IdPedidoProd,
    [property: JsonPropertyName("ID_PEDIDO")] string IdPedido,
    [property: JsonPropertyName("ID_EMP")] long IdEmp,
    [property: JsonPropertyName("ID_PDV")] string? IdPdv,
    [property: JsonPropertyName("ID_PDV_ORIGEM")] string? IdPdvOrigem,
    [property: JsonPropertyName("ID_TIPO_ESTOQUE")] string IdTipoEstoque,
    [property: JsonPropertyName("SEQUENCIA")] int Sequencia,
    [property: JsonPropertyName("ID_PROD")] long IdProd,
    [property: JsonPropertyName("ID_VEN")] long IdVen,
    [property: JsonPropertyName("EAN13")] string? Ean13,
    [property: JsonPropertyName("DT_VENDA")] string DtVenda,
    [property: JsonPropertyName("HR_VENDA")] string HrVenda,
    [property: JsonPropertyName("QTDE")] decimal Qtde,
    [property: JsonPropertyName("ID_FATORCX")] int IdFatorCx,
    [property: JsonPropertyName("QTDE_FATORCX")] int QtdeFatorCx,
    [property: JsonPropertyName("VR_ORIGEM")] decimal VrOrigem,
    [property: JsonPropertyName("VR_VENDA")] decimal VrVenda,
    [property: JsonPropertyName("PER_DESCONTO")] decimal PerDesconto,
    [property: JsonPropertyName("VR_DESCONTO")] decimal VrDesconto,
    [property: JsonPropertyName("PER_ACRESCIMO")] decimal PerAcrescimo,
    [property: JsonPropertyName("VR_ACRESCIMO")] decimal VrAcrescimo,
    [property: JsonPropertyName("VR_TOTAL")] decimal VrTotal,
    [property: JsonPropertyName("SITUACAO")] string Situacao,
    [property: JsonPropertyName("CNC")] string Cnc,
    [property: JsonPropertyName("CNCS")] string Cncs,
    [property: JsonPropertyName("BRINDE")] string Brinde,
    [property: JsonPropertyName("PROMOCAO")] string Promocao,
    [property: JsonPropertyName("MESCLAR")] string Mesclar,
    [property: JsonPropertyName("IMPRESSO")] string Impresso,
    [property: JsonPropertyName("REGISTRADO")] string Registrado,
    [property: JsonPropertyName("OBSERVACAO")] string? Observacao);

public sealed record DataSnapVndPedidoPgtoItem(
    [property: JsonPropertyName("ID_PEDIDO_PGTO")] string IdPedidoPgto,
    [property: JsonPropertyName("SEQUENCIA")] int Sequencia,
    [property: JsonPropertyName("ID_PEDIDO")] string IdPedido,
    [property: JsonPropertyName("ID_EMP")] long IdEmp,
    [property: JsonPropertyName("ID_PDV")] string? IdPdv,
    [property: JsonPropertyName("ID_PDV_ORIGEM")] string? IdPdvOrigem,
    [property: JsonPropertyName("ID_PDV_PGTO")] long? IdPdvPgto,
    [property: JsonPropertyName("ID_CLI_PADRAO")] long IdCliPadrao,
    [property: JsonPropertyName("ID_PGTO")] long? IdPgto,
    [property: JsonPropertyName("PARCELAS")] int Parcelas,
    [property: JsonPropertyName("VR_COBRADO")] string VrCobrado,
    [property: JsonPropertyName("VR_PGTO")] string VrPgto,
    [property: JsonPropertyName("VR_PGTO_D")] string VrPgtoD,
    [property: JsonPropertyName("VR_PGTO_A")] string VrPgtoA,
    [property: JsonPropertyName("VR_PGTO_T")] decimal VrPgtoT,
    [property: JsonPropertyName("TE_FECHA_AUTOMATICO")] string TeFechaAutomatico,
    [property: JsonPropertyName("PGTO_PROCESSADO")] string PgtoProcessado,
    [property: JsonPropertyName("VND_PEDIDO_PGTO_DET")] IReadOnlyList<object> VndPedidoPgtoDet,
    [property: JsonPropertyName("VND_PEDIDO_PGTO_TEF")] IReadOnlyList<object> VndPedidoPgtoTef,
    [property: JsonPropertyName("VND_PEDIDO_PGTO_PIX")] IReadOnlyList<object> VndPedidoPgtoPix);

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
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Caminho REST nativo gerado por DSRESTConnection.BuildRequestURL + CreateRequest para:
    /// ds.CallMethodOnServerJSON("PRV_TB_PDV", "ProcPedido", json)
    /// Nota: DataSnap REST exige %22 ao redor do método em POST para não prefixar "update".
    /// </summary>
    public const string DefaultCallMethodPath = "/datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_TB_PDV/ProcPedido/";
    public const string DefaultSearchDbxReaderPath = "/datasnap/rest/TDynamicServerModuleSession/SearchToDBXReader";
    public const string DefaultSearchXmlPath = "/datasnap/rest/TDynamicServerModuleSession/SearchToXML";
    public const string ProcPedidoProvider = "PRV_TB_PDV";
    public const string ProcPedidoMethodName = "ProcPedido";

    public static DataSnapProcPedidoDocument BuildProcPedidoInvoke(
        LocalOrderDto order,
        long? idPdvOrigem = null,
        long? idPdvSelecionado = null,
        long idTipoEstoque = 1)
    {
        var canonical = NereusOrderMapper.MapFromLocalOrder(order);
        var idPedidoUpper = order.OperationUuid.Trim().ToUpperInvariant();
        var pdvOrigemStr = idPdvOrigem.HasValue && idPdvOrigem.Value > 0 ? idPdvOrigem.Value.ToString(CultureInfo.InvariantCulture) : null;
        var pdvSelecionadoStr = idPdvSelecionado.HasValue && idPdvSelecionado.Value > 0 ? idPdvSelecionado.Value.ToString(CultureInfo.InvariantCulture) : null;
        var dtVendaBr = canonical.DtVenda.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var hrAtual = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var isOrcamento = string.Equals(order.Tipo, "ORCAMENTO", StringComparison.OrdinalIgnoreCase);

        var itens = canonical.Itens.Select(i => new DataSnapVndPedidoProdItem(
            IdPedidoProd: CreateDeterministicUpperUuid($"{idPedidoUpper}:PROD:{i.Sequencia}:{i.IdProd}"),
            IdPedido: idPedidoUpper,
            IdEmp: canonical.IdEmp,
            IdPdv: pdvOrigemStr,
            IdPdvOrigem: pdvOrigemStr,
            IdTipoEstoque: idTipoEstoque.ToString(CultureInfo.InvariantCulture),
            Sequencia: i.Sequencia,
            IdProd: i.IdProd,
            IdVen: canonical.IdVen,
            Ean13: i.Ean13,
            DtVenda: dtVendaBr,
            HrVenda: hrAtual,
            Qtde: i.Qtde,
            IdFatorCx: 1,
            QtdeFatorCx: 1,
            VrOrigem: Math.Round(i.VrVenda, 2),
            VrVenda: Math.Round(i.VrVenda, 2),
            PerDesconto: Math.Round(i.PerDesconto, 4),
            VrDesconto: Math.Round(i.VrDesconto, 2),
            PerAcrescimo: 0m,
            VrAcrescimo: 0m,
            VrTotal: Math.Round(i.VrTotal, 2),
            Situacao: "PRONTO",
            Cnc: "NAO",
            Cncs: "NAO",
            Brinde: "NAO",
            Promocao: "NAO",
            Mesclar: "NAO",
            Impresso: "SIM",
            Registrado: "NAO",
            Observacao: null)).ToList();

        var pgtos = canonical.Pagamentos.Select((p, idx) =>
        {
            var vrPgtoBr = FormatPtBrDecimal(Math.Round(p.VrPgto, 2));
            return new DataSnapVndPedidoPgtoItem(
                IdPedidoPgto: CreateDeterministicUpperUuid($"{idPedidoUpper}:PGTO:{idx}"),
                Sequencia: idx,
                IdPedido: idPedidoUpper,
                IdEmp: canonical.IdEmp,
                IdPdv: pdvOrigemStr,
                IdPdvOrigem: pdvOrigemStr,
                IdPdvPgto: null,
                IdCliPadrao: canonical.IdCli,
                IdPgto: p.IdPgto,
                Parcelas: p.Parcelas,
                VrCobrado: vrPgtoBr,
                VrPgto: vrPgtoBr,
                VrPgtoD: "0,00",
                VrPgtoA: "0,00",
                VrPgtoT: 0m,
                TeFechaAutomatico: "SIM",
                PgtoProcessado: "NAO",
                VndPedidoPgtoDet: [],
                VndPedidoPgtoTef: [],
                VndPedidoPgtoPix: []);
        }).ToList();

        return new DataSnapProcPedidoDocument(
            IdPedido: idPedidoUpper,
            IdEmp: canonical.IdEmp,
            IdEmpOrigem: canonical.IdEmp,
            IdPdv: pdvOrigemStr,
            IdPdvOrigem: pdvOrigemStr,
            IdPdvDiu: pdvOrigemStr,
            IdPdvFiltra: pdvOrigemStr,
            IdPdvSelecionado: pdvSelecionadoStr,
            IdCli: canonical.IdCli,
            AdcNome: order.ClienteNome,
            IdOpe: canonical.IdVen,
            IdVen: canonical.IdVen,
            IdPgto: canonical.Pagamentos.FirstOrDefault()?.IdPgto,
            Tipo: isOrcamento ? "ORC" : "PRE",
            TipoVenda: "L",
            Situacao: "PRONTO",
            Status: "ABERTO",
            PedidoTpOrca: isOrcamento ? "SIM" : "NAO",
            DtVenda: dtVendaBr,
            HrVenda: hrAtual,
            HrVendaFechamento: hrAtual,
            NroPedido: 0,
            VrDesconto: Math.Round(canonical.VrDesconto, 2),
            PerDesconto: Math.Round(canonical.PerDesconto, 4),
            VrAcrescimo: 0m,
            PerAcrescimo: 0m,
            VrTroco: 0m,
            VrTaxaServico: 0m,
            VrBrinde: 0m,
            VrEntrega: 0m,
            VrAntecipado: 0m,
            VrTotal: Math.Round(canonical.VrTotal, 2),
            Cnc: "NAO",
            Cncs: "NAO",
            Automatico: "NAO",
            Selecionado: "NAO",
            Nsu: 0,
            Obs: canonical.Observacoes,
            CodigoIntegracao: canonical.CodigoIntegracao,
            VndPedidoProd: itens,
            VndPedidoPgto: pgtos,
            VndPedidoFnz: [],
            VndPedidoPbm: [],
            VndPedidoAge: [],
            VndPedidoEnt: [],
            VndPedidoProdEntregaFutura: [],
            VndPedidoPromoLog: [],
            VndPedidoAdicional: [],
            VndPedidoHistorico: []);
    }

    /// <summary>
    /// Critério literal C_MB_TB_PDV confirmado em ConfigurarActivity.buscaEstacao() e Atualizacao.inserePDVLocal().
    /// </summary>
    public static DataSnapCriteriaEnvelope BuildEstacoesCriteria() =>
        new(
            ClassName: "TCriteria",
            SearchName: "C_MB_TB_PDV",
            CritList: [],
            OrdList: []);

    /// <summary>
    /// Critério literal C_MB_FN_PGTO com parâmetro ID_PDV (DataType=24) confirmado em Atualizacao.inserePGTOLocal().
    /// </summary>
    public static DataSnapCriteriaEnvelope BuildPagamentosByPdvCriteria(long idPdv) =>
        new(
            ClassName: "TCriteria",
            SearchName: "C_MB_FN_PGTO",
            CritList:
            [
                new DataSnapCriteriaParameter(
                    "TParameter",
                    "ID_PDV",
                    new DataSnapCriteriaParameterValue(24, idPdv.ToString(CultureInfo.InvariantCulture)))
            ],
            OrdList: []);

    public static DataSnapCriteriaEnvelope BuildOrderLookupCriteria(long idEmp, string candidateErpPedidoId) =>
        new(
            ClassName: "TCriteria",
            SearchName: "C_MB_VND_PEDIDOS",
            CritList:
            [
                new DataSnapCriteriaParameter("TParameter", "ID_EMP", new DataSnapCriteriaParameterValue(24, idEmp.ToString(CultureInfo.InvariantCulture))),
                new DataSnapCriteriaParameter("TParameter", "ID_PEDIDO", new DataSnapCriteriaParameterValue(24, candidateErpPedidoId))
            ],
            OrdList: []);

    public static string FormatPtBrDecimal(decimal value) =>
        value.ToString("0.00", PtBr);

    private static string CreateDeterministicUpperUuid(string seed)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        var guidBytes = new byte[16];
        Array.Copy(hash, guidBytes, 16);
        return new Guid(guidBytes).ToString().ToUpperInvariant();
    }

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
