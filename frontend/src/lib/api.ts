import type {
  AdminErpConfigView,
  AdminSystemPanel,
  CategoriaProduto,
  Cliente,
  ClienteCadastro,
  ClienteHistoricoPedido,
  ClienteMaintenanceResult,
  ClientePermissoes,
  ContextoComercial,
  DashboardData,
  DocumentoFiscalPedido,
  ErpDiagnostics,
  ErpPedidoDetalhe,
  ErpPedidoResumo,
  EstacaoNereus,
  FormaPagamento,
  IntegrationAttempt,
  IntegrationMonitorSummary,
  LocalOrder,
  LoginResponse,
  MunicipioOption,
  OrderRevalidationResult,
  PagedResult,
  Produto,
  ResumoFinanceiroCarteira,
  SaldoFlexStatus,
  SyncErrorLog,
  UpsertClientePayload,
  UserProfile,
  VendedorOption,
  VisitaComercial,
} from '@/types/api';

const TOKEN_KEY = 'wdtech_jwt_token';
const USER_KEY = 'wdtech_user_profile';
const SERVER_URL_KEY = 'wdtech_server_url';

export function getServerBaseUrl(): string {
  return (localStorage.getItem(SERVER_URL_KEY) || '').trim().replace(/\/+$/, '');
}

export function setServerBaseUrl(url: string): void {
  const clean = url.trim().replace(/\/+$/, '');
  if (!clean) {
    localStorage.removeItem(SERVER_URL_KEY);
  } else {
    localStorage.setItem(SERVER_URL_KEY, clean);
  }
}

export function isJwtExpired(token: string | null): boolean {
  if (!token) return true;
  try {
    const parts = token.split('.');
    if (parts.length !== 3) return true;
    const base64 = parts[1].replace(/-/g, '+').replace(/_/g, '/');
    const payload = JSON.parse(atob(base64)) as { exp?: number };
    if (!payload.exp) return false;
    // Considera expirado com 15s de folga
    return Date.now() >= payload.exp * 1000 - 15_000;
  } catch {
    return true;
  }
}

export function getStoredToken(): string | null {
  const token = localStorage.getItem(TOKEN_KEY);
  if (!token) return null;
  if (isJwtExpired(token)) {
    clearSession();
    return null;
  }
  return token;
}

export function getStoredUser(): UserProfile | null {
  const raw = localStorage.getItem(USER_KEY);
  if (!raw) return null;
  try {
    return JSON.parse(raw) as UserProfile;
  } catch {
    return null;
  }
}

export function saveSession(login: LoginResponse): void {
  localStorage.setItem(TOKEN_KEY, login.token);
  localStorage.setItem(USER_KEY, JSON.stringify(login.user));
}

export function clearSession(): void {
  localStorage.removeItem(TOKEN_KEY);
  localStorage.removeItem(USER_KEY);
}

// Verifica o servidor real, sem transmitir JWT ou credenciais e sem repetir pedidos.
export async function checkServerConnection(signal?: AbortSignal): Promise<boolean> {
  const controller = new AbortController();
  const abort = () => controller.abort();
  if (signal?.aborted) return false;
  signal?.addEventListener('abort', abort, { once: true });
  const timer = window.setTimeout(abort, 5000);
  try {
    const response = await fetch(`${getServerBaseUrl()}/api/health`, {
      method: 'GET',
      cache: 'no-store',
      redirect: 'error',
      signal: controller.signal,
    });
    if (!response.ok || !response.headers.get('content-type')?.includes('application/json')) return false;
    const health = await response.json() as { service?: string; status?: string };
    return health.service === 'WDTECH Força de Vendas API' && health.status === 'healthy';
  } catch {
    return false;
  } finally {
    window.clearTimeout(timer);
    signal?.removeEventListener('abort', abort);
  }
}

