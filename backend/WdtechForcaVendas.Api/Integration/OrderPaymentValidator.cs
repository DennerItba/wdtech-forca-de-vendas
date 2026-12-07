using WdtechForcaVendas.Api.Models;

namespace WdtechForcaVendas.Api.Integration;

public sealed record PaymentValidationResult(
    bool IsValid,
    decimal TotalVenda,
    decimal TotalPagamentos,
    decimal SaldoRestante,
    decimal Troco,
    IReadOnlyList<OrderPaymentInputDto> NormalizedPayments,
    IReadOnlyList<OrderValidationIssueDto> Issues);

/// <summary>
/// Validador determinístico de fechamento financeiro de pedidos (decimal, arredondamento comercial Nereus).
/// Separa estritamente o fluxo de ORÇAMENTO/RASCUNHO do fluxo de VENDA (PEDIDO).
/// </summary>
public static class OrderPaymentValidator
{
    public static IReadOnlyList<OrderPaymentInputDto> NormalizePayments(
        IReadOnlyList<OrderPaymentInputDto>? explicitPayments,
        long? legacyIdPgto,
        string? legacyDesc,
        int legacyParcelas,
        decimal totalVenda)
    {
        if (explicitPayments is { Count: > 0 })
            return explicitPayments;

        if (legacyIdPgto.HasValue && legacyIdPgto.Value > 0)
        {
            return
            [
                new OrderPaymentInputDto(
                    IdPgto: legacyIdPgto.Value,
                    Descricao: legacyDesc,
                    Valor: RoundMoney(totalVenda),
                    Parcelas: Math.Max(1, legacyParcelas))
            ];
        }

        return Array.Empty<OrderPaymentInputDto>();
    }

