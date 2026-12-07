import { useEffect, useMemo, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  AlertOctagon,
  Calendar,
  CheckCircle2,
  Clock,
  CloudOff,
  CreditCard,
  DownloadCloud,
  FileEdit,
  RefreshCw,
  Search,
  Send,
  ShieldAlert,
  UploadCloud,
  User,
  UserRoundPen,
} from 'lucide-react';
import { ClienteEditorModal } from '@/components/ClienteEditorModal';
import { Badge, Button, Card } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { cacheCatalogSnapshot, deleteOfflineOrder, listOfflineOrders } from '@/lib/indexedDb';
import { formatBRL } from '@/lib/utils';
import type { LocalOrder, OrderQueueStatus } from '@/types/api';

interface SincronizacaoPageProps {
  isOnline: boolean;
  vendedorNome?: string;
  onEditOrder?: (order: LocalOrder) => void;
}

type FilterTab = 'todos' | 'pendentes' | 'enviados' | 'pendencias';

const UUID_REGEX = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

const STATUS_META: Record<
  OrderQueueStatus,
  { label: string; tone: 'slate' | 'amber' | 'emerald' | 'rose'; icon: typeof Clock }
> = {
  rascunho: { label: 'Rascunho', tone: 'slate', icon: FileEdit },
  pendente: { label: 'Pendente de envio', tone: 'amber', icon: Clock },
  confirmado: { label: 'Enviado ao Nereus', tone: 'emerald', icon: CheckCircle2 },
  rejeitado: { label: 'Com pendência', tone: 'rose', icon: AlertOctagon },
  resultado_desconhecido: { label: 'Aguardando confirmação', tone: 'amber', icon: ShieldAlert },
};

function formatCommercialOrderNumber(order: LocalOrder): string {
  const raw = (order.erpPedidoId ?? '').trim();
  if (raw && !UUID_REGEX.test(raw) && raw !== '0') {
    return `Pedido Nº ${raw}`;
  }
  if (order.erpIntegrado || order.status === 'confirmado') {
    return order.tipo === 'ORC' || order.tipo === 'ORCAMENTO'
      ? 'Orçamento enviado ao Nereus'
      : `Pedido (${order.tipo}) registrado no Nereus`;
  }
  return order.tipo === 'ORC' || order.tipo === 'ORCAMENTO' ? 'Orçamento pendente' : `Pedido (${order.tipo}) pendente`;
}

function sanitizeCommercialMessage(order: LocalOrder): string | null {
  const raw = (order.erpMensagem ?? '').trim();
  if (!raw) return null;

  if (/CLI|classificado como cliente/i.test(raw)) {
    return 'Este cadastro não está classificado como cliente. Clique em Editar Cliente para atualizar.';
  }
  if (/ERP_WRITE|homologa/i.test(raw)) {
    return 'Envio temporariamente pausado pelo administrador.';
  }
  if (/TRN_VD_LOG|FireDAC|QRN_|libpq|HTTP|JSON|DataSnap|UUID|Exception|stack/i.test(raw)) {
    if (order.erpIntegrado || order.status === 'confirmado') {
      return 'Pedido enviado com sucesso ao Nereus.';
    }
    if (order.status === 'resultado_desconhecido') {
      return 'Aguardando confirmação do Nereus.';
    }
    return 'Pedido não enviado: verifique os dados do pedido ou tente novamente.';
  }
  return raw;
}