async function apiFetch<T>(path: string, init?: RequestInit): Promise<T> {
  const isLoginCall = path.includes('/api/auth/login');
  const token = isLoginCall ? null : getStoredToken();
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    ...(init?.headers as Record<string, string> | undefined),
  };
  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }

  const baseUrl = getServerBaseUrl();
  const fullUrl = path.startsWith('http') ? path : `${baseUrl}${path}`;
  const resp = await fetch(fullUrl, { ...init, headers });
  const text = await resp.text();
  let parsed: Record<string, unknown> | null = null;
  let invalidJson = false;
  if (text) {
    try {
      parsed = JSON.parse(text) as Record<string, unknown>;
    } catch {
      invalidJson = true;
    }
  }

  if (!resp.ok) {
    const serverMsg = typeof parsed?.message === 'string' ? parsed.message : null;
    let friendlyMessage = serverMsg;

    if (resp.status === 401) {
      friendlyMessage = serverMsg
        || (isLoginCall
          ? 'Usuário ou senha do aplicativo inválidos.'
          : 'Sua sessão no aplicativo expirou ou o token JWT é inválido. Faça login novamente.');
      if (!isLoginCall) {
        clearSession();
        window.dispatchEvent(new CustomEvent('wdtech:session-expired', { detail: friendlyMessage }));
      }
    } else if (resp.status === 403) {
      friendlyMessage = serverMsg || 'Acesso negado: esta operação exige permissão de Administrador.';
    } else if (!friendlyMessage) {
      friendlyMessage = `Falha na comunicação com o servidor (código ${resp.status}).`;
    }

    const err = new Error(friendlyMessage) as Error & {
      status?: number;
      code?: string;
      source?: string;
      payload?: unknown;
    };
    err.status = resp.status;
    err.code = typeof parsed?.code === 'string' ? parsed.code : undefined;
    err.source = typeof parsed?.source === 'string' ? parsed.source : undefined;
    err.payload = parsed;
    throw err;
  }

  if (invalidJson) {
    throw new Error('O servidor retornou uma página inesperada. Confira o endereço e a autenticação do acesso remoto.');
  }
  return parsed as T;
}

