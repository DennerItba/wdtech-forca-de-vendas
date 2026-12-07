import { openDB, type DBSchema, type IDBPDatabase } from 'idb';
import type { CartState, Cliente, FormaPagamento, LocalOrder, Produto, VendedorOption } from '@/types/api';

export interface OfflinePreCliente {
  localUuid: string;
  scope: string;
  tipoFj: 'F' | 'J';
  razao: string;
  fantasia?: string;
  cpf?: string;
  cnpj?: string;
  inscEstadual?: string;
  telefone?: string;
  whatsapp?: string;
  email?: string;
  cep?: string;
  endereco?: string;
  numero?: string;
  bairro?: string;
  municipio?: string;
  uf?: string;
  observacoes?: string;
  createdAtUtc: string;
}

interface WdtechDbSchema extends DBSchema {
  kv: {
    key: string;
    value: unknown;
  };
  offlineOrders: {
    key: string;
    value: LocalOrder;
  };
  offlinePreClientes: {
    key: string;
    value: OfflinePreCliente;
  };
}

let dbPromise: Promise<IDBPDatabase<WdtechDbSchema>> | null = null;
let activeScope = 'default';

export function setOfflineUserScope(idEmp?: number | null, idVen?: number | null, userId?: number | null) {
  if (idEmp && (idVen || userId)) {
    activeScope = `emp_${idEmp}_ven_${idVen ?? 0}_u_${userId ?? 0}`;
  } else {
    activeScope = 'default';
  }
}

export function getOfflineUserScope(): string {
  return activeScope;
}

function scopedKey(base: string, scope?: string): string {
  const s = scope || activeScope;
  return `${s}::${base}`;
}

function getDb() {
  if (!dbPromise) {
    dbPromise = openDB<WdtechDbSchema>('wdtech-forca-vendas-idb', 2, {
      upgrade(db) {
        if (!db.objectStoreNames.contains('kv')) {
          db.createObjectStore('kv');
        }
        if (!db.objectStoreNames.contains('offlineOrders')) {
          db.createObjectStore('offlineOrders', { keyPath: 'operationUuid' });
        }
        if (!db.objectStoreNames.contains('offlinePreClientes')) {
          db.createObjectStore('offlinePreClientes', { keyPath: 'localUuid' });
        }
      },
      blocking(_cur, _next, event) {
        (event.target as IDBDatabase | null)?.close();
        dbPromise = null;
      },
      terminated() {
        dbPromise = null;
      },
    }).catch((err) => {
      dbPromise = null;
      throw err;
    });
  }
  return dbPromise;
}

function getCartBackupKey(scope?: string): string {
  return `wdtech:cart_backup:${scope || activeScope}`;
}

export async function saveCartToIdb(cart: CartState, scope?: string): Promise<void> {
  try {
    localStorage.setItem(getCartBackupKey(scope), JSON.stringify(cart));
  } catch { /* ignore */ }
  const db = await getDb();
  await db.put('kv', cart, scopedKey('active_cart', scope));
}

export async function loadCartFromIdb(scope?: string): Promise<CartState | null> {
  try {
    const db = await getDb();
    const data = await db.get('kv', scopedKey('active_cart', scope));
    if (data) return data as CartState;
    // Compatibilidade com carrinho legado apenas na primeira carga
    const legacy = await db.get('kv', 'active_cart');
    if (legacy) return legacy as CartState;
  } catch {
    // Fallback não destrutivo para cópia local se o IndexedDB estiver bloqueado
  }
  try {
    const raw = localStorage.getItem(getCartBackupKey(scope));
    if (raw) return JSON.parse(raw) as CartState;
  } catch { /* ignore */ }
  return null;
}

export async function saveOfflineOrder(order: LocalOrder): Promise<void> {
  const db = await getDb();
  await db.put('offlineOrders', order);
}

export async function listOfflineOrders(idEmp?: number, idVen?: number, isPrivileged = false): Promise<LocalOrder[]> {
  const db = await getDb();
  const all = await db.getAll('offlineOrders');
  const filtered = all.filter((o) => {
    if (idEmp && o.idEmp !== idEmp) return false;
    if (!isPrivileged && idVen && o.idVen !== idVen) return false;
    return true;
  });
  return filtered.sort((a, b) => b.updatedAtUtc.localeCompare(a.updatedAtUtc));
}

export async function deleteOfflineOrder(operationUuid: string): Promise<void> {
  const db = await getDb();
  await db.delete('offlineOrders', operationUuid);
}

export async function saveOfflinePreCliente(pre: OfflinePreCliente): Promise<void> {
  const db = await getDb();
  await db.put('offlinePreClientes', { ...pre, scope: activeScope });
}

export async function listOfflinePreClientes(): Promise<OfflinePreCliente[]> {
  const db = await getDb();
  const all = await db.getAll('offlinePreClientes');
  return all
    .filter((c) => c.scope === activeScope)
    .sort((a, b) => b.createdAtUtc.localeCompare(a.createdAtUtc));
}

export async function deleteOfflinePreCliente(localUuid: string): Promise<void> {
  const db = await getDb();
  await db.delete('offlinePreClientes', localUuid);
}

const CLIENTES_CACHE_SCHEMA = 'cli_only_v2';

export async function cacheCatalogSnapshot(
  key: 'produtos' | 'clientes' | 'pagamentos' | 'vendedores',
  data: Produto[] | Cliente[] | FormaPagamento[] | VendedorOption[],
  scope?: string
) {
  const db = await getDb();
  const nowIso = new Date().toISOString();
  const payload = key === 'clientes'
    ? { savedAt: nowIso, schemaVersion: CLIENTES_CACHE_SCHEMA, data }
    : { savedAt: nowIso, data };
  await db.put('kv', payload, scopedKey(`cache_${key}`, scope));
  await db.put('kv', nowIso, scopedKey('last_sync_at', scope));
}

export async function loadCatalogSnapshot<T>(
  key: 'produtos' | 'clientes' | 'pagamentos' | 'vendedores',
  scope?: string
): Promise<T[]> {
  const db = await getDb();
  const fullKey = scopedKey(`cache_${key}`, scope);
  const entry = (await db.get('kv', fullKey)) as { schemaVersion?: string; data: T[] } | undefined;
  if (key === 'clientes' && entry && entry.schemaVersion !== CLIENTES_CACHE_SCHEMA) {
    await db.delete('kv', fullKey);
    return [];
  }
  return entry?.data ?? [];
}

export async function getLastSyncTimestamp(scope?: string): Promise<string | null> {
  const db = await getDb();
  const val = await db.get('kv', scopedKey('last_sync_at', scope));
  return typeof val === 'string' ? val : null;
}

export async function setLastSyncTimestamp(iso: string, scope?: string): Promise<void> {
  const db = await getDb();
  await db.put('kv', iso, scopedKey('last_sync_at', scope));
}