export function SincronizacaoPage({
  isOnline,
  vendedorNome,
  onEditOrder,
}: SincronizacaoPageProps) {
  const qc = useQueryClient();
  const [offlineOrders, setOfflineOrders] = useState<LocalOrder[]>([]);
  const [syncingUuid, setSyncingUuid] = useState<string | null>(null);
  const [filter, setFilter] = useState<FilterTab>('todos');
  const [feedback, setFeedback] = useState<{ type: 'info' | 'warn' | 'err'; text: string } | null>(null);
  const [editingClientId, setEditingClientId] = useState<number | null>(null);
  const [downloadingPack, setDownloadingPack] = useState(false);

  const handleDownloadOfflinePack = async () => {
    if (!isOnline) return;
    setDownloadingPack(true);
    setFeedback({ type: 'info', text: 'Baixando carga offline (clientes, produtos, vendedores e pagamentos)...' });
    try {
      const [cliRes, prodRes, pgtoRes, venRes] = await Promise.all([
        api.searchClientes({ page: 1, pageSize: 200 }),
        api.searchProdutos({ page: 1, pageSize: 200 }),
        api.getPagamentos(),
        api.getVendedores(),
      ]);
      await Promise.all([
        cacheCatalogSnapshot('clientes', cliRes.items),
        cacheCatalogSnapshot('produtos', prodRes.items),
        cacheCatalogSnapshot('pagamentos', pgtoRes),
        cacheCatalogSnapshot('vendedores', venRes),
      ]);
      setFeedback({
        type: 'info',
        text: `Carga offline atualizada: ${cliRes.items.length} clientes, ${prodRes.items.length} produtos, ${venRes.length} vendedores e ${pgtoRes.length} formas de pagamento.`,
      });
    } catch {
      setFeedback({ type: 'err', text: 'Não foi possível concluir a carga offline. Verifique a conexão.' });
    } finally {
      setDownloadingPack(false);
    }
  };

  const loadOffline = async () => {
    setOfflineOrders(await listOfflineOrders());
  };

  useEffect(() => {
    loadOffline();
    if (isOnline) {
      // Consulta automática somente leitura no Nereus (sem retransmitir pedidos)
      api
        .consultarPendentesNereus()
        .then((res) => {
          if (res.confirmedCount > 0) {
            setFeedback({
              type: 'info',
              text: `${res.confirmedCount} pedido(s) confirmado(s) no Nereus.`,
            });
            qc.invalidateQueries({ queryKey: ['local-orders'] });
            qc.invalidateQueries({ queryKey: ['erp-orders'] });
            qc.invalidateQueries({ queryKey: ['dashboard'] });
          }
        })
        .catch(() => {});
    }
  }, [isOnline, qc]);

  const ordersQuery = useQuery({
    queryKey: ['local-orders'],
    queryFn: () => api.listarPedidos(),
    enabled: isOnline,
  });

  const handleConsultarNoNereus = async (operationUuid: string) => {
    setSyncingUuid(operationUuid);
    setFeedback({ type: 'info', text: 'Consultando confirmação no Nereus...' });
    try {
      const res = await api.consultarPedidoNereus(operationUuid);
      setFeedback({
        type: res.found ? 'info' : 'warn',
        text: res.found
          ? res.nroPedido && res.nroPedido !== '0'
            ? `Pedido confirmado no Nereus! Nº ${res.nroPedido}.`
            : 'Pedido confirmado no Nereus!'
          : 'Pedido ainda não localizado no Nereus. Pronto para envio.',
      });
      await qc.invalidateQueries({ queryKey: ['local-orders'] });
      await qc.invalidateQueries({ queryKey: ['erp-orders'] });
      await qc.invalidateQueries({ queryKey: ['dashboard'] });
    } catch {
      setFeedback({ type: 'err', text: 'Aguardando conexão com o servidor.' });
    } finally {
      setSyncingUuid(null);
    }
  };

  const handleUploadOfflineOrder = async (order: LocalOrder) => {
    setSyncingUuid(order.operationUuid);
    setFeedback({ type: 'info', text: 'Enviando pedido ao Nereus...' });
    try {
      await api.salvarPedido({
        operationUuid: order.operationUuid,
        idVen: order.idVen > 0 ? order.idVen : null,
        idOpe: order.idOpe ?? null,
        idCli: order.idCli,
        clienteNome: order.clienteNome,
        tipo: order.tipo,
        idPgto: order.idPgto,
        pgtoDescricao: order.pgtoDescricao,
        parcelas: order.parcelas,
        pagamentos: order.pagamentos ?? [],
        observacoes: order.observacoes,
        salvarComoRascunho: order.status === 'rascunho',
        itens: order.itens,
      });
      await deleteOfflineOrder(order.operationUuid);
      await loadOffline();
      await qc.invalidateQueries({ queryKey: ['local-orders'] });
      await qc.invalidateQueries({ queryKey: ['dashboard'] });
      setFeedback({
        type: 'info',
        text: 'Pedido recebido pelo servidor e pronto para envio ao Nereus.',
      });
    } catch {
      setFeedback({
        type: 'err',
        text: 'Aguardando conexão com o servidor.',
      });
    } finally {
      setSyncingUuid(null);
    }
  };

  const handleSyncToErp = async (operationUuid: string) => {
    setSyncingUuid(operationUuid);
    setFeedback({ type: 'info', text: 'Enviando pedido ao Nereus...' });
    try {
      const res = await api.sincronizarPedido(operationUuid);
      setFeedback({
        type: 'info',
        text: res.message || 'Pedido enviado com sucesso!',
      });
      await qc.invalidateQueries({ queryKey: ['erp-orders'] });
    } catch (err) {
      const e = err as Error & { status?: number };
      const msg = e.message && !/TRN_VD_LOG|FireDAC|QRN_|libpq|HTTP|JSON|DataSnap/i.test(e.message)
        ? e.message
        : 'Pedido não enviado: verifique os dados do pedido ou tente novamente.';
      setFeedback({
        type: e.status === 423 ? 'warn' : 'err',
        text: msg,
      });
    } finally {
      setSyncingUuid(null);
      await qc.invalidateQueries({ queryKey: ['local-orders'] });
      await qc.invalidateQueries({ queryKey: ['dashboard'] });
    }
  };

  const combinedOrders: LocalOrder[] = useMemo(() => {
    const serverOrders = ordersQuery.data ?? [];
    return [
      ...offlineOrders.map((o) => ({ ...o, offlineOnly: true })),
      ...serverOrders.filter((s) => !offlineOrders.some((o) => o.operationUuid === s.operationUuid)),
    ];
  }, [offlineOrders, ordersQuery.data]);

  const counts = useMemo(
    () => ({
      todos: combinedOrders.length,
      pendentes: combinedOrders.filter((o) => o.status === 'pendente' || o.status === 'rascunho').length,
      enviados: combinedOrders.filter((o) => o.erpIntegrado || o.status === 'confirmado').length,
      pendencias: combinedOrders.filter((o) => o.status === 'rejeitado' || o.status === 'resultado_desconhecido').length,
    }),
    [combinedOrders]
  );

  const visibleOrders = useMemo(() => {
    switch (filter) {
      case 'pendentes':
        return combinedOrders.filter((o) => o.status === 'pendente' || o.status === 'rascunho');
      case 'enviados':
        return combinedOrders.filter((o) => o.erpIntegrado || o.status === 'confirmado');
      case 'pendencias':
        return combinedOrders.filter((o) => o.status === 'rejeitado' || o.status === 'resultado_desconhecido');
      default:
        return combinedOrders;
    }
  }, [combinedOrders, filter]);

  return (
    <div className="space-y-5 animate-fade-in">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-lg font-extrabold">Sincronização de Pedidos</h2>
          <p className="text-xs text-[var(--text-muted)]">
            Acompanhe seus pedidos pendentes, enviados ao Nereus e com pendências.
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Button
            variant="primary"
            size="sm"
            disabled={!isOnline || downloadingPack}
            onClick={handleDownloadOfflinePack}
          >
            <DownloadCloud className="h-3.5 w-3.5" />
            {downloadingPack ? 'Baixando carga...' : 'Baixar Carga Offline'}
          </Button>
          <Button
            variant="secondary"
            size="sm"
            onClick={() => {
              loadOffline();
              if (isOnline) {
                api.consultarPendentesNereus().catch(() => {});
              }
              qc.invalidateQueries({ queryKey: ['local-orders'] });
            }}
          >
            <RefreshCw className="h-3.5 w-3.5" />
            Atualizar
          </Button>
        </div>
      </div>

      {/* Filtros comerciais */}
      <div className="flex flex-wrap gap-2">
        {(
          [
            { id: 'todos', label: `Todos (${counts.todos})` },
            { id: 'pendentes', label: `Pendentes (${counts.pendentes})` },
            { id: 'enviados', label: `Enviados (${counts.enviados})` },
            { id: 'pendencias', label: `Com pendências (${counts.pendencias})` },
          ] as const
        ).map((tab) => (
          <Button
            key={tab.id}
            size="sm"
            variant={filter === tab.id ? 'primary' : 'secondary'}
            onClick={() => setFilter(tab.id)}
          >
            {tab.label}
          </Button>
        ))}
      </div>

      {feedback && (
        <div
          className={`flex items-start gap-2 rounded-2xl border p-3.5 text-xs ${
            feedback.type === 'warn'
              ? 'border-amber-500/35 bg-amber-500/10 text-amber-300'
              : feedback.type === 'err'
                ? 'border-rose-500/35 bg-rose-500/10 text-rose-300'
                : 'border-sky-500/35 bg-sky-500/10 text-sky-300'
          }`}
        >
          <ShieldAlert className="mt-0.5 h-4 w-4 shrink-0" />
          <span>{feedback.text}</span>
        </div>
      )}

      {/* Lista comercial de pedidos */}
      <div className="space-y-3">
        {visibleOrders.length === 0 ? (
          <Card className="p-10 text-center text-sm text-[var(--text-muted)]">
            Nenhum pedido encontrado neste filtro.
          </Card>
        ) : (
          visibleOrders.map((order) => {
            const meta = STATUS_META[order.status] ?? STATUS_META.pendente;
            const StatusIcon = meta.icon;
            const commercialMsg = sanitizeCommercialMessage(order);
            const needsCliFix =
              !order.erpIntegrado &&
              Boolean(order.erpMensagem && /CLI|classificado como cliente/i.test(order.erpMensagem));

            return (
              <Card key={order.operationUuid} className="p-4">
                <div className="flex flex-wrap items-start justify-between gap-3">
                  <div className="space-y-1.5">
                    <div className="flex flex-wrap items-center gap-2">
                      <Badge tone={meta.tone}>
                        <StatusIcon className="h-3 w-3" /> {meta.label}
                      </Badge>
                      <Badge tone="blue">{formatCommercialOrderNumber(order)}</Badge>
                      {order.offlineOnly && (
                        <Badge tone="amber">
                          <CloudOff className="h-3 w-3" /> Aguardando conexão
                        </Badge>
                      )}
                    </div>

                    <h3 className="text-sm font-bold">{order.clienteNome}</h3>

                    <div className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-[var(--text-muted)]">
                      <span className="inline-flex items-center gap-1">
                        <User className="h-3.5 w-3.5 text-[#00C8FF]" />
                        {vendedorNome || `Vendedor #${order.idVen}`}
                      </span>
                      <span className="inline-flex items-center gap-1">
                        <Calendar className="h-3.5 w-3.5 text-[#00C8FF]" />
                        {new Date(order.updatedAtUtc).toLocaleString('pt-BR')}
                      </span>
                      <span className="inline-flex items-center gap-1">
                        <CreditCard className="h-3.5 w-3.5 text-[#00C8FF]" />
                        {order.pgtoDescricao || 'Pagamento a definir'} ({order.parcelas}x) •{' '}
                        {order.itens.length} {order.itens.length === 1 ? 'item' : 'itens'}
                      </span>
                    </div>
                  </div>

                  <div className="text-right">
                    <p className="text-lg font-extrabold text-[#00C8FF]">{formatBRL(order.vrTotal)}</p>
                    <div className="mt-2 flex flex-wrap justify-end gap-2">
                      {needsCliFix && (
                        <Button
                          size="sm"
                          variant="secondary"
                          onClick={() => setEditingClientId(order.idCli)}
                        >
                          <UserRoundPen className="h-3.5 w-3.5" />
                          Editar Cliente
                        </Button>
                      )}
                      {onEditOrder && (order.status === 'rejeitado' || order.status === 'rascunho') && (
                        <Button size="sm" variant="primary" onClick={() => onEditOrder(order)}>
                          <FileEdit className="h-3.5 w-3.5" />
                          Corrigir Pedido
                        </Button>
                      )}
                      {!order.offlineOnly && !order.erpIntegrado && (
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={!isOnline || syncingUuid === order.operationUuid}
                          onClick={() => handleConsultarNoNereus(order.operationUuid)}
                        >
                          <Search className="h-3.5 w-3.5" />
                          Consultar no Nereus
                        </Button>
                      )}
                      {order.offlineOnly ? (
                        <Button
                          size="sm"
                          disabled={!isOnline || syncingUuid === order.operationUuid}
                          onClick={() => handleUploadOfflineOrder(order)}
                        >
                          <UploadCloud className="h-3.5 w-3.5" />
                          Enviar Pedido
                        </Button>
                      ) : (
                        !order.erpIntegrado && (
                          <Button
                            size="sm"
                            variant="primary"
                            disabled={
                              !isOnline ||
                              syncingUuid === order.operationUuid ||
                              order.status === 'resultado_desconhecido'
                            }
                            onClick={() => handleSyncToErp(order.operationUuid)}
                          >
                            {syncingUuid === order.operationUuid ? (
                              <RefreshCw className="h-3.5 w-3.5 animate-spin" />
                            ) : (
                              <Send className="h-3.5 w-3.5" />
                            )}
                            {syncingUuid === order.operationUuid
                              ? 'Enviando...'
                              : order.status === 'rejeitado'
                                ? 'Reenviar Pedido'
                                : 'Enviar Pedido'}
                          </Button>
                        )
                      )}
                    </div>
                  </div>
                </div>

                {commercialMsg && !order.erpIntegrado && (
                  <p className="mt-3 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/50 p-2.5 text-xs text-[var(--text-muted)]">
                    {commercialMsg}
                  </p>
                )}
              </Card>
            );
          })
        )}
      </div>

      {editingClientId !== null && (
        <ClienteEditorModal
          idPes={editingClientId}
          onClose={() => setEditingClientId(null)}
          onSaved={(_, msg) => {
            setFeedback({ type: 'info', text: `${msg} Agora você pode clicar em Enviar Pedido.` });
            qc.invalidateQueries({ queryKey: ['local-orders'] });
          }}
        />
      )}
    </div>
  );
}