export const api = {
  login: (username: string, password: string) =>
    apiFetch<LoginResponse>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ username, password }),
    }),

  me: () => apiFetch<UserProfile>('/api/auth/me'),

  listAppUsers: () => apiFetch<UserProfile[]>('/api/auth/usuarios'),

  createSellerUser: (payload: { idVen: number; username: string; password: string; currentPassword: string }) =>
    apiFetch<{ message: string }>('/api/auth/usuarios', { method: 'POST', body: JSON.stringify(payload) }),

  changeCredentials: (payload: { userId?: number; currentPassword: string; username: string; newPassword?: string }) =>
    apiFetch<{ message: string; requiresLogin: boolean }>('/api/auth/credenciais', {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),

  liberarDesconto: (
    username: string,
    password: string,
    motivo: string,
    operationUuid: string,
    maxDiscountPct: number
  ) =>
    apiFetch<{
      approved: boolean;
      approvalId: number;
      operationUuid: string;
      maxApprovedDiscountPct: number;
      approvedBy: string;
      approvedUsername: string;
    }>('/api/auth/liberar-desconto', {
      method: 'POST',
      body: JSON.stringify({ username, password, motivo, operationUuid, maxDiscountPct }),
    }),

  getContextoComercial: () => apiFetch<ContextoComercial>('/api/contexto-comercial'),

  getCategorias: () => apiFetch<CategoriaProduto[]>('/api/categorias'),

  getSubgrupos: (idPai?: number) =>
    apiFetch<CategoriaProduto[]>(idPai ? `/api/subgrupos?idPai=${idPai}` : '/api/subgrupos'),

  getCidadesClientes: () => apiFetch<string[]>('/api/clientes/cidades'),

  getDashboard: () => apiFetch<DashboardData>('/api/dashboard'),

  searchClientes: (params: {
    q?: string;
    onlyCarteira?: boolean;
    cidade?: string;
    sort?: string;
    page?: number;
    pageSize?: number;
  }) => {
    const qs = new URLSearchParams();
    if (params.q) qs.set('q', params.q);
    if (params.onlyCarteira) qs.set('onlyCarteira', 'true');
    if (params.cidade) qs.set('cidade', params.cidade);
    if (params.sort) qs.set('sort', params.sort);
    qs.set('page', String(params.page ?? 1));
    qs.set('pageSize', String(params.pageSize ?? 25));
    return apiFetch<PagedResult<Cliente>>(`/api/clientes?${qs.toString()}`);
  },

  getClienteHistorico: (idCli: number) =>
    apiFetch<ClienteHistoricoPedido[]>(`/api/clientes/${idCli}/historico?limit=15`),

  getClientePermissoes: () => apiFetch<ClientePermissoes>('/api/clientes/permissoes'),

  getClienteCadastro: (idPes: number) =>
    apiFetch<ClienteCadastro>(`/api/clientes/${idPes}/cadastro`),

  searchMunicipios: (q?: string, uf?: string) => {
    const p = new URLSearchParams();
    if (q) p.set('q', q);
    if (uf) p.set('uf', uf);
    const qs = p.toString();
    return apiFetch<MunicipioOption[]>(`/api/clientes/municipios${qs ? `?${qs}` : ''}`);
  },

  criarCliente: (body: UpsertClientePayload) =>
    apiFetch<ClienteMaintenanceResult>('/api/clientes', {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  atualizarCliente: (idPes: number, body: UpsertClientePayload) =>
    apiFetch<ClienteMaintenanceResult>(`/api/clientes/${idPes}`, {
      method: 'PUT',
      body: JSON.stringify(body),
    }),

  searchProdutos: (params: {
    q?: string;
    ean?: string;
    onlyPromocao?: boolean;
    onlyEmEstoque?: boolean;
    idCategoria?: number;
    idSubgrupo?: number;
    sort?: string;
    page?: number;
    pageSize?: number;
  }) => {
    const qs = new URLSearchParams();
    if (params.q) qs.set('q', params.q);
    if (params.ean) qs.set('ean', params.ean);
    if (params.onlyPromocao) qs.set('onlyPromocao', 'true');
    if (params.onlyEmEstoque) qs.set('onlyEmEstoque', 'true');
    if (params.idCategoria) qs.set('idCategoria', String(params.idCategoria));
    if (params.idSubgrupo) qs.set('idSubgrupo', String(params.idSubgrupo));
    if (params.sort) qs.set('sort', params.sort);
    qs.set('page', String(params.page ?? 1));
    qs.set('pageSize', String(params.pageSize ?? 24));
    return apiFetch<PagedResult<Produto>>(`/api/produtos?${qs.toString()}`);
  },

  getPagamentos: () => apiFetch<FormaPagamento[]>('/api/pagamentos'),

  getVendedores: (q?: string) =>
    apiFetch<VendedorOption[]>(q ? `/api/vendedores?q=${encodeURIComponent(q)}` : '/api/vendedores'),

  getSaldoFlex: () => apiFetch<SaldoFlexStatus>('/api/catalogo/saldo-flex'),

  getFinanceiroCarteira: (q?: string, situacao?: string) => {
    const qs = new URLSearchParams();
    if (q) qs.set('q', q);
    if (situacao) qs.set('situacao', situacao);
    const suffix = qs.toString() ? `?${qs.toString()}` : '';
    return apiFetch<ResumoFinanceiroCarteira>(`/api/financeiro/carteira${suffix}`);
  },

  getFinanceiroCliente: (idCli: number) =>
    apiFetch<ResumoFinanceiroCarteira>(`/api/financeiro/cliente/${idCli}`),

  getDocumentosPedido: (idPedido: string) =>
    apiFetch<DocumentoFiscalPedido[]>(`/api/financeiro/documentos-pedido/${encodeURIComponent(idPedido)}`),

  listarVisitas: (idCli?: number, status?: string) => {
    const qs = new URLSearchParams();
    if (idCli) qs.set('idCli', String(idCli));
    if (status) qs.set('status', status);
    const suffix = qs.toString() ? `?${qs.toString()}` : '';
    return apiFetch<VisitaComercial[]>(`/api/visitas${suffix}`);
  },

  criarVisita: (body: { idCli: number; clienteNome: string; agendadaParaUtc?: string | null; observacoes?: string }) =>
    apiFetch<VisitaComercial>('/api/visitas', {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  checkInVisita: (id: number, body: { latitude?: number | null; longitude?: number | null; observacoes?: string }) =>
    apiFetch<VisitaComercial>(`/api/visitas/${id}/checkin`, {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  checkOutVisita: (
    id: number,
    body: { latitude?: number | null; longitude?: number | null; observacoes?: string; pedidoUuid?: string | null }
  ) =>
    apiFetch<VisitaComercial>(`/api/visitas/${id}/checkout`, {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  revalidarPedido: (body: unknown) =>
    apiFetch<OrderRevalidationResult>('/api/pedidos/revalidar', {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  salvarPedido: (body: unknown) =>
    apiFetch<{ order: LocalOrder; wasDuplicate: boolean }>('/api/pedidos', {
      method: 'POST',
      body: JSON.stringify(body),
    }),

  listarPedidos: (status?: string) => {
    const qs = status ? `?status=${encodeURIComponent(status)}` : '';
    return apiFetch<LocalOrder[]>(`/api/pedidos${qs}`);
  },

  listarPedidosErp: (page = 1, pageSize = 20) =>
    apiFetch<PagedResult<ErpPedidoResumo>>(`/api/pedidos/erp?page=${page}&pageSize=${pageSize}`),

  obterPedidoErpDetalhe: (idPedido: string) =>
    apiFetch<ErpPedidoDetalhe>(`/api/pedidos/erp/${encodeURIComponent(idPedido)}`),

  sincronizarPedido: (operationUuid: string) =>
    apiFetch<{ order: LocalOrder; integrated: boolean; blockedBySafetyFlag?: boolean; code?: string; message: string }>(
      `/api/pedidos/${encodeURIComponent(operationUuid)}/sincronizar`,
      { method: 'POST' }
    ),

  consultarPedidoNereus: (operationUuid: string) =>
    apiFetch<{ found: boolean; releasedForRetry?: boolean; order: LocalOrder; nroPedido?: string; message: string }>(
      `/api/pedidos/${encodeURIComponent(operationUuid)}/consultar-nereus`,
      { method: 'POST' }
    ),

  consultarPendentesNereus: () =>
    apiFetch<{ checkedCount: number; confirmedCount: number }>(
      '/api/pedidos/consultar-pendentes-nereus',
      { method: 'POST' }
    ),

  listarErrosSync: () => apiFetch<SyncErrorLog[]>('/api/pedidos/erros-sincronizacao'),

  getAdminConfig: () => apiFetch<AdminErpConfigView>('/api/admin/erp-config'),

  getAdminEstacoes: (idEmp?: number) =>
    apiFetch<EstacaoNereus[]>(idEmp ? `/api/admin/estacoes?idEmp=${idEmp}` : '/api/admin/estacoes'),

  getAdminEstacaoPagamentos: (idPdv: number) =>
    apiFetch<FormaPagamento[]>(`/api/admin/estacoes/${idPdv}/pagamentos`),

  saveAdminConfig: (body: {
    host: string;
    port: number;
    database: string;
    username: string;
    password?: string;
    empresaId: number;
    estacaoId?: number | null;
    pdvSelecionadoId?: number | null;
  }) =>
    apiFetch<AdminErpConfigView>('/api/admin/erp-config', {
      method: 'PUT',
      body: JSON.stringify(body),
    }),

  testAdminConnection: (body?: {
    host: string;
    port: number;
    database: string;
    username: string;
    password?: string;
    empresaId: number;
  }) =>
    apiFetch<ErpDiagnostics>('/api/admin/erp-config/testar', {
      method: 'POST',
      body: body ? JSON.stringify(body) : undefined,
    }),

  getAdminPanel: () => apiFetch<AdminSystemPanel>('/api/admin/painel'),

  getIntegrationSummary: () => apiFetch<IntegrationMonitorSummary>('/api/admin/integracoes/resumo'),

  getIntegrationAttempts: (limit = 100) =>
    apiFetch<IntegrationAttempt[]>(`/api/admin/integracoes/tentativas?limit=${limit}`),

  reprocessPendingIntegrations: () =>
    apiFetch<{
      erpWriteEnabled: boolean;
      processed: number;
      confirmed: number;
      blocked: number;
      failed: number;
      message: string;
    }>('/api/admin/integracoes/reprocessar-pendentes', { method: 'POST' }),
};
