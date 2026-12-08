export interface UserProfile {
  id: number;
  username: string;
  nome: string;
  role: 'Admin' | 'Gerente' | 'Vendedor' | string;
  idVen: number;
  idEmp: number;
}

export interface LoginResponse {
  token: string;
  expiresAtUtc: string;
  user: UserProfile;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface DailySalesPoint {
  data: string;
  total: number;
  quantidade: number;
}

export interface EstacaoNereus {
  idPdv: number;
  idEmp: number;
  nro: number;
  tipo: string;
  ativo: boolean;
  nomePc: string;
  ip?: string | null;
  procPgtoPed: boolean;
  prevalecePrcEspecial: boolean;
  solicitarVendedorInicioVenda: boolean;
  qtdeMultiempresa: boolean;
}

export interface ContextoComercial {
  idEmp: number;
  empresaFantasia: string;
  empresaRazao: string;
  idVen: number;
  vendedorNome: string;
  role: string;
  idPdv?: number | null;
  estacaoNro?: number | null;
  estacaoNome?: string | null;
  estacaoTipo?: string | null;
}

export interface CategoriaProduto {
  idCategoria: number;
  nome: string;
  totalProdutos: number;
}

export interface DashboardData {
  vendasDia: number;
  pedidosDia: number;
  vendasMes: number;
  pedidosMes: number;
  metaMes: number;
  percentualMeta: number;
  comissaoEstimadaMes: number;
  pedidosPendentesLocais: number;
  pedidosRejeitadosLocais: number;
  ticketMedioMes: number;
  nereusConectado: boolean;
  erpWriteEnabled: boolean;
  modoIntegracao: string;
  serieUltimos7Dias: DailySalesPoint[];
  clientesAtendidosMes?: number;
  clientesSemCompraRecente?: number;
  pedidosFaturadosMes?: number;
}

export interface Cliente {
  idCli: number;
  razao: string;
  fantasia?: string | null;
  cpf?: string | null;
  cnpj?: string | null;
  tipoFj?: string | null;
  codAuxiliar?: string | null;
  email?: string | null;
  idTipoPrc?: number | null;
  idVendedorCarteira?: number | null;
  limiteCreditoConvenio: number;
  limiteCreditoCheque: number;
  crediarioLiberado: boolean;
  maxParcelas?: number | null;
  valorMinParcela?: number | null;
  bloqueado: boolean;
  endereco?: string | null;
  bairro?: string | null;
  cep?: string | null;
  telefone?: string | null;
  celular?: string | null;
  enderecoEntrega?: string | null;
  obs?: string | null;
  cidade?: string | null;
  ultimaCompra?: string | null;
}

export interface ClienteHistoricoPedido {
  idPedido: string;
  nroPedido: string;
  dtVenda: string;
  vrTotal: number;
  vrDesconto: number;
  status: string;
  tipo: string;
}

export interface ErpPedidoResumo {
  idPedido: string;
  nroPedido: string;
  idEmp: number;
  empresaNome: string;
  idCli: number;
  clienteNome: string;
  idVen: number;
  vendedorNome: string;
  dtVenda: string;
  hrVenda?: string | null;
  tipo: string;
  status: string;
  situacao?: string | null;
  vrDesconto: number;
  vrTotal: number;
  qtdeItens: number;
  idPdv?: number | null;
  estacaoNome?: string | null;
  pagamentoResumo?: string | null;
}

export interface ErpPedidoItem {
  sequencia: number;
  idProd: number;
  descricao: string;
  unidade: string;
  qtde: number;
  vrVenda: number;
  vrDesconto: number;
  perDesconto: number;
  vrTotal: number;
}

export interface ErpPedidoPgto {
  sequencia: number;
  idPgto: number;
  descricao: string;
  vrPgto: number;
}

export interface DocumentoFiscalPedido {
  tipoDocumento: 'NF-e' | 'NFC-e' | string;
  numero: string;
  serie?: string | null;
  modelo?: string | null;
  dataEmissao?: string | null;
  valorTotal: number;
  chaveAcesso?: string | null;
  situacaoFiscal: string;
}

export interface ErpPedidoDetalhe {
  cabecalho: ErpPedidoResumo;
  itens: ErpPedidoItem[];
  pagamentos: ErpPedidoPgto[];
  documentosFiscais?: DocumentoFiscalPedido[] | null;
}

export interface TituloReceber {
  idTitulo: number;
  idCli: number;
  clienteNome: string;
  nroDocumento?: string | null;
  nroPedido?: string | null;
  parcelaNro: number;
  parcelaQtde: number;
  dataEmissao?: string | null;
  dataVencimento?: string | null;
  valorTitulo: number;
  valorDesconto: number;
  nossoNumero?: string | null;
  situacao: 'VENCIDO' | 'A_VENCER' | string;
  diasAtraso: number;
}

export interface ResumoFinanceiroCarteira {
  totalAReceber: number;
  totalVencido: number;
  totalAVencer: number;
  clientesInadimplentes: number;
  totalTitulosAbertos: number;
  titulos: TituloReceber[];
}

export interface SaldoFlexStatus {
  supported: boolean;
  saldoDisponivel?: number | null;
  verbaTotal?: number | null;
  realizado?: number | null;
  message: string;
}

export interface VisitaComercial {
  id: number;
  operationUuid: string;
  idEmp: number;
  idVen: number;
  idCli: number;
  clienteNome: string;
  status: 'agendada' | 'em_atendimento' | 'concluida' | 'cancelada' | string;
  agendadaParaUtc?: string | null;
  checkinAtUtc?: string | null;
  checkinLat?: number | null;
  checkinLng?: number | null;
  checkoutAtUtc?: string | null;
  checkoutLat?: number | null;
  checkoutLng?: number | null;
  observacoes?: string | null;
  pedidoUuid?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface Produto {
  idProd: number;
  descricao: string;
  descricaoResumida?: string | null;
  cdAuxiliar?: string | null;
  cdReferencia?: string | null;
  ean13?: string | null;
  unidade: string;
  fracionario: boolean;
  precoVarejo: number;
  precoAtacado?: number | null;
  precoPmc?: number | null;
  precoPromocional?: number | null;
  promocaoDescricao?: string | null;
  estoqueDisponivel: number;
  estoqueMinimo: number;
  descontoPadraoPct: number;
  descontoMaximoPct: number;
  emPromocao: boolean;
  categoria?: string | null;
}

export interface VendedorOption {
  idVen: number;
  nome: string;
  fantasia?: string | null;
  email?: string | null;
}

export interface SelectedVendedor {
  idVen: number;
  nome: string;
}

export interface FormaPagamento {
  idPgto: number;
  descricao: string;
  tipo?: string | null;
  parcelaQtdeMax: number;
  parcelaQtdeDefault: number;
  parcelaDias: number;
  parcelaIntervalo: number;
  acrescimoPct: number;
  descontoPct: number;
  descontoMaximoPct: number;
  comissaoPct: number;
  valorMinParcela: number;
}

export interface CartItem {
  idProd: number;
  descricao: string;
  ean13?: string | null;
  unidade: string;
  quantidade: number;
  precoUnitario: number;
  descontoPct: number;
  descontoMaximoPermitidoPct: number;
  usaAtacado: boolean;
  estoqueDisponivel?: number;
}

export interface OrderPaymentInput {
  idPgto: number;
  descricao?: string | null;
  valor: number;
  parcelas: number;
  primeiroVencimento?: string | null;
}

export type NativeOrderType = 'DAV' | 'PRE' | 'DAV-OS' | 'ORC';

export interface CartState {
  operationUuid: string;
  vendedor?: SelectedVendedor | null;
  idOpe?: number | null;
  cliente: Cliente | null;
  tipo: NativeOrderType;
  idPgto: number | null;
  pgtoDescricao: string;
  parcelas: number;
  observacoes: string;
  gerenteAprovador?: string;
  motivoLiberacaoDesconto?: string;
  itens: CartItem[];
  pagamentos?: OrderPaymentInput[];
}

export interface OrderValidationIssue {
  severity: 'ERROR' | 'WARNING';
  code: string;
  message: string;
  idProd?: number | null;
}

export interface OrderRevalidationResult {
  isValid: boolean;
  requiresManagerApproval: boolean;
  subtotalRecalculado: number;
  descontoTotal: number;
  totalRecalculado: number;
  issues: OrderValidationIssue[];
}

export type OrderQueueStatus =
  | 'rascunho'
  | 'pendente'
  | 'confirmado'
  | 'rejeitado'
  | 'resultado_desconhecido';

export interface LocalOrder {
  operationUuid: string;
  idEmp: number;
  idVen: number;
  idOpe?: number | null;
  idCli: number;
  clienteNome: string;
  tipo: NativeOrderType | string;
  status: OrderQueueStatus;
  idPgto?: number | null;
  pgtoDescricao?: string | null;
  parcelas: number;
  observacoes?: string | null;
  subtotal: number;
  vrDesconto: number;
  perDesconto: number;
  vrTotal: number;
  itens: CartItem[];
  ultimaRevalidacao?: OrderRevalidationResult | null;
  erpPedidoId?: string | null;
  erpMensagem?: string | null;
  erpIntegrado: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
  syncedAtUtc?: string | null;
  offlineOnly?: boolean;
  pagamentos?: OrderPaymentInput[] | null;
}

export interface SyncErrorLog {
  id: number;
  operationUuid: string;
  attemptedAtUtc: string;
  errorCode: string;
  errorMessage: string;
}

export interface AdminErpConfigView {
  host: string;
  port: number;
  database: string;
  username: string;
  hasPassword: boolean;
  empresaId: number;
  erpWriteEnabled: boolean;
  nereusIntermediaryBaseUrl: string;
  estacaoId?: number | null;
  pdvSelecionadoId?: number | null;
}

export interface ErpDiagnostics {
  connected: boolean;
  latencyMs: number;
  postgresVersion?: string | null;
  readOnlyEnforced: boolean;
  erpWriteEnabled: boolean;
  connectedDatabaseUser?: string | null;
  usingSuperuser: boolean;
  empresasAtivas: number;
  clientesTotal: number;
  vendedoresAtivos: number;
  produtosEmpresa: number;
  formasPagamentoAtivas: number;
  pedidosHistorico: number;
  errorMessage?: string | null;
}

export interface AuditLog {
  id: number;
  timestampUtc: string;
  username: string;
  role: string;
  idEmp: number;
  idVen: number;
  action: string;
  resource: string;
  details: string;
}

export interface IntegrationAttempt {
  id: number;
  operationUuid: string;
  idEmp: number;
  idVen: number;
  attemptsMade: number;
  attemptedAtUtc: string;
  durationMs: number;
  httpStatusCode?: number | null;
  outcome: string;
  code: string;
  erpPedidoId?: string | null;
  message: string;
}

export interface IntegrationMonitorSummary {
  erpWriteEnabled: boolean;
  nereusEndpointConfigured: boolean;
  nereusIntermediaryBaseUrl: string;
  protocolStatus: string;
  totalPedidosLocais: number;
  rascunhos: number;
  pendentes: number;
  confirmados: number;
  rejeitados: number;
  resultadosDesconhecidos: number;
  totalTentativas: number;
  tentativasBloqueadas: number;
  tentativasConfirmadas: number;
  tentativasFalhas: number;
  ultimaTentativaUtc?: string | null;
}

export interface AdminSystemPanel {
  apiStatus: string;
  appVersion: string;
  uptimeSeconds: number;
  environmentName: string;
  erpWriteEnabled: boolean;
  swaggerEnabled: boolean;
  postgresConnected: boolean;
  postgresUser?: string | null;
  postgresUsingSuperuser: boolean;
  postgresLatencyMs: number;
  nereusServiceDetected: boolean;
  nereusProtocol: string;
  netbirdInstalled: boolean;
  netbirdConnected: boolean;
  netbirdStatus: string;
  netbirdIp?: string | null;
  netbirdFqdn?: string | null;
  accessUrl?: string | null;
  accessQrPng?: string | null;
  nereusReachable: boolean;
  lastBackupUtc?: string | null;
  lastBackupEncrypted: boolean;
  lastBackupName?: string | null;
  pedidosPendentes: number;
  pedidosConfirmados: number;
  pedidosRejeitados: number;
  pedidosReconciliacao: number;
  falhasIntegracao: number;
  usuariosAtivos: number;
}

export interface ClientePermissoes {
  podeConsultar: boolean;
  podeCadastrar: boolean;
  podeEditar: boolean;
  podeAlterarClassificacao: boolean;
}

export interface MunicipioOption {
  idMunicipio: number;
  municipio: string;
  uf: string;
}

export interface ClienteCadastro {
  idPes: number;
  razao: string;
  fantasia?: string | null;
  tipoFj: 'F' | 'J' | string;
  cpf?: string | null;
  cnpj?: string | null;
  inscricaoEstadual?: string | null;
  telefone?: string | null;
  whatsApp?: string | null;
  email?: string | null;
  endereco?: string | null;
  numero?: string | null;
  bairro?: string | null;
  cep?: string | null;
  idMunicipio?: number | null;
  municipio?: string | null;
  uf?: string | null;
  classificacoes: string[];
  possuiCli: boolean;
  idTipoSituacao: number;
  situacaoDescricao: string;
  observacoes?: string | null;
}

export interface UpsertClientePayload {
  razao: string;
  fantasia?: string | null;
  tipoFj: 'F' | 'J';
  cpf?: string | null;
  cnpj?: string | null;
  inscricaoEstadual?: string | null;
  telefone?: string | null;
  whatsApp?: string | null;
  email?: string | null;
  endereco?: string | null;
  numero?: string | null;
  bairro?: string | null;
  cep?: string | null;
  idMunicipio?: number | null;
  municipio?: string | null;
  uf?: string | null;
  adicionarCli: boolean;
  idTipoSituacao?: number | null;
  observacoes?: string | null;
}

export interface ClienteMaintenanceResult {
  success: boolean;
  via: string;
  message: string;
  cliente: ClienteCadastro;
}
