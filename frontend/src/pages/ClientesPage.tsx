import { useEffect, useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { ChevronRight, Search, UserPlus, UserRoundPen, X } from 'lucide-react';
import { ClienteEditorModal } from '@/components/ClienteEditorModal';
import { Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import {
  cacheCatalogSnapshot,
  listOfflinePreClientes,
  loadCatalogSnapshot,
  type OfflinePreCliente,
} from '@/lib/indexedDb';
import { formatBRL, formatDoc } from '@/lib/utils';
import type { Cliente } from '@/types/api';

interface ClientesPageProps {
  selectionMode?: boolean;
  selectedClientId?: number;
  onSelectClient: (cliente: Cliente) => void;
}

export function ClientesPage({ selectionMode = false, selectedClientId, onSelectClient }: ClientesPageProps) {
  const [listTab, setListTab] = useState<'clientes' | 'pre-cadastros'>('clientes');
  const [search, setSearch] = useState('');
  const [q, setQ] = useState('');
  const [page, setPage] = useState(1);
  const [selectedClient, setSelectedClient] = useState<Cliente | null>(null);
  const [offlineClients, setOfflineClients] = useState<Cliente[]>([]);
  const [preClientes, setPreClientes] = useState<OfflinePreCliente[]>([]);
  const [editorState, setEditorState] = useState<{ open: boolean; idPes: number | null }>({
    open: false,
    idPes: null,
  });
  const [notice, setNotice] = useState<string | null>(null);
  const pageSize = 30;

  useEffect(() => {
    const t = setTimeout(() => {
      setQ(search.trim());
      setPage(1);
    }, 250);
    return () => clearTimeout(t);
  }, [search]);

  useEffect(() => {
    listOfflinePreClientes().then(setPreClientes).catch(() => {});
  }, [listTab, editorState.open]);

  const { data, isLoading, isError } = useQuery({
    queryKey: ['clientes-simples', q, page],
    queryFn: async () => {
      const res = await api.searchClientes({
        q: q || undefined,
        sort: 'nome_asc',
        page,
        pageSize,
      });
      if (page === 1 && !q) {
        cacheCatalogSnapshot('clientes', res.items).catch(() => {});
      }
      return res;
    },
    enabled: listTab === 'clientes',
  });

  useEffect(() => {
    if (isError) {
      loadCatalogSnapshot<Cliente>('clientes').then(setOfflineClients).catch(() => {});
    }
  }, [isError]);

  const offlineFiltered = useMemo(() => {
    const ql = q.toLowerCase();
    return offlineClients
      .filter((c) => {
        if (!ql) return true;
        return (
          c.razao.toLowerCase().includes(ql) ||
          (c.fantasia || '').toLowerCase().includes(ql) ||
          (c.cidade || '').toLowerCase().includes(ql) ||
          (c.cpf || '').includes(ql) ||
          (c.cnpj || '').includes(ql)
        );
      })
      .slice()
      .sort((a, b) => a.razao.localeCompare(b.razao, 'pt-BR'));
  }, [offlineClients, q]);

  const historyQuery = useQuery({
    queryKey: ['cliente-historico', selectedClient?.idCli],
    queryFn: () => api.getClienteHistorico(selectedClient!.idCli),
    enabled: !!selectedClient,
  });

  const items = isError ? offlineFiltered.slice((page - 1) * pageSize, page * pageSize) : data?.items ?? [];
  const total = isError ? offlineFiltered.length : data?.totalCount ?? 0;

  const filteredPreClientes = useMemo(() => {
    const ql = q.toLowerCase();
    if (!ql) return preClientes;
    return preClientes.filter(
      (p) =>
        p.razao.toLowerCase().includes(ql) ||
        (p.fantasia || '').toLowerCase().includes(ql) ||
        (p.cpf || '').includes(ql) ||
        (p.cnpj || '').includes(ql)
    );
  }, [preClientes, q]);

  return (
    <section className="mx-auto max-w-3xl space-y-3">
      {!selectionMode && (
        <div className="flex items-center justify-between gap-2">
          <h1 className="text-xl font-semibold">Clientes</h1>
          <Button variant="primary" size="sm" onClick={() => setEditorState({ open: true, idPes: null })}>
            <UserPlus className="h-4 w-4" />
            Novo cliente
          </Button>
        </div>
      )}

      {!selectionMode && preClientes.length > 0 && (
        <div className="flex items-center gap-2">
          <Button
            size="sm"
            variant={listTab === 'clientes' ? 'primary' : 'secondary'}
            onClick={() => setListTab('clientes')}
          >
            Clientes
          </Button>
          <Button
            size="sm"
            variant={listTab === 'pre-cadastros' ? 'primary' : 'secondary'}
            onClick={() => setListTab('pre-cadastros')}
          >
            Pré-cadastros ({preClientes.length})
          </Button>
        </div>
      )}

      <div className="relative">
        <Search className="pointer-events-none absolute left-3 top-3 h-4 w-4 text-[var(--text-muted)]" />
        <Input
          placeholder="Pesquisar cliente por nome, CPF/CNPJ ou cidade"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          className="pl-9 h-10"
        />
      </div>

      {notice && (
        <div className="flex items-center justify-between gap-2 rounded-lg border border-emerald-500/30 bg-emerald-500/10 px-3 py-2 text-xs text-emerald-300">
          <span>{notice}</span>
          <button type="button" onClick={() => setNotice(null)} className="cursor-pointer">
            <X className="h-3.5 w-3.5" />
          </button>
        </div>
      )}

      {isError && listTab === 'clientes' && (
        <p className="text-xs text-[var(--text-muted)]">Consulta aos clientes disponíveis no aparelho.</p>
      )}

      {listTab === 'pre-cadastros' ? (
        <div className="divide-y divide-[var(--border-subtle)] border-y border-[var(--border-subtle)]">
          {filteredPreClientes.length === 0 ? (
            <p className="py-4 text-sm text-[var(--text-muted)]">Nenhum pré-cadastro pendente.</p>
          ) : (
            filteredPreClientes.map((pre) => (
              <div key={pre.localUuid} className="py-3">
                <p className="text-sm font-medium">{pre.fantasia || pre.razao}</p>
                <p className="text-xs text-[var(--text-muted)]">
                  {formatDoc(pre.cpf, pre.cnpj)}
                  {pre.municipio ? ` • ${pre.municipio}` : ''}
                </p>
              </div>
            ))
          )}
        </div>
      ) : (
        <>
          <div className="divide-y divide-[var(--border-subtle)] border-y border-[var(--border-subtle)]">
            {!isError && isLoading ? (
              <p className="py-4 text-sm text-[var(--text-muted)]">Carregando clientes...</p>
            ) : items.length === 0 ? (
              <p className="py-4 text-sm text-[var(--text-muted)]">Nenhum cliente encontrado.</p>
            ) : (
              items.map((cli) => {
                const isSelected = selectedClientId === cli.idCli;
                return (
                  <button
                    key={cli.idCli}
                    type="button"
                    onClick={() => (selectionMode ? onSelectClient(cli) : setSelectedClient(cli))}
                    className={`flex w-full items-center justify-between gap-3 py-3 text-left transition-colors cursor-pointer ${
                      isSelected ? 'bg-[#005BFF]/10 px-2 rounded-lg' : 'hover:bg-[var(--bg-elevated)]/40'
                    }`}
                  >
                    <div className="min-w-0 flex-1">
                      <p className="truncate text-sm font-medium">{cli.fantasia || cli.razao}</p>
                      <p className="truncate text-xs text-[var(--text-muted)]">
                        {formatDoc(cli.cpf, cli.cnpj)}
                        {cli.cidade ? ` • ${cli.cidade}` : ''}
                        {cli.bloqueado ? ' • Bloqueado' : ''}
                      </p>
                    </div>
                    <ChevronRight className="h-4 w-4 shrink-0 text-[var(--text-muted)]" />
                  </button>
                );
              })
            )}
          </div>

          {total > pageSize && (
            <div className="flex items-center justify-between">
              <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                Anterior
              </Button>
              <span className="text-xs text-[var(--text-muted)]">
                {page} / {Math.ceil(total / pageSize)}
              </span>
              <Button
                variant="secondary"
                size="sm"
                disabled={page * pageSize >= total}
                onClick={() => setPage((p) => p + 1)}
              >
                Próxima
              </Button>
            </div>
          )}
        </>
      )}

      {/* Modal Simples de Dados do Cliente */}
      {selectedClient && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/70 p-4">
          <Card className="w-full max-w-lg max-h-[85vh] overflow-y-auto p-5 space-y-4">
            <div className="flex items-start justify-between gap-2 border-b border-[var(--border-subtle)] pb-3">
              <div className="min-w-0">
                <h2 className="text-base font-semibold">{selectedClient.razao}</h2>
                {selectedClient.fantasia && selectedClient.fantasia !== selectedClient.razao && (
                  <p className="text-xs text-[var(--text-muted)]">{selectedClient.fantasia}</p>
                )}
              </div>
              <button
                type="button"
                onClick={() => setSelectedClient(null)}
                className="p-1 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                aria-label="Fechar"
              >
                <X className="h-4 w-4" />
              </button>
            </div>

            <div className="space-y-1.5 text-sm">
              <p>
                <span className="text-[var(--text-muted)]">CPF/CNPJ:</span>{' '}
                {formatDoc(selectedClient.cpf, selectedClient.cnpj)}
              </p>
              {(selectedClient.celular || selectedClient.telefone) && (
                <p>
                  <span className="text-[var(--text-muted)]">Telefone:</span>{' '}
                  {selectedClient.celular || selectedClient.telefone}
                </p>
              )}
              {selectedClient.email && (
                <p>
                  <span className="text-[var(--text-muted)]">E-mail:</span> {selectedClient.email}
                </p>
              )}
              {(selectedClient.endereco || selectedClient.bairro || selectedClient.cidade) && (
                <p>
                  <span className="text-[var(--text-muted)]">Endereço:</span>{' '}
                  {[selectedClient.endereco, selectedClient.bairro, selectedClient.cidade, selectedClient.cep]
                    .filter(Boolean)
                    .join(' • ')}
                </p>
              )}
              {selectedClient.bloqueado && (
                <p className="text-xs font-medium text-rose-400">Cliente com bloqueio comercial</p>
              )}
            </div>

            <div className="flex flex-wrap gap-2">
              <Button
                variant="primary"
                size="sm"
                className="flex-1"
                onClick={() => {
                  onSelectClient(selectedClient);
                  setSelectedClient(null);
                }}
              >
                Iniciar venda
              </Button>
              <Button
                variant="secondary"
                size="sm"
                onClick={() => {
                  const id = selectedClient.idCli;
                  setSelectedClient(null);
                  setEditorState({ open: true, idPes: id });
                }}
              >
                <UserRoundPen className="h-4 w-4" />
                Editar
              </Button>
            </div>

            {historyQuery.data && historyQuery.data.length > 0 && (
              <div className="border-t border-[var(--border-subtle)] pt-3 space-y-2">
                <p className="text-xs font-semibold text-[var(--text-muted)]">Últimos pedidos</p>
                <div className="divide-y divide-[var(--border-subtle)]">
                  {historyQuery.data.slice(0, 5).map((ped) => (
                    <div key={ped.idPedido} className="flex items-center justify-between py-2 text-xs">
                      <div>
                        <p className="font-medium">
                          {ped.nroPedido && ped.nroPedido.trim() !== '0' ? `Pedido ${ped.nroPedido}` : 'Pedido'}
                        </p>
                        <p className="text-[var(--text-muted)]">
                          {new Date(`${ped.dtVenda}T00:00:00`).toLocaleDateString('pt-BR')} • {ped.status}
                        </p>
                      </div>
                      <span className="font-semibold">{formatBRL(ped.vrTotal)}</span>
                    </div>
                  ))}
                </div>
              </div>
            )}
          </Card>
        </div>
      )}

      {editorState.open && (
        <ClienteEditorModal
          idPes={editorState.idPes}
          onClose={() => setEditorState({ open: false, idPes: null })}
          onSaved={(_, msg) => setNotice(msg)}
        />
      )}
    </section>
  );
}
