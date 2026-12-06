import { openDB, type DBSchema, type IDBPDatabase } from 'idb';
import type { CartState, Cliente, FormaPagamento, LocalOrder, Produto } from '@/types/api';

interface WdtechDbSchema extends DBSchema {
  kv: {
    key: string;
    value: unknown;
  };
  offlineOrders: {
    key: string;
    value: LocalOrder;
  };
}

let dbPromise: Promise<IDBPDatabase<WdtechDbSchema>> | null = null;

function getDb() {
  if (!dbPromise) {
    dbPromise = openDB<WdtechDbSchema>('wdtech-forca-vendas-idb', 1, {
      upgrade(db) {
        if (!db.objectStoreNames.contains('kv')) {
          db.createObjectStore('kv');
        }
        if (!db.objectStoreNames.contains('offlineOrders')) {
          db.createObjectStore('offlineOrders', { keyPath: 'operationUuid' });
        }
      },
    });
  }
  return dbPromise;
}

export async function saveCartToIdb(cart: CartState): Promise<void> {
  const db = await getDb();
  await db.put('kv', cart, 'active_cart');
}

export async function loadCartFromIdb(): Promise<CartState | null> {
  const db = await getDb();
  const data = await db.get('kv', 'active_cart');
  return (data as CartState) || null;
}

export async function saveOfflineOrder(order: LocalOrder): Promise<void> {
  const db = await getDb();
  await db.put('offlineOrders', order);
}

export async function listOfflineOrders(): Promise<LocalOrder[]> {
  const db = await getDb();
  const all = await db.getAll('offlineOrders');
  return all.sort((a, b) => b.updatedAtUtc.localeCompare(a.updatedAtUtc));
}

export async function deleteOfflineOrder(operationUuid: string): Promise<void> {
  const db = await getDb();
  await db.delete('offlineOrders', operationUuid);
}

const CLIENTES_CACHE_SCHEMA = 'cli_only_v2';

export async function cacheCatalogSnapshot(key: 'produtos' | 'clientes' | 'pagamentos', data: Produto[] | Cliente[] | FormaPagamento[]) {
  const db = await getDb();
  const payload = key === 'clientes'
    ? { savedAt: new Date().toISOString(), schemaVersion: CLIENTES_CACHE_SCHEMA, data }
    : { savedAt: new Date().toISOString(), data };
  await db.put('kv', payload, `cache_${key}`);
}

export async function loadCatalogSnapshot<T>(key: 'produtos' | 'clientes' | 'pagamentos'): Promise<T[]> {
  const db = await getDb();
  const entry = (await db.get('kv', `cache_${key}`)) as { schemaVersion?: string; data: T[] } | undefined;
  // Purga cache antigo de clientes que podia conter cadastros não-CLI, sem tocar em offlineOrders ou carrinho
  if (key === 'clientes' && entry && entry.schemaVersion !== CLIENTES_CACHE_SCHEMA) {
    await db.delete('kv', 'cache_clientes');
    return [];
  }
  return entry?.data ?? [];
}
