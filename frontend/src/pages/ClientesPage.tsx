import { useEffect, useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  ArrowUpDown,
  ChevronRight,
  FileText,
  MapPin,
  Search,
  ShoppingCart,
  UserPlus,
  UserRoundPen,
  Users,
  X,
} from 'lucide-react';
import { ClienteEditorModal } from '@/components/ClienteEditorModal';
import { Badge, Button, Card, Input } from '@/components/ui/primitives';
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
  const [debounced, setDebounced] = useState('');
  const [onlyCarteira, setOnlyCarteira] = useState(false);
  const [cidade, setCidade] = useState('');
  const [sort, setSort] = useState<'nome_asc' | 'nome_desc' | 'cod_asc' | 'cod_desc'>('nome_asc');
  const [page, setPage] = useState(1);
  const [selectedHubClient, setSelectedHubClient] = useState<Cliente | null>(null);
  const [clientTab, setClientTab] = useState<'cadastro' | 'historico' | 'financeiro' | 'pedidos' | 'visitas'>('cadastro');
  const [offlineClients, setOfflineClients] = useState<Cliente[]>([]);
  const [preClientes, setPreClientes] = useState<OfflinePreCliente[]>([]);
  const [editorState, setEditorState] = useState<{ open: boolean; idPes: number | null }>({
    open: false,
    idPes: null,
  });
  const [notice, setNotice] = useState<string | null>(null);

  useEffect(() => {
    const t = setTimeout(() => {
      setDebounced(search);
      setPage(1);
    }, 260);
    return () => clearTimeout(t);
  }, [search]);

  useEffect(() => {
    listOfflinePreClientes().then(setPreClientes).catch(() => {});
  }, [listTab, editorState.open]);

  const cidadesQuery = useQuery({
    queryKey: ['clientes-cidades'],
    queryFn: api.getCidadesClientes,
    staleTime: 5 * 60_000,
  });

  const { data, isLoading, isError } = useQuery({
    queryKey: ['clientes', debounced, onlyCarteira, cidade, sort, page],
    queryFn: async () => {
      const res = await api.searchClientes({
        q: debounced,
        onlyCarteira,
        cidade: cidade || undefined,
        sort,
        page,
        pageSize: 30,
      });
      if (page === 1 && !debounced && !cidade && sort === 'nome_asc') {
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

  const sortedOffline = useMemo(() => {
    const qLower = debounced.trim().toLowerCase();
    const filtered = offlineClients.filter((c) => {
      if (cidade && !(c.cidade || '').toLowerCase().includes(cidade.toLowerCase())) return false;
      if (qLower) {
        const hit =
          c.razao.toLowerCase().includes(qLower) ||
          (c.fantasia || '').toLowerCase().includes(qLower) ||
          String(c.idCli) === qLower ||
          (c.cpf || '').includes(qLower) ||
          (c.cnpj || '').includes(qLower);
        if (!hit) return false;
      }
      return true;
    });
    return [...filtered].sort((a, b) => {
      switch (sort) {
        case 'nome_desc':
          return b.razao.localeCompare(a.razao, 'pt-BR');
        case 'cod_asc':
          return a.idCli - b.idCli;
        case 'cod_desc':
          return b.idCli - a.idCli;
        default:
          return a.razao.localeCompare(b.razao, 'pt-BR');
      }
    });
  }, [offlineClients, debounced, cidade, sort]);

  const historyQuery = useQuery({
    queryKey: ['cliente-historico', selectedHubClient?.idCli],
    queryFn: () => api.getClienteHistorico(selectedHubClient!.idCli),
    enabled: !!selectedHubClient && (clientTab === 'historico' || clientTab === 'pedidos'),
  });

  const financeiroClienteQuery = useQuery({
    queryKey: ['cliente-financeiro', selectedHubClient?.idCli],
    queryFn: () => api.getFinanceiroCliente(selectedHubClient!.idCli),
    enabled: !!selectedHubClient && clientTab === 'financeiro',
  });

  const visitasClienteQuery = useQuery({
    queryKey: ['cliente-visitas', selectedHubClient?.idCli],
    queryFn: () => api.listarVisitas(selectedHubClient!.idCli),
    enabled: !!selectedHubClient && clientTab === 'visitas',
  });

  const items = isError ? sortedOffline : data?.items ?? [];

  const filteredPreClientes = useMemo(() => {
    const qLower = debounced.trim().toLowerCase();
    if (!qLower) return preClientes;
    return preClientes.filter(
      (p) =>
        p.razao.toLowerCase().includes(qLower) ||
        (p.fantasia || '').toLowerCase().includes(qLower) ||
        (p.cpf || '').includes(qLower) ||
        (p.cnpj || '').includes(qLower)
    );
  }, [preClientes, debounced]);

  const openClientHub = (cli: Cliente) => {
    setClientTab('cadastro');
    setSelectedHubClient(cli);
  };

  return (
    <div className="space-y-4 animate-fade-in">
      {/* Cabeçalho com Abas Clientes / Pré-cadastros e Ações */}
      <Card className="p-4 space-y-3">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-1.5">
            <Button
              size="sm"
              variant={listTab === 'clientes' ? 'primary' : 'secondary'}
              onClick={() => setListTab('clientes')}
            >
              Clientes
              {data && (
                <span className="ml-1 rounded-full bg-white/15 px-1.5 py-0.2 text-[10px]">
                  {data.totalCount.toLocaleString('pt-BR')}
                </span>
              )}
            </Button>
            <Button
              size="sm"
              variant={listTab === 'pre-cadastros' ? 'primary' : 'secondary'}
              onClick={() => setListTab('pre-cadastros')}
            >
              Pré-cadastros
              {preClientes.length > 0 && (
                <span className="ml-1 rounded-full bg-white/15 px-1.5 py-0.2 text-[10px]">
                  {preClientes.length}
                </span>
              )}
            </Button>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <Button
              variant="primary"
              size="sm"
              onClick={() => setEditorState({ open: true, idPes: null })}
            >
              <UserPlus className="h-4 w-4" />
              Novo cliente
            </Button>
            {listTab === 'clientes' && (
              <Button
                variant={onlyCarteira ? 'primary' : 'secondary'}
                size="sm"
                onClick={() => {
                  setOnlyCarteira((v) => !v);
                  setPage(1);
                }}
              >
                <Users className="h-4 w-4" />
                Minha Carteira
              </Button>
            )}
          </div>
        </div>

        {/* Pesquisa */}
        <div className="relative">
          <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
          <Input
            placeholder="Pesquisar por nome, CPF/CNPJ ou código..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            className="pl-9 h-10"
          />
        </div>

        {notice && (
          <div className="flex items-center justify-between gap-2 rounded-xl border border-emerald-500/30 bg-emerald-500/10 px-3 py-2 text-xs text-emerald-300">
            <span>{notice}</span>
            <button
              type="button"
              onClick={() => setNotice(null)}
              className="text-emerald-200 hover:text-white cursor-pointer"
            >
              <X className="h-3.5 w-3.5" />
            </button>
          </div>
        )}

        {/* Ordenação e Filtro por Cidade */}
        {listTab === 'clientes' && (
          <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
            <div className="flex items-center gap-1.5">
              <ArrowUpDown className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
              <select
                value={sort}
                onChange={(e) => {
                  setSort(e.target.value as 'nome_asc' | 'nome_desc' | 'cod_asc' | 'cod_desc');
                  setPage(1);
                }}
                className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2.5 text-xs text-[var(--text-primary)]"
              >
                <option value="nome_asc">Ordenar: Nome A–Z</option>
                <option value="nome_desc">Ordenar: Nome Z–A</option>
                <option value="cod_asc">Ordenar: Código crescente</option>
                <option value="cod_desc">Ordenar: Código decrescente</option>
              </select>
            </div>

            <div className="flex items-center gap-1.5">
              <MapPin className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
              <select
                value={cidade}
                onChange={(e) => {
                  setCidade(e.target.value);
                  setPage(1);
                }}
                className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2.5 text-xs text-[var(--text-primary)]"
              >
                <option value="">Todas as cidades</option>
                {(cidadesQuery.data ?? []).map((c) => (
                  <option key={c} value={c}>
                    {c}
                  </option>
                ))}
              </select>
            </div>
          </div>
        )}
      </Card>

      {/* Aba Pré-cadastros */}
      {listTab === 'pre-cadastros' ? (
        filteredPreClientes.length === 0 ? (
          <Card className="p-8 text-center text-xs text-[var(--text-muted)]">
            Nenhum pré-cadastro pendente no dispositivo. Clique em <strong>Novo cliente</strong> para cadastrar.
          </Card>
        ) : (
          <Card className="overflow-hidden divide-y divide-[var(--border-subtle)]">
            {filteredPreClientes.map((pre) => {
              const cityUf = [pre.municipio, pre.uf].filter(Boolean).join(' - ') || 'Cidade não informada';
              return (
                <div key={pre.localUuid} className="flex items-center justify-between gap-3 px-4 py-3">
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-bold text-[var(--text-primary)]">
                      {pre.razao || pre.fantasia}
                    </p>
                    <div className="mt-1 flex flex-wrap items-center gap-x-4 gap-y-0.5 text-xs text-[var(--text-muted)]">
                      <span className="inline-flex items-center gap-1">
                        <FileText className="h-3 w-3 shrink-0 text-[#00C8FF]" />
                        {formatDoc(pre.cpf, pre.cnpj)}
                      </span>
                      <span className="inline-flex items-center gap-1 truncate">
                        <MapPin className="h-3 w-3 shrink-0 text-[#7928FF]" />
                        <span className="truncate">{cityUf}</span>
                      </span>
                    </div>
                  </div>
                  <Badge tone="amber">Pendente</Badge>
                </div>
              );
            })}
          </Card>
        )
      ) : isLoading ? (
        <Card className="overflow-hidden divide-y divide-[var(--border-subtle)]">
          {Array.from({ length: 8 }).map((_, i) => (
            <div key={i} className="h-16 animate-pulse bg-[var(--bg-elevated)]/30 px-4 py-3" />
          ))}
        </Card>
      ) : items.length === 0 ? (
        <Card className="p-10 text-center text-sm text-[var(--text-muted)]">
          Nenhum cliente encontrado para os filtros aplicados.
        </Card>
      ) : (
        /* Listagem Vertical Compacta — Somente 3 informações por cliente */
        <Card className="overflow-hidden divide-y divide-[var(--border-subtle)]">
          {items.map((cli) => {
            const isSelected = cli.idCli === selectedClientId;
            return (
              <button
                key={cli.idCli}
                type="button"
                onClick={() => selectionMode ? onSelectClient(cli) : openClientHub(cli)}
                className={`flex w-full items-center justify-between gap-3 px-4 py-3 text-left transition-colors cursor-pointer ${
                  isSelected
                    ? 'bg-[#00C8FF]/10 hover:bg-[#00C8FF]/15'
                    : 'hover:bg-[var(--bg-elevated)]/60'
                }`}
              >
                <div className="min-w-0 flex-1">
                  <p className="truncate text-sm font-bold text-[var(--text-primary)]">
                    {cli.razao || cli.fantasia}
                  </p>
                  <div className="mt-1 flex flex-wrap items-center gap-x-4 gap-y-0.5 text-xs text-[var(--text-muted)]">
                    <span className="inline-flex items-center gap-1">
                      <FileText className="h-3 w-3 shrink-0 text-[#00C8FF]" />
                      {formatDoc(cli.cpf, cli.cnpj)}
                    </span>
                    <span className="inline-flex items-center gap-1 truncate">
                      <MapPin className="h-3 w-3 shrink-0 text-[#7928FF]" />
                      <span className="truncate">{cli.cidade || 'Cidade não informada'}</span>
                    </span>
                  </div>
                </div>
                <ChevronRight className="h-4 w-4 shrink-0 text-[var(--text-muted)]" />
              </button>
            );
          })}
        </Card>
      )}

      {listTab === 'clientes' && data && data.totalCount > 30 && (
        <div className="flex items-center justify-between">
          <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
            Anterior
          </Button>
          <span className="text-xs text-[var(--text-muted)]">
            Página {page} de {Math.ceil(data.totalCount / 30)}
          </span>
          <Button
            variant="secondary"
            size="sm"
            disabled={page * 30 >= data.totalCount}
            onClick={() => setPage((p) => p + 1)}
          >
            Próxima
          </Button>
        </div>
      )}

      {/* Central do Cliente em 5 Abas (Cadastro, Histórico, Financeiro, Pedidos, Visitas) */}
      {selectedHubClient && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 p-4 backdrop-blur-sm">
          <Card className="w-full max-w-2xl max-h-[88vh] overflow-y-auto p-5 shadow-2xl animate-fade-in">
            <div className="mb-3 flex flex-wrap items-start justify-between gap-3 border-b border-[var(--border-subtle)] pb-3">
              <div className="min-w-0">
                <h3 className="text-base font-extrabold truncate">{selectedHubClient.razao}</h3>
                <p className="text-xs text-[var(--text-muted)]">
                  {formatDoc(selectedHubClient.cpf, selectedHubClient.cnpj)}
                  {selectedHubClient.cidade ? ` • ${selectedHubClient.cidade}` : ''}
                </p>
              </div>
              <div className="flex items-center gap-1.5">
                <Button
                  size="sm"
                  variant="secondary"
                  onClick={() => {
                    const id = selectedHubClient.idCli;
                    setSelectedHubClient(null);
                    setEditorState({ open: true, idPes: id });
                  }}
                >
                  <UserRoundPen className="h-3.5 w-3.5" />
                  Editar
                </Button>
                <Button
                  size="sm"
                  variant="primary"
                  onClick={() => {
                    onSelectClient(selectedHubClient);
                    setSelectedHubClient(null);
                  }}
                >
                  <ShoppingCart className="h-3.5 w-3.5" />
                  Novo pedido
                </Button>
                <Button variant="ghost" size="icon" onClick={() => setSelectedHubClient(null)}>
                  <X className="h-4 w-4" />
                </Button>
              </div>
            </div>

            <div className="mb-4 flex flex-wrap gap-1.5">
              {(
                [
                  { key: 'cadastro', label: 'Cadastro' },
                  { key: 'historico', label: 'Histórico' },
                  { key: 'financeiro', label: 'Financeiro' },
                  { key: 'pedidos', label: 'Pedidos' },
                  { key: 'visitas', label: 'Visitas' },
                ] as const
              ).map((t) => (
                <Button
                  key={t.key}
                  size="sm"
                  variant={clientTab === t.key ? 'primary' : 'secondary'}
                  onClick={() => setClientTab(t.key)}
                >
                  {t.label}
                </Button>
              ))}
            </div>

            {clientTab === 'cadastro' && (
              <div className="grid grid-cols-1 gap-2.5 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-3.5 text-xs sm:grid-cols-2">
                <p><strong>Razão Social:</strong> {selectedHubClient.razao}</p>
                <p><strong>Fantasia:</strong> {selectedHubClient.fantasia || '—'}</p>
                <p><strong>CPF/CNPJ:</strong> {formatDoc(selectedHubClient.cpf, selectedHubClient.cnpj)}</p>
                <p><strong>Situação:</strong> {selectedHubClient.bloqueado ? 'Bloqueado' : 'Ativo (CLI)'}</p>
                <p><strong>Telefone:</strong> {selectedHubClient.celular || selectedHubClient.telefone || '—'}</p>
                <p><strong>E-mail:</strong> {selectedHubClient.email || '—'}</p>
                <p className="sm:col-span-2">
                  <strong>Endereço:</strong> {selectedHubClient.endereco || '—'}
                  {selectedHubClient.bairro ? `, ${selectedHubClient.bairro}` : ''}
                  {selectedHubClient.cidade ? ` • ${selectedHubClient.cidade}` : ''}
                </p>
                <p><strong>Limite Convênio:</strong> {formatBRL(selectedHubClient.limiteCreditoConvenio)}</p>
                <p><strong>Crediário:</strong> {selectedHubClient.crediarioLiberado ? 'Liberado' : 'Restrito'}</p>
              </div>
            )}

            {(clientTab === 'historico' || clientTab === 'pedidos') && (
              historyQuery.isLoading ? (
                <p className="py-8 text-center text-xs text-[var(--text-muted)]">Carregando pedidos do cliente...</p>
              ) : !historyQuery.data || historyQuery.data.length === 0 ? (
                <p className="py-8 text-center text-xs text-[var(--text-muted)]">
                  Nenhum pedido registrado para este cliente nesta empresa.
                </p>
              ) : (
                <div className="max-h-80 space-y-2 overflow-y-auto">
                  {historyQuery.data.map((ped) => (
                    <div
                      key={ped.idPedido}
                      className="flex items-center justify-between rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-3 text-xs"
                    >
                      <div>
                        <p className="font-bold">
                          {ped.nroPedido && ped.nroPedido.trim() !== '0' ? `Pedido Nº ${ped.nroPedido}` : 'Pedido'}
                        </p>
                        <p className="text-[var(--text-muted)]">
                          {new Date(`${ped.dtVenda}T00:00:00`).toLocaleDateString('pt-BR')} • {ped.tipo}
                        </p>
                      </div>
                      <div className="text-right">
                        <p className="font-bold text-[#00C8FF]">{formatBRL(ped.vrTotal)}</p>
                        <Badge tone={ped.status === 'FECHADO' ? 'emerald' : 'blue'}>{ped.status}</Badge>
                      </div>
                    </div>
                  ))}
                </div>
              )
            )}

            {clientTab === 'financeiro' && (
              financeiroClienteQuery.isLoading ? (
                <p className="py-8 text-center text-xs text-[var(--text-muted)]">Consultando títulos financeiros...</p>
              ) : !financeiroClienteQuery.data ? (
                <p className="py-8 text-center text-xs text-[var(--text-muted)]">Sem dados financeiros disponíveis.</p>
              ) : (
                <div className="space-y-3 text-xs">
                  <div className="grid grid-cols-3 gap-2">
                    <div className="rounded-xl border border-[var(--border-subtle)] p-2.5">
                      <p className="text-[10px] text-[var(--text-muted)]">A Receber</p>
                      <p className="font-extrabold text-[#00C8FF]">{formatBRL(financeiroClienteQuery.data.totalAReceber)}</p>
                    </div>
                    <div className="rounded-xl border border-[var(--border-subtle)] p-2.5">
                      <p className="text-[10px] text-[var(--text-muted)]">Vencido</p>
                      <p className="font-extrabold text-rose-400">{formatBRL(financeiroClienteQuery.data.totalVencido)}</p>
                    </div>
                    <div className="rounded-xl border border-[var(--border-subtle)] p-2.5">
                      <p className="text-[10px] text-[var(--text-muted)]">A Vencer</p>
                      <p className="font-extrabold text-emerald-400">{formatBRL(financeiroClienteQuery.data.totalAVencer)}</p>
                    </div>
                  </div>
                  {financeiroClienteQuery.data.titulos.length === 0 ? (
                    <p className="py-4 text-center text-[var(--text-muted)]">Nenhum título em aberto para este cliente.</p>
                  ) : (
                    <div className="max-h-60 space-y-1.5 overflow-y-auto">
                      {financeiroClienteQuery.data.titulos.map((t) => (
                        <div
                          key={t.idTitulo}
                          className="flex items-center justify-between rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-2.5"
                        >
                          <div>
                            <p className="font-bold">
                              Doc. {t.nroDocumento || `#${t.idTitulo}`} ({t.parcelaNro}/{t.parcelaQtde})
                            </p>
                            <p className="text-[11px] text-[var(--text-muted)]">
                              Venc.: {t.dataVencimento ? new Date(`${t.dataVencimento}T00:00:00`).toLocaleDateString('pt-BR') : '—'}
                            </p>
                          </div>
                          <div className="text-right">
                            <p className="font-bold text-[#00C8FF]">{formatBRL(t.valorTitulo)}</p>
                            <Badge tone={t.situacao === 'VENCIDO' ? 'rose' : 'emerald'}>
                              {t.situacao === 'VENCIDO' ? `Vencido ${t.diasAtraso}d` : 'A vencer'}
                            </Badge>
                          </div>
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              )
            )}

            {clientTab === 'visitas' && (
              visitasClienteQuery.isLoading ? (
                <p className="py-8 text-center text-xs text-[var(--text-muted)]">Carregando histórico de visitas...</p>
              ) : !visitasClienteQuery.data || visitasClienteQuery.data.length === 0 ? (
                <p className="py-8 text-center text-xs text-[var(--text-muted)]">
                  Nenhuma visita registrada para este cliente.
                </p>
              ) : (
                <div className="max-h-72 space-y-2 overflow-y-auto text-xs">
                  {visitasClienteQuery.data.map((v) => (
                    <div
                      key={v.id}
                      className="rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-3"
                    >
                      <div className="flex items-center justify-between">
                        <span className="font-bold">
                          {new Date(v.checkinAtUtc || v.agendadaParaUtc || v.createdAtUtc).toLocaleString('pt-BR')}
                        </span>
                        <Badge tone={v.status === 'concluida' ? 'emerald' : 'blue'}>{v.status}</Badge>
                      </div>
                      {v.observacoes && <p className="mt-1 text-[var(--text-muted)]">{v.observacoes}</p>}
                    </div>
                  ))}
                </div>
              )
            )}
          </Card>
        </div>
      )}

      {/* Modal Manutenção de Cliente (Novo / Editar) */}
      {editorState.open && (
        <ClienteEditorModal
          idPes={editorState.idPes}
          onClose={() => setEditorState({ open: false, idPes: null })}
          onSaved={(_, msg) => setNotice(msg)}
        />
      )}
    </div>
  );
}
