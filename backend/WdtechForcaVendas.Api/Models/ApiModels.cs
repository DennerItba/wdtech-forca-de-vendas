namespace WdtechForcaVendas.Api.Models;

public sealed record AppUserRecord(
    long Id,
    string Username,
    string PasswordHash,
    string Nome,
    string Role,
    long IdVen,
    long IdEmp,
    bool Ativo);

public sealed record LoginRequest(string Username, string Password);

public sealed record LoginResponse(
    string Token,
    DateTime ExpiresAtUtc,
    UserProfileDto User);

public sealed record UserProfileDto(
    long Id,
    string Username,
    string Nome,
    string Role,
    long IdVen,
    long IdEmp);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    long TotalCount);

public sealed record EmpresaDto(
    long IdEmp,
    string Razao,
    string Fantasia,
    string? Cnpj,
    string? Endereco,
    string? Bairro,
    string? Fone);

public sealed record VendedorDto(
    long IdVen,
    string Nome,
    string? Fantasia,
    string? Email);

public sealed record EstacaoNereusDto(
    long IdPdv,
    long IdEmp,
    long Nro,
    string Tipo,
    bool Ativo,
    string NomePc,
    string? Ip,
    bool ProcPgtoPed,
    bool PrevalecePrcEspecial,
    bool SolicitarVendedorInicioVenda,
    bool QtdeMultiempresa);

public sealed record ContextoComercialDto(
    long IdEmp,
    string EmpresaFantasia,
    string EmpresaRazao,
    long IdVen,
    string VendedorNome,
    string Role,
    long? IdPdv = null,
    long? EstacaoNro = null,
    string? EstacaoNome = null,
    string? EstacaoTipo = null);

public sealed record CategoriaProdutoDto(
    long IdCategoria,
    string Nome,
    long TotalProdutos);

public sealed record DashboardDto(
    decimal VendasDia,
    int PedidosDia,
    decimal VendasMes,
    int PedidosMes,
    decimal MetaMes,
    decimal PercentualMeta,
    decimal ComissaoEstimadaMes,
    int PedidosPendentesLocais,
    int PedidosRejeitadosLocais,
    decimal TicketMedioMes,
    bool NereusConectado,
    bool ErpWriteEnabled,
    string ModoIntegracao,
    IReadOnlyList<DailySalesPointDto> SerieUltimos7Dias,
    int ClientesAtendidosMes = 0,
    int ClientesSemCompraRecente = 0,
    int PedidosFaturadosMes = 0);

public sealed record DailySalesPointDto(
    string Data,
    decimal Total,
    int Quantidade);

public sealed record ClienteDto(
    long IdCli,
    string Razao,
    string? Fantasia,
    string? Cpf,
    string? Cnpj,
    string? TipoFj,
    string? CodAuxiliar,
    string? Email,
    long? IdTipoPrc,
    long? IdVendedorCarteira,
    decimal LimiteCreditoConvenio,
    decimal LimiteCreditoCheque,
    bool CrediarioLiberado,
    long? MaxParcelas,
    decimal? ValorMinParcela,
    bool Bloqueado,
    string? Endereco,
    string? Bairro,
    string? Cep,
    string? Telefone,
    string? Celular,
    string? EnderecoEntrega,
    string? Obs,
    string? Cidade = null,
    DateOnly? UltimaCompra = null);

public sealed record ClienteHistoricoPedidoDto(
    string IdPedido,
    string NroPedido,
    DateOnly DtVenda,
    decimal VrTotal,
    decimal VrDesconto,
    string Status,
    string Tipo);

public sealed record ErpPedidoResumoDto(
    string IdPedido,
    string NroPedido,
    long IdEmp,
    string EmpresaNome,
    long IdCli,
    string ClienteNome,
    long IdVen,
    string VendedorNome,
    DateOnly DtVenda,
    string? HrVenda,
    string Tipo,
    string Status,
    string? Situacao,
    decimal VrDesconto,
    decimal VrTotal,
    int QtdeItens,
    long? IdPdv = null,
    string? EstacaoNome = null,
    string? PagamentoResumo = null);

