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
    [property: JsonPropertyName("NRO_PEDIDO")] string NroPedido,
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
    [property: JsonPropertyName("TOKEN_ID")] string? TokenId,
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
    [property: JsonPropertyName("VND_PEDIDO_HISTORICO")] IReadOnlyList<object> VndPedidoHistorico)
{
    [JsonExtensionData]
    public Dictionary<string, object?>? ExtraFields { get; init; }
}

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
    [property: JsonPropertyName("OBSERVACAO")] string? Observacao,
    [property: JsonPropertyName("TOKEN_ID")] string? TokenId,
    [property: JsonPropertyName("VND_PEDIDO_PROD_DESC")] IReadOnlyList<object> VndPedidoProdDesc,
    [property: JsonPropertyName("VND_PEDIDO_PROD_DESC_VERBA")] IReadOnlyList<object> VndPedidoProdDescVerba,
    [property: JsonPropertyName("VND_PEDIDO_PROD_LOG")] IReadOnlyList<object> VndPedidoProdLog,
    [property: JsonPropertyName("VND_PEDIDO_PROD_COMP_ITEM")] IReadOnlyList<object> VndPedidoProdCompItem,
    [property: JsonPropertyName("VND_PEDIDO_COMP")] IReadOnlyList<object> VndPedidoComp,
    [property: JsonPropertyName("VND_PEDIDO_PROD_LOTE")] IReadOnlyList<object> VndPedidoProdLote)
{
    [JsonExtensionData]
    public Dictionary<string, object?>? ExtraFields { get; init; }
}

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
    [property: JsonPropertyName("TOKEN_ID")] string? TokenId,
    [property: JsonPropertyName("VND_PEDIDO_PGTO_DET")] IReadOnlyList<object> VndPedidoPgtoDet,
    [property: JsonPropertyName("VND_PEDIDO_PGTO_TEF")] IReadOnlyList<object> VndPedidoPgtoTef,
    [property: JsonPropertyName("VND_PEDIDO_PGTO_PIX")] IReadOnlyList<object> VndPedidoPgtoPix)
{
    [JsonExtensionData]
    public Dictionary<string, object?>? ExtraFields { get; init; }
}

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
    string? ErpStatus,
    int ItensCount = 0,
    int PagamentosCount = 0,
    decimal PagamentosTotal = 0m,
    bool PendenciaFinanceira = false,
    bool SemNumeracao = false,
    decimal HeaderTotal = 0m,
    decimal ItemsTotal = 0m,
    decimal TrocoTotal = 0m,
    long? IdEmp = null,
    long? IdPdv = null,
    long? IdVen = null,
    string? Situacao = null,
    string? Cnc = null,
    bool TotaisConciliados = true,
    bool VinculoComercialValido = true,
    bool SituacaoCompativel = true,
    string? ErpTipo = null,
    bool TipoCompativel = true,
    long? IdOpe = null,
    bool VendedorCompativel = true,
    bool OperadorCompativel = true);

public interface IErpOrderConfirmationLookup
{
    Task<ErpOrderConfirmation> ConfirmOrderExistsAsync(
        long idEmp,
        string operationUuid,
        string? candidateErpPedidoId,
        CancellationToken ct,
        string? expectedNativeTipo = null,
        long? expectedIdVen = null,
        long? expectedIdOpe = null);

    Task<long?> GetPgtoAgendaIdAsync(long? idPdv, long idPgto, CancellationToken ct) => Task.FromResult<long?>(null);
    Task<long?> GetPdvPgtoIdAsync(long? idPdv, long idPgto, CancellationToken ct) => Task.FromResult<long?>(null);
    Task<long?> GetProdDptoIdAsync(long idProd, CancellationToken ct) => Task.FromResult<long?>(1);
}

