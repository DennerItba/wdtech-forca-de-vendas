import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  Calendar,
  CheckCircle2,
  CreditCard,
  History,
  MapPin,
  Phone,
  Search,
  ShieldAlert,
  ShoppingCart,
  Users,
  X,
} from 'lucide-react';
import { Badge, Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { cacheCatalogSnapshot, loadCatalogSnapshot } from '@/lib/indexedDb';
import { formatBRL, formatDoc } from '@/lib/utils';
import type { Cliente } from '@/types/api';

interface ClientesPageProps {
  selectedClientId?: number;
  onSelectClient: (cliente: Cliente) => void;
}

export function ClientesPage({ selectedClientId, onSelectClient }: ClientesPageProps) {
  const [search, setSearch] = useState('');
  const [debounced, setDebounced] = useState('');
  const [onlyCarteira, setOnlyCarteira] = useState(false);
  const [page, setPage] = useState(1);
  const [historyClient, setHistoryClient] = useState<Cliente | null>(null);
  const [offlineClients, setOfflineClients] = useState<Cliente[]>([]);

  useEffect(() => {
    const t = setTimeout(() => {
      setDebounced(search);
      setPage(1);
    }, 260);
    return () => clearTimeout(t);
  }, [search]);

  const { data, isLoading, isError } = useQuery({
    queryKey: ['clientes', debounced, onlyCarteira, page],
    queryFn: async () => {
      const res = await api.searchClientes({ q: debounced, onlyCarteira, page, pageSize: 20 });
      if (page === 1 && !debounced) {
        cacheCatalogSnapshot('clientes', res.items).catch(() => {});
      }
      return res;
    },
  });

  useEffect(() => {
    if (isError) {
      loadCatalogSnapshot<Cliente>('clientes').then(setOfflineClients).catch(() => {});
    }
  }, [isError]);

  const historyQuery = useQuery({
    queryKey: ['cliente-historico', historyClient?.idCli],
    queryFn: () => api.getClienteHistorico(historyClient!.idCli),
    enabled: !!historyClient,
  });

  const items = isError ? offlineClients : data?.items ?? [];

  return (
    <div className="space-y-4 animate-fade-in">
      <Card className="p-4">
        <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div className="relative flex-1">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
            <Input
              placeholder="Buscar cliente por nome, razão social, CPF/CNPJ ou código..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              className="pl-9 h-11"
            />
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Button
              variant={onlyCarteira ? 'primary' : 'secondary'}
              size="md"
              onClick={() => {
                setOnlyCarteira((v) => !v);
                setPage(1);
              }}
            >
              <Users className="h-4 w-4" />
              Somente Minha Carteira
            </Button>
            {data && (
              <Badge tone="blue">{data.totalCount.toLocaleString('pt-BR')} clientes (CLI)</Badge>
            )}
          </div>
        </div>
      </Card>

      {isLoading ? (
        <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
          {Array.from({ length: 6 }).map((_, i) => (
            <Card key={i} className="h-44 animate-pulse bg-[var(--bg-elevated)]/40" />
          ))}
        </div>
      ) : items.length === 0 ? (
        <Card className="p-10 text-center text-sm text-[var(--text-muted)]">
          Nenhum cliente encontrado para os filtros aplicados.
        </Card>
      ) : (
        <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
          {items.map((cli) => {
            const isSelected = cli.idCli === selectedClientId;
            return (
              <Card
                key={cli.idCli}
                className={`flex flex-col justify-between p-4 transition-all ${
                  isSelected ? 'border-[#00C8FF] ring-2 ring-[#00C8FF]/25' : 'hover:border-[#00C8FF]/40'
                }`}
              >
                <div>
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <p className="truncate text-sm font-bold">{cli.fantasia || cli.razao}</p>
                      {cli.fantasia && cli.fantasia !== cli.razao && (
                        <p className="truncate text-xs text-[var(--text-muted)]">{cli.razao}</p>
                      )}
                    </div>
                    <Badge tone="slate">#{cli.idCli}</Badge>
                  </div>

                  <div className="mt-2.5 flex flex-wrap gap-1.5">
                    <Badge tone="blue">{formatDoc(cli.cpf, cli.cnpj)}</Badge>
                    {cli.bloqueado ? (
                      <Badge tone="rose">
                        <ShieldAlert className="h-3 w-3" /> Bloqueado
                      </Badge>
                    ) : cli.crediarioLiberado ? (
                      <Badge tone="emerald">Crediário Liberado</Badge>
                    ) : (
                      <Badge tone="slate">Situação Normal</Badge>
                    )}
                  </div>

                  <div className="mt-3 grid grid-cols-1 gap-1.5 text-xs text-[var(--text-muted)] sm:grid-cols-2">
                    <p className="flex items-center gap-1.5 truncate">
                      <MapPin className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
                      <span className="truncate">{cli.cidade || cli.bairro || 'Cidade não informada'}</span>
                    </p>
                    <p className="flex items-center gap-1.5">
                      <Calendar className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
                      Última compra:{' '}
                      <strong className="text-[var(--text-primary)]">
                        {cli.ultimaCompra
                          ? new Date(`${cli.ultimaCompra}T00:00:00`).toLocaleDateString('pt-BR')
                          : 'Sem registro'}
                      </strong>
                    </p>
                    {cli.limiteCreditoConvenio > 0 && (
                      <p className="flex items-center gap-1.5">
                        <CreditCard className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
                        Limite:{' '}
                        <strong className="text-[var(--text-primary)]">
                          {formatBRL(cli.limiteCreditoConvenio)}
                        </strong>
                      </p>
                    )}
                    {(cli.celular || cli.telefone) && (
                      <p className="flex items-center gap-1.5">
                        <Phone className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
                        {cli.celular || cli.telefone}
                      </p>
                    )}
                  </div>
                </div>

                <div className="mt-4 flex items-center justify-between gap-2 border-t border-[var(--border-subtle)] pt-3">
                  <Button variant="ghost" size="sm" onClick={() => setHistoryClient(cli)}>
                    <History className="h-3.5 w-3.5" />
                    Histórico
                  </Button>
                  <Button
                    size="md"
                    variant={isSelected ? 'success' : 'primary'}
                    onClick={() => onSelectClient(cli)}
                  >
                    {isSelected ? (
                      <>
                        <CheckCircle2 className="h-4 w-4" /> Cliente no Pedido
                      </>
                    ) : (
                      <>
                        <ShoppingCart className="h-4 w-4" /> Iniciar Pedido
                      </>
                    )}
                  </Button>
                </div>
              </Card>
            );
          })}
        </div>
      )}

      {data && data.totalCount > 20 && (
        <div className="flex items-center justify-between">
          <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
            Anterior
          </Button>
          <span className="text-xs text-[var(--text-muted)]">
            Página {page} de {Math.ceil(data.totalCount / 20)}
          </span>
          <Button
            variant="secondary"
            size="sm"
            disabled={page * 20 >= data.totalCount}
            onClick={() => setPage((p) => p + 1)}
          >
            Próxima
          </Button>
        </div>
      )}

      {/* Modal Histórico de Compras */}
      {historyClient && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/70 p-4 backdrop-blur-sm">
          <Card className="w-full max-w-lg p-5 shadow-2xl animate-fade-in">
            <div className="mb-4 flex items-center justify-between">
              <div>
                <h3 className="text-base font-bold">Histórico de Compras</h3>
                <p className="text-xs text-[var(--text-muted)]">
                  #{historyClient.idCli} • {historyClient.razao}
                </p>
              </div>
              <Button variant="ghost" size="icon" onClick={() => setHistoryClient(null)}>
                <X className="h-4 w-4" />
              </Button>
            </div>
            {historyQuery.isLoading ? (
              <p className="py-8 text-center text-xs text-[var(--text-muted)]">Carregando histórico...</p>
            ) : !historyQuery.data || historyQuery.data.length === 0 ? (
              <p className="py-8 text-center text-xs text-[var(--text-muted)]">
                Nenhum pedido encontrado para este cliente nesta empresa.
              </p>
            ) : (
              <div className="max-h-80 space-y-2 overflow-y-auto">
                {historyQuery.data.map((ped) => (
                  <div
                    key={ped.idPedido}
                    className="flex items-center justify-between rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-3 text-xs"
                  >
                    <div>
                      <p className="font-bold">Pedido #{ped.nroPedido}</p>
                      <p className="text-[var(--text-muted)]">
                        {ped.dtVenda} • {ped.tipo}
                      </p>
                    </div>
                    <div className="text-right">
                      <p className="font-bold text-[#00C8FF]">{formatBRL(ped.vrTotal)}</p>
                      <Badge tone={ped.status === 'FECHADO' ? 'emerald' : 'blue'}>{ped.status}</Badge>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </Card>
        </div>
      )}
    </div>
  );
}