public sealed record ErpPedidoItemDto(
    int Sequencia,
    long IdProd,
    string Descricao,
    string Unidade,
    decimal Qtde,
    decimal VrVenda,
    decimal VrDesconto,
    decimal PerDesconto,
    decimal VrTotal);

public sealed record ErpPedidoPgtoDto(
    int Sequencia,
    long IdPgto,
    string Descricao,
    decimal VrPgto);

public sealed record DocumentoFiscalPedidoDto(
    string TipoDocumento, // NF-e | NFC-e
    string Numero,
    string? Serie,
    string? Modelo,
    DateOnly? DataEmissao,
    decimal ValorTotal,
    string? ChaveAcesso,
    string SituacaoFiscal); // Aguardando faturamento | Autorizado | Rejeitado | Cancelado | Documento disponível

public sealed record ErpPedidoDetalheDto(
    ErpPedidoResumoDto Cabecalho,
    IReadOnlyList<ErpPedidoItemDto> Itens,
    IReadOnlyList<ErpPedidoPgtoDto> Pagamentos,
    IReadOnlyList<DocumentoFiscalPedidoDto>? DocumentosFiscais = null);

public sealed record TituloReceberDto(
    long IdTitulo,
    long IdCli,
    string ClienteNome,
    string? NroDocumento,
    string? NroPedido,
    int ParcelaNro,
    int ParcelaQtde,
    DateOnly? DataEmissao,
    DateOnly? DataVencimento,
    decimal ValorTitulo,
    decimal ValorDesconto,
    string? NossoNumero,
    string Situacao, // VENCIDO | A_VENCER
    int DiasAtraso);

public sealed record ResumoFinanceiroCarteiraDto(
    decimal TotalAReceber,
    decimal TotalVencido,
    decimal TotalAVencer,
    int ClientesInadimplentes,
    int TotalTitulosAbertos,
    IReadOnlyList<TituloReceberDto> Titulos);

public sealed record SaldoFlexStatusDto(
    bool Supported,
    decimal? SaldoDisponivel,
    decimal? VerbaTotal,
    decimal? Realizado,
    string Message);