    public static PaymentValidationResult Validate(
        string tipoPedido,
        bool isDraft,
        decimal totalVenda,
        long? configuredEstacaoId,
        IReadOnlyList<OrderPaymentInputDto> payments,
        IReadOnlyList<FormaPagamentoDto> authorizedPdvPayments)
    {
        var issues = new List<OrderValidationIssueDto>();
        var totalRounded = RoundMoney(totalVenda);
        var hasValidTipo = DataSnapProtocolMapper.TryResolveNativeOrderType(tipoPedido, out var nativeTipo, out _);
        var isOrcamento = hasValidTipo && string.Equals(nativeTipo, "ORC", StringComparison.OrdinalIgnoreCase);

        // Fluxo de orçamento ou rascunho não exige fechamento financeiro obrigatório
        if (isOrcamento || isDraft)
        {
            var sumOptional = RoundMoney(payments.Sum(p => p.Valor));
            return new PaymentValidationResult(
                IsValid: true,
                TotalVenda: totalRounded,
                TotalPagamentos: sumOptional,
                SaldoRestante: Math.Max(0m, RoundMoney(totalRounded - sumOptional)),
                Troco: Math.Max(0m, RoundMoney(sumOptional - totalRounded)),
                NormalizedPayments: payments,
                Issues: issues);
        }

        if (!configuredEstacaoId.HasValue || configuredEstacaoId.Value <= 0)
        {
            issues.Add(new OrderValidationIssueDto(
                "ERROR",
                "STATION_REQUIRED",
                "Estação/PDV não configurada. Selecione uma estação válida em Config. ANSG antes de fechar pedidos."));
        }

        if (payments.Count == 0)
        {
            issues.Add(new OrderValidationIssueDto(
                "ERROR",
                "PAYMENT_REQUIRED",
                "Selecione ao menos uma forma de pagamento autorizada para fechar o pedido."));

            return new PaymentValidationResult(
                IsValid: false,
                TotalVenda: totalRounded,
                TotalPagamentos: 0m,
                SaldoRestante: totalRounded,
                Troco: 0m,
                NormalizedPayments: payments,
                Issues: issues);
        }

        var authById = authorizedPdvPayments.ToDictionary(p => p.IdPgto);
        var hasCashPayment = false;
        decimal totalPaid = 0m;

        foreach (var pgto in payments)
        {
            if (pgto.IdPgto <= 0)
            {
                issues.Add(new OrderValidationIssueDto(
                    "ERROR",
                    "INVALID_PAYMENT_ID",
                    "Forma de pagamento inválida (código ausente ou zerado)."));
                continue;
            }

            if (!authById.TryGetValue(pgto.IdPgto, out var forma))
            {
                issues.Add(new OrderValidationIssueDto(
                    "ERROR",
                    "PAYMENT_NOT_AUTHORIZED_FOR_PDV",
                    $"Forma de pagamento #{pgto.IdPgto} ({pgto.Descricao ?? "não identificada"}) não está ativa ou autorizada para o PDV configurado."));
                continue;
            }

            if (IsCashForma(forma))
                hasCashPayment = true;

            var valorRounded = RoundMoney(pgto.Valor);
            if (valorRounded <= 0m)
            {
                issues.Add(new OrderValidationIssueDto(
                    "ERROR",
                    "INVALID_PAYMENT_VALUE",
                    $"Valor inválido para a forma de pagamento {forma.Descricao}. Informe um valor maior que zero."));
                continue;
            }

            totalPaid = RoundMoney(totalPaid + valorRounded);

            var maxParcelas = Math.Max(1, forma.ParcelaQtdeMax);
            if (pgto.Parcelas < 1 || pgto.Parcelas > maxParcelas)
            {
                issues.Add(new OrderValidationIssueDto(
                    "ERROR",
                    "INVALID_INSTALLMENTS",
                    $"Parcelamento ({pgto.Parcelas}x) incompatível com {forma.Descricao} (máximo permitido: {maxParcelas}x)."));
            }
            else if (forma.ValorMinParcela > 0m && pgto.Parcelas > 1)
            {
                var valorParcela = RoundMoney(valorRounded / pgto.Parcelas);
                if (valorParcela < forma.ValorMinParcela)
                {
                    issues.Add(new OrderValidationIssueDto(
                        "ERROR",
                        "MIN_INSTALLMENT_VALUE",
                        $"Valor da parcela ({valorParcela:C2}) em {forma.Descricao} é inferior ao mínimo permitido ({forma.ValorMinParcela:C2})."));
                }
            }

            if (!string.IsNullOrWhiteSpace(pgto.PrimeiroVencimento))
            {
                if (!DateOnly.TryParse(pgto.PrimeiroVencimento, out var venc))
                {
                    issues.Add(new OrderValidationIssueDto(
                        "ERROR",
                        "INVALID_DUE_DATE",
                        $"Data de vencimento inválida ({pgto.PrimeiroVencimento}) para {forma.Descricao}."));
                }
                else if (venc < DateOnly.FromDateTime(DateTime.Today))
                {
                    issues.Add(new OrderValidationIssueDto(
                        "ERROR",
                        "PAST_DUE_DATE",
                        $"Primeiro vencimento ({venc:dd/MM/yyyy}) em {forma.Descricao} não pode ser anterior à data atual."));
                }
            }
        }

        var saldoRestante = Math.Max(0m, RoundMoney(totalRounded - totalPaid));
        var troco = Math.Max(0m, RoundMoney(totalPaid - totalRounded));

        if (totalPaid < totalRounded)
        {
            issues.Add(new OrderValidationIssueDto(
                "ERROR",
                "PAYMENT_UNDERPAID",
                $"Total dos pagamentos (R$ {totalPaid:N2}) é inferior ao total do pedido (R$ {totalRounded:N2}). Saldo restante: R$ {saldoRestante:N2}."));
        }
        else if (troco > 0m && !hasCashPayment)
        {
            issues.Add(new OrderValidationIssueDto(
                "ERROR",
                "PAYMENT_OVERPAID_NO_CHANGE",
                $"Total dos pagamentos (R$ {totalPaid:N2}) excede o total do pedido (R$ {totalRounded:N2}). Troco é permitido somente quando há pagamento em dinheiro."));
        }

        return new PaymentValidationResult(
            IsValid: issues.All(i => i.Severity != "ERROR"),
            TotalVenda: totalRounded,
            TotalPagamentos: totalPaid,
            SaldoRestante: saldoRestante,
            Troco: troco,
            NormalizedPayments: payments,
            Issues: issues);
    }

    public static bool IsCashForma(FormaPagamentoDto forma) =>
        string.Equals(forma.Tipo?.Trim(), "AVISTA", StringComparison.OrdinalIgnoreCase)
        || string.Equals(forma.Tipo?.Trim(), "DINHEIRO", StringComparison.OrdinalIgnoreCase)
        || forma.Descricao.Contains("DINHEIRO", StringComparison.OrdinalIgnoreCase);

    public static decimal RoundMoney(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