public static class DataSnapProtocolMapper
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public const string DefaultCallMethodPath = "/datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_TB_PDV/ProcPedido/";
    public const string DefaultGenNroPedidoPath = "/datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_TB_PDV/GenNroPedido/";
    public const string DefaultSearchDbxReaderPath = "/datasnap/rest/TDynamicServerModuleSession/SearchToDBXReader";
    public const string DefaultSearchXmlPath = "/datasnap/rest/TDynamicServerModuleSession/SearchToXML";
    public const string ProcPedidoProvider = "PRV_TB_PDV";
    public const string ProcPedidoMethodName = "ProcPedido";
    public const string GenNroPedidoMethodName = "GenNroPedido";

    /// <summary>
    /// Valida e resolve estritamente o tipo nativo do pedido no Nereus (TB_SEQUENCIA.TABELA / VND_PEDIDO.TIPO).
    /// Suporta exclusivamente DAV, PRE, DAV-OS (OS) e ORC (ORCAMENTO).
    /// NUNCA converte silenciosamente modalidades desconhecidas para PRE.
    /// </summary>
    public static bool TryResolveNativeOrderType(string? tipo, out string nativeTipo, out string? error)
    {
        var norm = (tipo ?? string.Empty).Trim().ToUpperInvariant();
        switch (norm)
        {
            case "DAV":
                nativeTipo = "DAV";
                error = null;
                return true;
            case "PRE":
                nativeTipo = "PRE";
                error = null;
                return true;
            case "DAV-OS":
            case "OS":
                nativeTipo = "DAV-OS";
                error = null;
                return true;
            case "ORC":
            case "ORCAMENTO":
                nativeTipo = "ORC";
                error = null;
                return true;
            default:
                nativeTipo = string.Empty;
                error = $"Modalidade de pedido inválida ('{tipo ?? string.Empty}'). Selecione DAV, PRE, OS (DAV-OS) ou ORC.";
                return false;
        }
    }

    public static string ResolveNativeOrderType(string? tipo)
    {
        if (TryResolveNativeOrderType(tipo, out var nativeTipo, out var err))
            return nativeTipo;
        throw new ArgumentException(err, nameof(tipo));
    }

    public static bool IsValidCommercialNumber(string? nroPedido)
    {
        if (string.IsNullOrWhiteSpace(nroPedido)) return false;
        var trimmed = nroPedido.Trim();
        return trimmed != "0" && !trimmed.Equals("null", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Interpreta o retorno oficial do método DataSnap PRV_TB_PDV.GenNroPedido:
    /// {"result":[{"Result":"16"}]}
    /// </summary>
    public static (bool Ok, string? NroPedido, string? Error) ParseGenNroPedidoResponse(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
            return (false, null, "Resposta vazia do servidor Nereus ao gerar número do pedido.");
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(rawBody);
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var errProp) && errProp.ValueKind == System.Text.Json.JsonValueKind.String)
                return (false, null, errProp.GetString());

            if (root.TryGetProperty("result", out var resArr) && resArr.ValueKind == System.Text.Json.JsonValueKind.Array && resArr.GetArrayLength() > 0)
            {
                var first = resArr[0];
                string? candidate = null;
                if (first.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    if (first.TryGetProperty("Result", out var rProp))
                        candidate = rProp.ValueKind == System.Text.Json.JsonValueKind.String ? rProp.GetString() : rProp.ToString();
                    else if (first.TryGetProperty("NRO_PEDIDO", out var nProp))
                        candidate = nProp.ValueKind == System.Text.Json.JsonValueKind.String ? nProp.GetString() : nProp.ToString();
                }
                else if (first.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    candidate = first.GetString();
                }
                else if (first.ValueKind == System.Text.Json.JsonValueKind.Number)
                {
                    candidate = first.ToString();
                }

                if (IsValidCommercialNumber(candidate))
                    return (true, candidate!.Trim(), null);
            }
            return (false, null, "Número sequencial inválido ou zerado retornado por GenNroPedido.");
        }
        catch (Exception ex)
        {
            return (false, null, $"Falha ao interpretar retorno de GenNroPedido: {ex.Message}");
        }
    }

    public static DataSnapProcPedidoDocument BuildProcPedidoInvoke(
        LocalOrderDto order,
        long? idPdvOrigem = null,
        long? idPdvSelecionado = null,
        long idTipoEstoque = 1,
        long? idAgendaPgto = null,
        IReadOnlyDictionary<long, long>? prodDptoMap = null,
        IReadOnlyDictionary<long, long>? pgtoAgendaMap = null,
        string? nroPedido = null,
        IReadOnlyDictionary<long, long>? pdvPgtoIdMap = null,
        long? idOpeOverride = null)
    {
        if (!TryResolveNativeOrderType(order.Tipo, out var nativeTipo, out var tipoErr))
            throw new InvalidOperationException(tipoErr);

        var canonical = NereusOrderMapper.MapFromLocalOrder(order);
        var idPedidoUpper = order.OperationUuid.Trim().ToUpperInvariant();
        var pdvOrigemStr = idPdvOrigem.HasValue && idPdvOrigem.Value > 0 ? idPdvOrigem.Value.ToString(CultureInfo.InvariantCulture) : null;
        var pdvSelecionadoStr = idPdvSelecionado.HasValue && idPdvSelecionado.Value > 0 ? idPdvSelecionado.Value.ToString(CultureInfo.InvariantCulture) : null;
        var dtVendaBr = canonical.DtVenda.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var hrAtual = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var isOrcamento = string.Equals(nativeTipo, "ORC", StringComparison.OrdinalIgnoreCase);

        // Vendedor real (ID_VEN) e Operador (ID_OPE) resolvidos separadamente (sem fallback para 3771/BALCAO)
        var effectiveVen = canonical.IdVen;
        var effectiveOpe = idOpeOverride.HasValue && idOpeOverride.Value > 0
            ? idOpeOverride.Value
            : (order.IdOpe.HasValue && order.IdOpe.Value > 0 ? order.IdOpe.Value : effectiveVen);

        var nullObj = new Dictionary<string, object?>
        {
            ["ID_PEDIDO"] = null,
            ["ID_EMP"] = null,
            ["ID_PDV"] = null,
            ["ID_PDV_ORIGEM"] = null,
            ["TOKEN_ID"] = null
        };
        var nullEntObj = new Dictionary<string, object?>
        {
            ["ID_PEDIDO_ENT"] = null,
            ["ID_PEDIDO"] = null,
            ["ID_EMP"] = null,
            ["ID_PDV"] = null,
            ["ID_PDV_ORIGEM"] = null,
            ["TOKEN_ID"] = null,
            ["VND_PEDIDO_ENT_DADOS"] = new object[]
            {
                new Dictionary<string, object?> { ["CEP_ORIGEM"] = null, ["TOKEN_ID"] = null }
            }
        };
        var nullProdChild = new object[]
        {
            new Dictionary<string, object?>
            {
                ["ID_PEDIDO_PROD"] = null,
                ["ID_PEDIDO"] = null,
                ["ID_EMP"] = null,
                ["ID_PDV"] = null,
                ["ID_PDV_ORIGEM"] = null,
                ["TOKEN_ID"] = null
            }
        };
        var nullPgtoChild = new object[]
        {
            new Dictionary<string, object?>
            {
                ["ID_PEDIDO_PGTO"] = null,
                ["ID_PEDIDO"] = null,
                ["ID_EMP"] = null,
                ["ID_PDV"] = null,
                ["ID_PDV_ORIGEM"] = null,
                ["TOKEN_ID"] = null
            }
        };

        var rootExtra = BuildRootNullFields();

        var itens = canonical.Itens.Select(i => new DataSnapVndPedidoProdItem(
            IdPedidoProd: CreateDeterministicUpperUuid($"{idPedidoUpper}:PROD:{i.Sequencia}:{i.IdProd}"),
            IdPedido: idPedidoUpper,
            IdEmp: canonical.IdEmp,
            IdPdv: pdvOrigemStr,
            IdPdvOrigem: pdvOrigemStr,
            IdTipoEstoque: idTipoEstoque.ToString(CultureInfo.InvariantCulture),
            Sequencia: i.Sequencia,
            IdProd: i.IdProd,
            IdVen: effectiveVen,
            Ean13: i.Ean13 ?? "",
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
            Observacao: "",
            TokenId: null,
            VndPedidoProdDesc: nullProdChild,
            VndPedidoProdDescVerba: nullProdChild,
            VndPedidoProdLog: nullProdChild,
            VndPedidoProdCompItem: nullProdChild,
            VndPedidoComp: nullProdChild,
            VndPedidoProdLote: nullProdChild)
        {
            ExtraFields = BuildProdExtraFields(hrAtual, prodDptoMap != null && prodDptoMap.TryGetValue(i.IdProd, out var dpto) ? dpto : 1L)
        }).ToList();

        var normalizedPgtos = OrderPaymentValidator.NormalizePayments(
            order.Pagamentos, order.IdPgto, order.PgtoDescricao, order.Parcelas, canonical.VrTotal);
        var totalPagamentos = OrderPaymentValidator.RoundMoney(normalizedPgtos.Sum(p => p.Valor));
        var vrTroco = Math.Max(0m, OrderPaymentValidator.RoundMoney(totalPagamentos - canonical.VrTotal));

        var pgtos = normalizedPgtos.Select((p, idx) =>
        {
            var vrPgtoBr = FormatPtBrDecimal(OrderPaymentValidator.RoundMoney(p.Valor));
            long? effectiveAgenda = pgtoAgendaMap != null && pgtoAgendaMap.TryGetValue(p.IdPgto, out var ag)
                ? ag
                : idAgendaPgto;
            long? effectivePdvPgtoId = pdvPgtoIdMap != null && pdvPgtoIdMap.TryGetValue(p.IdPgto, out var pdvPgtoVal)
                ? pdvPgtoVal
                : null;
            return new DataSnapVndPedidoPgtoItem(
                IdPedidoPgto: CreateDeterministicUpperUuid($"{idPedidoUpper}:PGTO:{idx}:{p.IdPgto}"),
                Sequencia: idx + 1,
                IdPedido: idPedidoUpper,
                IdEmp: canonical.IdEmp,
                IdPdv: pdvOrigemStr,
                IdPdvOrigem: pdvOrigemStr,
                IdPdvPgto: effectivePdvPgtoId,
                IdCliPadrao: canonical.IdCli,
                IdPgto: p.IdPgto,
                Parcelas: Math.Max(1, p.Parcelas),
                VrCobrado: vrPgtoBr,
                VrPgto: vrPgtoBr,
                VrPgtoD: "0,00",
                VrPgtoA: "0,00",
                VrPgtoT: 0m,
                TeFechaAutomatico: "SIM",
                PgtoProcessado: "NAO",
                TokenId: null,
                VndPedidoPgtoDet: nullPgtoChild,
                VndPedidoPgtoTef: nullPgtoChild,
                VndPedidoPgtoPix: nullPgtoChild)
            {
                ExtraFields = BuildPgtoExtraFields(effectiveAgenda)
            };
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
            IdOpe: effectiveOpe,
            IdVen: effectiveVen,
            IdPgto: normalizedPgtos.FirstOrDefault()?.IdPgto ?? canonical.Pagamentos.FirstOrDefault()?.IdPgto,
            Tipo: nativeTipo,
            TipoVenda: "L",
            Situacao: "PRONTO",
            Status: "ABERTO",
            PedidoTpOrca: isOrcamento ? "SIM" : "NAO",
            DtVenda: dtVendaBr,
            HrVenda: hrAtual,
            HrVendaFechamento: hrAtual,
            NroPedido: IsValidCommercialNumber(nroPedido) ? nroPedido!.Trim() : "0",
            VrDesconto: Math.Round(canonical.VrDesconto, 2),
            PerDesconto: Math.Round(canonical.PerDesconto, 4),
            VrAcrescimo: 0m,
            PerAcrescimo: 0m,
            VrTroco: vrTroco,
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
            Obs: canonical.Observacoes ?? "",
            TokenId: null,
            CodigoIntegracao: canonical.CodigoIntegracao,
            VndPedidoProd: itens,
            VndPedidoPgto: pgtos,
            VndPedidoFnz: [nullObj],
            VndPedidoPbm: [nullObj],
            VndPedidoAge: [nullObj],
            VndPedidoEnt: [nullEntObj],
            VndPedidoProdEntregaFutura: [nullObj],
            VndPedidoPromoLog: [nullObj],
            VndPedidoAdicional: [nullObj],
            VndPedidoHistorico: [nullObj])
        {
            ExtraFields = rootExtra
        };
    }

    private static Dictionary<string, object?> BuildRootNullFields() => new()
    {
        ["ID_SUP_CNC"] = null,
        ["IMPRESSO"] = null,
        ["ID_DESTINO_VENDA"] = null,
        ["ID_ORIGEM_ATENDIMENTO"] = null,
        ["HR_CNC"] = null,
        ["ID_CAMPANHA"] = null,
        ["ID_PORTADOR_PBM"] = null,
        ["ID_OS"] = null,
        ["ID_ORCA"] = null,
        ["IDENTIFICACAO"] = null,
        ["VERSAO"] = null,
        ["TCP_IP"] = null,
        ["HOSTNAME"] = null,
        ["MEMORIA"] = null,
        ["MEMORIA_LIVRE"] = null,
        ["ESPACO_DISCO"] = null,
        ["ESPACO_DISCO_LIVRE"] = null,
        ["ID_OPE1"] = null,
        ["ID_CON"] = null,
        ["ID_TURNO"] = null,
        ["ID_MEDICO"] = null,
        ["ID_SUP_PEDIDO"] = null,
        ["ID_SUP_DESCONTO"] = null,
        ["ID_TIPO_PRC"] = null,
        ["DT_ENTREGA_PBM"] = null,
        ["NRO_NSU"] = null,
        ["NRO_NSU_LOJA"] = null,
        ["VR_DESCONTO_SUP"] = 0,
        ["PER_DESCONTO_SUP"] = 0,
        ["PER_ACRESCIMO_SUP"] = 0,
        ["VR_ACRESCIMO_SUP"] = 0,
        ["VR_DESCONTO_CONFERENCIA"] = 0,
        ["VR_PROMOCAO"] = null,
        ["VR_ENTREGA_R"] = null,
        ["TIPO_COBRANCA_ENTREGA"] = null,
        ["HAVER"] = null,
        ["QTDE_HAVER"] = null,
        ["VR_ACRESCIMO_CONFERENCIA"] = 0,
        ["DOC_CLI"] = null,
        ["CRM_MEDICO"] = null,
        ["TP_CRM_MEDICO"] = null,
        ["UF_CRM_MEDICO"] = null,
        ["DT_PRESCRICAO"] = null,
        ["NRO_CRT_BENEFICIO"] = null,
        ["TP_CRT_BENEFICIO"] = null,
        ["LOG_PBM"] = null,
        ["LOG_PBM_FN"] = null,
        ["MULTI_EMPRESA"] = null,
        ["ID_TIPO_COMANDA"] = null,
        ["PROCESSA_PIX_PED"] = null,
        ["ADC_TIPO_PESSOA"] = null,
        ["ADC_COD_PAIS"] = null,
        ["ADC_DOCUMENTO"] = null,
        ["ADC_TELEFONE"] = null,
        ["ADC_INSCRG"] = null,
        ["ADC_NUMERO"] = null,
        ["ADC_INSCPR"] = null,
        ["ADC_INSCE"] = null,
        ["ADC_CPF"] = null,
        ["ADC_CNPJ"] = null,
        ["ADC_ENDERECO"] = null,
        ["ADC_CEP"] = null,
        ["ID_TIPO_COMANDA_ORIGEM"] = null,
        ["ID_FIDELIDADE"] = null,
        ["ADC_FIDELIDADE_PONTOS"] = null,
        ["ADC_CIDADE"] = null,
        ["ADC_BAIRRO"] = null,
        ["ADC_UF"] = null,
        ["ADC_VEICULOPLACA"] = null,
        ["ADC_VEICULOKM"] = null,
        ["ADC_MOTORISTANOME"] = null,
        ["ADC_MOTORISTADOC"] = null,
        ["ADC_IDENTIFICACAO"] = null,
        ["ADC_OBSERVACAO"] = null,
        ["ADC_TROCO"] = null,
        ["ADC_ENTREGADORNOME"] = null,
        ["CONFERENCIA"] = null,
        ["ADC_OBSERVACAO_FISCAL"] = null,
        ["ADC_COMPLEMENTO"] = null,
        ["ADC_PONTO_REF"] = null,
        ["PROC_PGTO_PED"] = null,
        ["PROCESSA_TEF_PED"] = null,
        ["PROCESSA_PBM_PED"] = null,
        ["ID_PES_PBM"] = null,
        ["AUTORIZACAO"] = null,
        ["ID_DESCONTO"] = null,
        ["VR_VENDA_PMC"] = null,
        ["ID_COMISSAO"] = null,
        ["PER_COMISSAO_VEN"] = null,
        ["PER_COMISSAO_FOR"] = null,
        ["PER_COMISSAO"] = null,
        ["BUSCAR_RECEITA"] = null,
        ["CONFERIDO"] = null,
        ["COMPROVANTE"] = null,
        ["TE_FECHA_AUTOMATICO"] = null
    };

    private static Dictionary<string, object?> BuildProdExtraFields(string hrVenda, long idDptoD) => new()
    {
        ["ID_TIPO_DOCUMENTO"] = null,
        ["ID_PACIENTE"] = null,
        ["ID_SUP_ITEM_QTDE_NEGATIVA"] = null,
        ["ID_CLASSE_TERAPEUTICA"] = null,
        ["RECEITA_PENDENTE"] = null,
        ["RECEITA_COMP_NOME"] = null,
        ["RECEITA_COMP_NRO_DOCUMENTO"] = null,
        ["RECEITA_COMP_ORG_EXP"] = null,
        ["RECEITA_COMP_ORG_EXP_UF"] = null,
        ["RECEITA_PACI_NOME"] = null,
        ["RECEITA_PACI_DT_NASCIMENTO"] = null,
        ["RECEITA_PACI_UNIDADE_IDADE"] = null,
        ["RECEITA_PACI_IDADE"] = null,
        ["RECEITA_PACI_SEXO"] = null,
        ["RECEITA_PACI_USO_CONTINUO"] = null,
        ["PESO"] = 0,
        ["ID_DPTO_D"] = idDptoD,
        ["ID_FOR"] = null,
        ["ID_FAROL_MARGEM"] = null,
        ["FAROL_MARGEM_CURVA"] = null,
        ["FAROL_MARGEM_COR"] = null,
        ["ID_TANQUE"] = null,
        ["ID_CAMPANHAS"] = null,
        ["CAMPANHAS"] = null,
        ["CAMPANHAS_APL"] = null,
        ["ID_PROMO"] = null,
        ["QTDE_P"] = 0,
        ["PER_DESCONTO_OLD"] = 0,
        ["NRO_RE022"] = null,
        ["VR_ENTREGA"] = 0,
        ["VR_ENTREGA_R"] = null,
        ["QTDE_HAVER"] = null,
        ["PBM_STATUS_RET"] = null,
        ["ID_PORTADOR_PBM"] = null,
        ["VR_TAXA_SERVICO"] = 0,
        ["PBM_STATUS_RET_DESC"] = null,
        ["PBM_EFETIVADO"] = null,
        ["PBM_TIPO"] = null,
        ["PBM_COD_CAT_PROD"] = null,
        ["PBM_VR_PACIENTE"] = null,
        ["PBM_VR_SUBSIDIO"] = null,
        ["PBM_HAS"] = null,
        ["ID_BOMBA"] = null,
        ["ID_BICO"] = null,
        ["ID_COMPRADOR"] = null,
        ["ID_MEDICO"] = null,
        ["ID_RECEITA"] = null,
        ["CAPTACAO_RECEITA"] = null,
        ["ID_TIPO_COMANDA"] = null,
        ["ID_PES_PBM"] = null,
        ["NSU"] = null,
        ["ID_DESCONTO"] = null,
        ["ID_COMISSAO"] = null,
        ["PER_COMISSAO_VEN"] = null,
        ["PER_COMISSAO_FOR"] = null,
        ["PER_COMISSAO"] = null,
        ["VR_VENDA_PMC"] = null,
        ["BUSCAR_RECEITA"] = null,
        ["CONFERIDO"] = null,
        ["COMPROVANTE"] = null,
        ["ID_SUP_ITEM_DESC"] = null,
        ["ID_SETOR"] = null,
        ["VR_DESCONTO_CONFERENCIA"] = 0,
        ["VR_ACRESCIMO_CONFERENCIA"] = 0,
        ["BALANCA"] = null,
        ["VR_VENDA_ATUAL"] = 0,
        ["VR_ESPECIAL"] = 0,
        ["APLICACAO"] = null,
        ["APLICACAO_CONDICAO"] = null,
        ["PER_DESCONTO_ESPECIAL"] = 0,
        ["PER_ACRESCIMO_ESPECIAL"] = 0,
        ["PER_DESC_PADRAO"] = 0,
        ["PER_DESC_MAXIMO"] = 0,
        ["PER_DESCONTO_NEGOCIADO"] = 0,
        ["PER_DESCONTO_NEGOCIADO_ATUAL"] = 0,
        ["ID_TIPO_PRC"] = null,
        ["QTDE_VOL"] = 0,
        ["QTDE_A"] = 0,
        ["QTDE_S"] = 0,
        ["QTDE_M"] = 0,
        ["PER_DESCONTO_R"] = 0,
        ["PER_ACRESCIMO_R"] = 0,
        ["VR_DESCONTO_P"] = 0,
        ["VR_DESCONTO_R"] = 0,
        ["VR_ACRESCIMO_R"] = 0,
        ["VR_CUSTO_AQUISICAO"] = 0,
        ["VR_CUSTO_REPOSICAO"] = 0,
        ["VR_CUSTO_EFETIVO"] = 0,
        ["VR_CUSTO_MEDIO"] = 0,
        ["COMB_INICIANTE"] = 0,
        ["COMB_ENCERRANTE"] = 0,
        ["IMPRESSO_HORA"] = hrVenda,
        ["DT_PRESCRICAO"] = null,
        ["NRO_NOTIFICACAO"] = null,
        ["MED_DURACAO"] = null,
        ["MED_PERIODICO"] = "NAO",
        ["MED_CONTROLADO"] = "NAO",
        ["AUTORIZACAO"] = null,
        ["TP_CONVENIO"] = null,
        ["STRING_AUTOMACAO"] = null,
        ["CID"] = null,
        ["ID_SUP_ITEM_CNC"] = null,
        ["HR_ITEM_CNC"] = null,
        ["ITEM_AGENDADO"] = null,
        ["TE_FECHA_AUTOMATICO"] = null
    };

    private static Dictionary<string, object?> BuildPgtoExtraFields(long? idAgendaPgto) => new()
    {
        ["HOTKEY"] = null,
        ["PER_COMISSAO"] = 0,
        ["PER_PGTO_D"] = 0,
        ["PER_PGTO_A"] = 0,
        ["ID_AGENDA"] = idAgendaPgto,
        ["VR_PGTO_A_TAXA"] = 0,
        ["PER_TAXA"] = 0,
        ["ID_PES_PBM"] = null,
        ["NSU"] = 0,
        ["AUTORIZACAO"] = 0,
        ["ID_DESCONTO"] = 0,
        ["PER_COMISSAO_VEN"] = 0,
        ["PER_COMISSAO_FOR"] = 0,
        ["VR_VENDA_PMC"] = 0,
        ["COMPROVANTE"] = 0
    };

    public static DataSnapCriteriaEnvelope BuildEstacoesCriteria() =>
        new(
            ClassName: "TCriteria",
            SearchName: "C_MB_TB_PDV",
            CritList: [],
            OrdList: []);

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