public sealed record VisitaComercialDto(
    long Id,
    string OperationUuid,
    long IdEmp,
    long IdVen,
    long IdCli,
    string ClienteNome,
    string Status, // agendada | em_atendimento | concluida | cancelada
    DateTime? AgendadaParaUtc,
    DateTime? CheckinAtUtc,
    double? CheckinLat,
    double? CheckinLng,
    DateTime? CheckoutAtUtc,
    double? CheckoutLat,
    double? CheckoutLng,
    string? Observacoes,
    string? PedidoUuid,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record CreateVisitaRequest(
    long IdCli,
    string ClienteNome,
    DateTime? AgendadaParaUtc,
    string? Observacoes,
    string? OperationUuid = null);

public sealed record CheckInOutVisitaRequest(
    double? Latitude,
    double? Longitude,
    string? Observacoes,
    string? PedidoUuid = null);

public sealed record ProdutoDto(
    long IdProd,
    string Descricao,
    string? DescricaoResumida,
    string? CdAuxiliar,
    string? CdReferencia,
    string? Ean13,
    string Unidade,
    bool Fracionario,
    decimal PrecoVarejo,
    decimal? PrecoAtacado,
    decimal? PrecoPmc,
    decimal? PrecoPromocional,
    string? PromocaoDescricao,
    decimal EstoqueDisponivel,
    decimal EstoqueMinimo,
    decimal DescontoPadraoPct,
    decimal DescontoMaximoPct,
    bool EmPromocao,
    string? Categoria = null);

public sealed record FormaPagamentoDto(
    long IdPgto,
    string Descricao,
    string? Tipo,
    long ParcelaQtdeMax,
    long ParcelaQtdeDefault,
    long ParcelaDias,
    long ParcelaIntervalo,
    decimal AcrescimoPct,
    decimal DescontoPct,
    decimal DescontoMaximoPct,
    decimal ComissaoPct,
    decimal ValorMinParcela);

public sealed record OrderItemInputDto(
    long IdProd,
    string Descricao,
    string? Ean13,
    string Unidade,
    decimal Quantidade,
    decimal PrecoUnitario,
    decimal DescontoPct,
    decimal DescontoMaximoPermitidoPct,
    bool UsaAtacado);

public sealed record OrderPaymentInputDto(
    long IdPgto,
    string? Descricao,
    decimal Valor,
    int Parcelas = 1,
    string? PrimeiroVencimento = null);

public sealed record CreateLocalOrderRequest(
    string OperationUuid,
    long IdCli,
    string ClienteNome,
    string Tipo, // DAV, PRE, DAV-OS (OS) ou ORC
    long? IdPgto,
    string? PgtoDescricao,
    int Parcelas,
    string? Observacoes,
    bool SalvarComoRascunho,
    string? GerenteAprovador,
    string? MotivoLiberacaoDesconto,
    IReadOnlyList<OrderItemInputDto> Itens,
    IReadOnlyList<OrderPaymentInputDto>? Pagamentos = null,
    long? IdVen = null,
    long? IdOpe = null);

public sealed record OrderValidationIssueDto(
    string Severity, // ERROR | WARNING
    string Code,
    string Message,
    long? IdProd = null);

public sealed record OrderRevalidationResultDto(
    bool IsValid,
    bool RequiresManagerApproval,
    decimal SubtotalRecalculado,
    decimal DescontoTotal,
    decimal TotalRecalculado,
    IReadOnlyList<OrderValidationIssueDto> Issues);

public sealed record LocalOrderDto(
    string OperationUuid,
    long IdEmp,
    long IdVen,
    long IdCli,
    string ClienteNome,
    string Tipo,
    string Status, // rascunho | pendente | confirmado | rejeitado
    long? IdPgto,
    string? PgtoDescricao,
    int Parcelas,
    string? Observacoes,
    decimal Subtotal,
    decimal VrDesconto,
    decimal PerDesconto,
    decimal VrTotal,
    IReadOnlyList<OrderItemInputDto> Itens,
    OrderRevalidationResultDto? UltimaRevalidacao,
    string? ErpPedidoId,
    string? ErpMensagem,
    bool ErpIntegrado,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? SyncedAtUtc,
    IReadOnlyList<OrderPaymentInputDto>? Pagamentos = null,
    long? IdOpe = null);

public sealed record SyncErrorLogDto(
    long Id,
    string OperationUuid,
    DateTime AttemptedAtUtc,
    string ErrorCode,
    string ErrorMessage);

public sealed record AdminErpConfigViewDto(
    string Host,
    int Port,
    string Database,
    string Username,
    bool HasPassword,
    long EmpresaId,
    bool ErpWriteEnabled,
    string NereusIntermediaryBaseUrl,
    long? EstacaoId = null,
    long? PdvSelecionadoId = null);

public sealed record UpdateErpConfigRequest(
    string Host,
    int Port,
    string Database,
    string Username,
    string? Password,
    long EmpresaId,
    long? EstacaoId = null,
    long? PdvSelecionadoId = null);

public sealed record DiscountApprovalRecord(
    long Id,
    string OperationUuid,
    long IdEmp,
    long RequestedByVen,
    string ApprovedByUsername,
    string ApprovedByNome,
    decimal MaxApprovedDiscountPct,
    string Reason,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc);

public sealed record ErpDiagnosticsDto(
    bool Connected,
    long LatencyMs,
    string? PostgresVersion,
    bool ReadOnlyEnforced,
    bool ErpWriteEnabled,
    string? ConnectedDatabaseUser,
    bool UsingSuperuser,
    long EmpresasAtivas,
    long ClientesTotal,
    long VendedoresAtivos,
    long ProdutosEmpresa,
    long FormasPagamentoAtivas,
    long PedidosHistorico,
    string? ErrorMessage);

public sealed record AuditLogDto(
    long Id,
    DateTime TimestampUtc,
    string Username,
    string Role,
    long IdEmp,
    long IdVen,
    string Action,
    string Resource,
    string Details);

public sealed record IntegrationAttemptDto(
    long Id,
    string OperationUuid,
    long IdEmp,
    long IdVen,
    int AttemptsMade,
    DateTime AttemptedAtUtc,
    long DurationMs,
    int? HttpStatusCode,
    string Outcome,
    string Code,
    string? ErpPedidoId,
    string Message);

public sealed record IntegrationMonitorSummaryDto(
    bool ErpWriteEnabled,
    bool NereusEndpointConfigured,
    string NereusIntermediaryBaseUrl,
    string ProtocolStatus,
    int TotalPedidosLocais,
    int Rascunhos,
    int Pendentes,
    int Confirmados,
    int Rejeitados,
    int ResultadosDesconhecidos,
    int TotalTentativas,
    int TentativasBloqueadas,
    int TentativasConfirmadas,
    int TentativasFalhas,
    DateTime? UltimaTentativaUtc);

public sealed record ReconcileOrderRequest(
    string Acao, // CONFIRMAR_ERP | LIBERAR_REENVIO
    string? ErpPedidoId,
    string Motivo);

public sealed class NereusDataSnapConfig
{
    public string BaseUrl { get; set; } = string.Empty;
    public string OrderPath { get; set; } = "/datasnap/rest/TDynamicServerModuleSession/%22CallMethodOnServerJSON%22/PRV_TB_PDV/ProcPedido/";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string AuthToken { get; set; } = string.Empty;
}

public sealed record AdminNereusConfigViewDto(
    string BaseUrl,
    string OrderPath,
    string Username,
    bool HasPassword,
    bool HasAuthToken,
    bool ErpWriteEnabled,
    bool EncryptedAtRest);

public sealed record UpdateNereusConfigRequest(
    string BaseUrl,
    string? OrderPath,
    string? Username,
    string? Password,
    string? AuthToken);

public sealed record AdminSystemPanelDto(
    string ApiStatus,
    string AppVersion,
    long UptimeSeconds,
    string EnvironmentName,
    bool ErpWriteEnabled,
    bool SwaggerEnabled,
    bool PostgresConnected,
    string? PostgresUser,
    bool PostgresUsingSuperuser,
    long PostgresLatencyMs,
    bool NereusServiceDetected,
    string NereusProtocol,
    bool CloudflareInstalled,
    bool CloudflareTunnelActive,
    DateTime? LastBackupUtc,
    bool LastBackupEncrypted,
    string? LastBackupName,
    int PedidosPendentes,
    int PedidosConfirmados,
    int PedidosRejeitados,
    int PedidosReconciliacao,
    int FalhasIntegracao,
    int UsuariosAtivos);

public sealed record ClientePermissoesDto(
    bool PodeConsultar,
    bool PodeCadastrar,
    bool PodeEditar,
    bool PodeAlterarClassificacao);

public sealed record MunicipioOptionDto(
    long IdMunicipio,
    string Municipio,
    string Uf);

public sealed record ClienteCadastroDto(
    long IdPes,
    string Razao,
    string? Fantasia,
    string TipoFj,
    string? Cpf,
    string? Cnpj,
    string? InscricaoEstadual,
    string? Telefone,
    string? WhatsApp,
    string? Email,
    string? Endereco,
    string? Numero,
    string? Bairro,
    string? Cep,
    long? IdMunicipio,
    string? Municipio,
    string? Uf,
    IReadOnlyList<string> Classificacoes,
    bool PossuiCli,
    long IdTipoSituacao,
    string SituacaoDescricao,
    string? Observacoes);

public sealed record UpsertClienteRequest(
    string Razao,
    string? Fantasia,
    string TipoFj,
    string? Cpf,
    string? Cnpj,
    string? InscricaoEstadual,
    string? Telefone,
    string? WhatsApp,
    string? Email,
    string? Endereco,
    string? Numero,
    string? Bairro,
    string? Cep,
    long? IdMunicipio,
    string? Municipio,
    string? Uf,
    bool AdicionarCli,
    long? IdTipoSituacao,
    string? Observacoes);

public sealed record ClienteMaintenanceResultDto(
    bool Success,
    string Via,
    string Message,
    ClienteCadastroDto Cliente);
