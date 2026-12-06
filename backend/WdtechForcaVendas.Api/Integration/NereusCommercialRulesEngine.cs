using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Integration;

public enum NegativeStockPolicy
{
    Allow,
    Block,
    RequireManagerApproval,
    UnknownDefaultBlock
}

public sealed record NereusCompanyCommercialRules(
    long IdEmp,
    string? RawProdNegativoPedido,
    string? RawProdNegativoPdv,
    NegativeStockPolicy NegativeStockPolicy,
    bool ConfigLoaded);

public sealed record StockEvaluationOutcome(
    OrderValidationIssueDto Issue,
    bool BlocksOrder,
    bool RequiresManagerApproval);

/// <summary>
/// Motor de regras comerciais nativas do Nereus (public.cg_emp_par: pdv_vnd_prod_negativo_pedido / pdv_vnd_prod_negativo).
/// </summary>
public static class NereusCommercialRulesEngine
{
    public static NegativeStockPolicy ParseNegativeStockPolicy(string? rawPedido, string? rawPdv)
    {
        var effective = !string.IsNullOrWhiteSpace(rawPedido) ? rawPedido.Trim() : rawPdv?.Trim();
        if (string.IsNullOrWhiteSpace(effective))
            return NegativeStockPolicy.UnknownDefaultBlock;

        return effective.ToUpperInvariant() switch
        {
            "SIM" or "S" or "TRUE" or "1" or "PERMITIR" or "LIBERADO" => NegativeStockPolicy.Allow,
            "NAO" or "NÃO" or "N" or "FALSE" or "0" or "BLOQUEAR" or "BLOQUEADO" => NegativeStockPolicy.Block,
            "SENHA" or "GERENTE" or "SUPERVISOR" or "AUTORIZA" or "AUTORIZACAO" or "LIBERAR" => NegativeStockPolicy.RequireManagerApproval,
            _ => NegativeStockPolicy.UnknownDefaultBlock
        };
    }

    public static StockEvaluationOutcome EvaluateStockShortage(
        NereusCompanyCommercialRules rules,
        long idProd,
        string productDescription,
        decimal availableStock,
        decimal requestedQty,
        bool hasValidManagerApproval)
    {
        return rules.NegativeStockPolicy switch
        {
            NegativeStockPolicy.Allow => new StockEvaluationOutcome(
                new OrderValidationIssueDto(
                    "WARNING",
                    "NEGATIVE_STOCK_ALLOWED_BY_NEREUS",
                    $"Estoque atual de {productDescription} ({availableStock:N2}) é inferior à quantidade solicitada ({requestedQty:N2}). Venda permitida conforme configuração comercial do Nereus.",
                    idProd),
                BlocksOrder: false,
                RequiresManagerApproval: false),

            NegativeStockPolicy.RequireManagerApproval when hasValidManagerApproval => new StockEvaluationOutcome(
                new OrderValidationIssueDto(
                    "WARNING",
                    "NEGATIVE_STOCK_MANAGER_APPROVED",
                    $"Venda com estoque negativo de {productDescription} (disponível {availableStock:N2}, solicitado {requestedQty:N2}) autorizada pela gerência.",
                    idProd),
                BlocksOrder: false,
                RequiresManagerApproval: true),

            NegativeStockPolicy.RequireManagerApproval => new StockEvaluationOutcome(
                new OrderValidationIssueDto(
                    "ERROR",
                    "NEGATIVE_STOCK_REQUIRES_MANAGER",
                    $"Estoque insuficiente para {productDescription} (disponível {availableStock:N2}, solicitado {requestedQty:N2}). Solicite liberação gerencial para prosseguir com a venda.",
                    idProd),
                BlocksOrder: true,
                RequiresManagerApproval: true),

            NegativeStockPolicy.Block => new StockEvaluationOutcome(
                new OrderValidationIssueDto(
                    "ERROR",
                    "INSUFFICIENT_STOCK",
                    $"Estoque insuficiente para {productDescription} (disponível {availableStock:N2}, solicitado {requestedQty:N2}). A empresa não permite venda com estoque negativo.",
                    idProd),
                BlocksOrder: true,
                RequiresManagerApproval: false),

            _ => new StockEvaluationOutcome(
                new OrderValidationIssueDto(
                    "ERROR",
                    "INSUFFICIENT_STOCK_POLICY_UNAVAILABLE",
                    $"Estoque insuficiente para {productDescription} (disponível {availableStock:N2}, solicitado {requestedQty:N2}). Não foi possível confirmar a permissão de estoque negativo no Nereus; bloqueio preventivo mantido.",
                    idProd),
                BlocksOrder: true,
                RequiresManagerApproval: false)
        };
    }
}
