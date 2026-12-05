import type {
  AdminErpConfigView,
  AdminSystemPanel,
  AuditLog,
  Cliente,
  ClienteHistoricoPedido,
  DashboardData,
  ErpDiagnostics,
  FormaPagamento,
  IntegrationAttempt,
  IntegrationMonitorSummary,
  LocalOrder,
  LoginResponse,
  OrderRevalidationResult,
  PagedResult,
  Produto,
  SyncErrorLog,
  UserProfile,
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

export function getStoredToken(): string | null {
  return localStorage.getItem(TOKEN_KEY);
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

async function apiFetch<T>(path: string, init?: RequestInit): Promise<T> {
  const token = getStoredToken();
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
  const parsed = text ? JSON.parse(text) : null;

  if (!resp.ok) {
    const err = new Error(parsed?.message || `Erro HTTP ${resp.status}`) as Error & {
      status?: number;
      payload?: unknown;
    };
    err.status = resp.status;
    err.payload = parsed;
    throw err;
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

  getDashboard: () => apiFetch<DashboardData>('/api/dashboard'),

  searchClientes: (params: { q?: string; onlyCarteira?: boolean; page?: number; pageSize?: number }) => {
    const qs = new URLSearchParams();
    if (params.q) qs.set('q', params.q);
    if (params.onlyCarteira) qs.set('onlyCarteira', 'true');
    qs.set('page', String(params.page ?? 1));
    qs.set('pageSize', String(params.pageSize ?? 25));
    return apiFetch<PagedResult<Cliente>>(`/api/clientes?${qs.toString()}`);
  },

  getClienteHistorico: (idCli: number) =>
    apiFetch<ClienteHistoricoPedido[]>(`/api/clientes/${idCli}/historico?limit=15`),

  searchProdutos: (params: {
    q?: string;
    ean?: string;
    onlyPromocao?: boolean;
    onlyEmEstoque?: boolean;
    page?: number;
    pageSize?: number;
  }) => {
    const qs = new URLSearchParams();
    if (params.q) qs.set('q', params.q);
    if (params.ean) qs.set('ean', params.ean);
    if (params.onlyPromocao) qs.set('onlyPromocao', 'true');
    if (params.onlyEmEstoque) qs.set('onlyEmEstoque', 'true');
    qs.set('page', String(params.page ?? 1));
    qs.set('pageSize', String(params.pageSize ?? 24));
    return apiFetch<PagedResult<Produto>>(`/api/produtos?${qs.toString()}`);
  },

  getPagamentos: () => apiFetch<FormaPagamento[]>('/api/pagamentos'),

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

  sincronizarPedido: (operationUuid: string) =>
    apiFetch<{ order: LocalOrder; integrated: boolean; blockedBySafetyFlag?: boolean; code?: string; message: string }>(
      `/api/pedidos/${encodeURIComponent(operationUuid)}/sincronizar`,
      { method: 'POST' }
    ),

  listarErrosSync: () => apiFetch<SyncErrorLog[]>('/api/pedidos/erros-sincronizacao'),

  getAdminConfig: () => apiFetch<AdminErpConfigView>('/api/admin/erp-config'),

  saveAdminConfig: (body: {
    host: string;
    port: number;
    database: string;
    username: string;
    password?: string;
    empresaId: number;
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

  getAuditLogs: () => apiFetch<AuditLog[]>('/api/admin/auditoria?limit=50'),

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
