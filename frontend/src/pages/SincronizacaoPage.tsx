import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  AlertOctagon,
  CheckCircle2,
  Clock,
  CloudOff,
  FileEdit,
  RefreshCw,
  Search,
  ShieldAlert,
  UploadCloud,
  UserRoundPen,
} from 'lucide-react';
import { ClienteEditorModal } from '@/components/ClienteEditorModal';
import { Badge, Button, Card } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { deleteOfflineOrder, listOfflineOrders } from '@/lib/indexedDb';
import { formatBRL } from '@/lib/utils';
import type { LocalOrder, OrderQueueStatus } from '@/types/api';

interface SincronizacaoPageProps {
  isOnline: boolean;
  onEditOrder?: (order: LocalOrder) => void;
}

const STATUS_META: Record<
  OrderQueueStatus,
  { label: string; tone: 'slate' | 'amber' | 'emerald' | 'rose'; icon: typeof Clock }
> = {
  rascunho: { label: 'Rascunho', tone: 'slate', icon: FileEdit },
  pendente: { label: 'Pedido pendente de envio', tone: 'amber', icon: Clock },
  confirmado: { label: 'Pedido enviado com sucesso', tone: 'emerald', icon: CheckCircle2 },
  rejeitado: { label: 'Pedido não enviado', tone: 'rose', icon: AlertOctagon },
  resultado_desconhecido: { label: 'Aguardando confirmação do Nereus', tone: 'rose', icon: ShieldAlert },
};

export function SincronizacaoPage({ isOnline, onEditOrder }: SincronizacaoPageProps) {
  const qc = useQueryClient();
  const [offlineOrders, setOfflineOrders] = useState<LocalOrder[]>([]);
  const [syncingUuid, setSyncingUuid] = useState<string | null>(null);
  const [feedback, setFeedback] = useState<{ type: 'info' | 'warn' | 'err'; text: string } | null>(null);
  const [editingClientId, setEditingClientId] = useState<number | null>(null);

  const loadOffline = async () => {
    setOfflineOrders(await listOfflineOrders());
  };

  useEffect(() => {
    loadOffline();
    if (isOnline) {
      // Consulta automática somente leitura no Nereus (SEM retransmitir pedidos)
      api
        .consultarPendentesNereus()
        .then((res) => {
          if (res.confirmedCount > 0) {
            setFeedback({
              type: 'info',
              text: `${res.confirmedCount} pedido(s) confirmado(s) automaticamente no Nereus.`,
            });
            qc.invalidateQueries({ queryKey: ['local-orders'] });
            qc.invalidateQueries({ queryKey: ['erp-orders'] });
            qc.invalidateQueries({ queryKey: ['dashboard'] });
          }
        })
        .catch(() => {});
    }
  }, [isOnline, qc]);

  const handleConsultarNoNereus = async (operationUuid: string) => {
    setSyncingUuid(operationUuid);
    setFeedback({ type: 'info', text: 'Consultando confirmação do pedido no Nereus...' });
    try {
      const res = await api.consultarPedidoNereus(operationUuid);
      setFeedback({ type: res.found ? 'info' : 'warn', text: res.message });
      await qc.invalidateQueries({ queryKey: ['local-orders'] });
      await qc.invalidateQueries({ queryKey: ['erp-orders'] });
      await qc.invalidateQueries({ queryKey: ['dashboard'] });
    } catch (err) {
      setFeedback({
        type: 'err',
        text: err instanceof Error ? err.message : 'Aguardando conexão com o servidor.',
      });
    } finally {
      setSyncingUuid(null);
    }
  };

  const ordersQuery = useQuery({
    queryKey: ['local-orders'],
    queryFn: () => api.listarPedidos(),
    enabled: isOnline,
  });

  const errorsQuery = useQuery({
    queryKey: ['sync-errors'],
    queryFn: api.listarErrosSync,
    enabled: isOnline,
  });

  const handleUploadOfflineOrder = async (order: LocalOrder) => {
    setSyncingUuid(order.operationUuid);
    setFeedback(null);
    try {
      await api.salvarPedido({
        operationUuid: order.operationUuid,
        idCli: order.idCli,
        clienteNome: order.clienteNome,
        tipo: order.tipo,
        idPgto: order.idPgto,
        pgtoDescricao: order.pgtoDescricao,
        parcelas: order.parcelas,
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
        text: `Pedido ${order.operationUuid.slice(0, 8)} enviado para a fila do servidor local com idempotência garantida.`,
      });
    } catch (err) {
      setFeedback({
        type: 'err',
        text: err instanceof Error ? err.message : 'Falha ao enviar pedido offline.',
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
      setFeedback({ type: 'info', text: res.message || 'Pedido enviado com sucesso!' });
      await qc.invalidateQueries({ queryKey: ['erp-orders'] });
    } catch (err) {
      const e = err as Error & { status?: number };
      setFeedback({
        type: e.status === 423 ? 'warn' : 'err',
        text: e.message || 'Aguardando conexão com o servidor.',
      });
    } finally {
      setSyncingUuid(null);
      await qc.invalidateQueries({ queryKey: ['local-orders'] });
      await qc.invalidateQueries({ queryKey: ['sync-errors'] });
      await qc.invalidateQueries({ queryKey: ['dashboard'] });
    }
  };

  const serverOrders = ordersQuery.data ?? [];
  const combinedOrders: LocalOrder[] = [
    ...offlineOrders.map((o) => ({ ...o, offlineOnly: true })),
    ...serverOrders.filter((s) => !offlineOrders.some((o) => o.operationUuid === s.operationUuid)),
  ];

  return (
    <div className="space-y-5 animate-fade-in">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h2 className="text-lg font-extrabold">Sincronização de Pedidos</h2>
          <p className="text-xs text-[var(--text-muted)]">
            Envio individual de pedidos ao Nereus com prevenção de duplicidade e confirmação efetiva.
          </p>
        </div>
        <Button
          variant="secondary"
          size="sm"
          onClick={() => {
            loadOffline();
            qc.invalidateQueries({ queryKey: ['local-orders'] });
            qc.invalidateQueries({ queryKey: ['sync-errors'] });
          }}
        >
          <RefreshCw className="h-3.5 w-3.5" />
          Atualizar Fila
        </Button>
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

      {/* Lista de pedidos */}
      <div className="space-y-3">
        {combinedOrders.length === 0 ? (
          <Card className="p-10 text-center text-sm text-[var(--text-muted)]">
            Nenhum pedido ou orçamento na fila local. Monte um pedido no catálogo para testar a fila persistente.
          </Card>
        ) : (
          combinedOrders.map((order) => {
            const meta = STATUS_META[order.status] ?? STATUS_META.pendente;
            const StatusIcon = meta.icon;
            return (
              <Card key={order.operationUuid} className="p-4">
                <div className="flex flex-wrap items-start justify-between gap-3">
                  <div>
                    <div className="flex flex-wrap items-center gap-2">
                      <Badge tone={meta.tone}>
                        <StatusIcon className="h-3 w-3" /> {meta.label}
                      </Badge>
                      <Badge tone="blue">{order.tipo}</Badge>
                      {order.offlineOnly && (
                        <Badge tone="amber">
                          <CloudOff className="h-3 w-3" /> Aguardando conexão com o servidor
                        </Badge>
                      )}
                      {order.erpIntegrado && order.erpPedidoId && (
                        <Badge tone="emerald">Nº Nereus: {order.erpPedidoId}</Badge>
                      )}
                    </div>
                    <h3 className="mt-2 text-sm font-bold">{order.clienteNome}</h3>
                    <p className="text-[11px] font-mono text-[var(--text-muted)]">
                      UUID: {order.operationUuid}
                    </p>
                    <p className="mt-1 text-xs text-[var(--text-muted)]">
                      {order.itens.length} item(ns) • {order.pgtoDescricao || 'Pagamento padrão'} ({order.parcelas}x)
                    </p>
                  </div>

                  <div className="text-right">
                    <p className="text-lg font-extrabold text-sky-400">{formatBRL(order.vrTotal)}</p>
                    <p className="text-[11px] text-[var(--text-muted)]">
                      {new Date(order.updatedAtUtc).toLocaleString('pt-BR')}
                    </p>
                    <div className="mt-2 flex flex-wrap justify-end gap-2">
                      {!order.erpIntegrado &&
                        order.erpMensagem &&
                        /CLI|classificado como cliente/i.test(order.erpMensagem) && (
                          <Button
                            size="sm"
                            variant="secondary"
                            onClick={() => setEditingClientId(order.idCli)}
                          >
                            <UserRoundPen className="h-3.5 w-3.5" />
                            Editar Cliente (CLI)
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
                          Enviar p/ API Local
                        </Button>
                      ) : (
                        <Button
                          size="sm"
                          variant="secondary"
                          disabled={
                            !isOnline ||
                            syncingUuid === order.operationUuid ||
                            order.erpIntegrado ||
                            order.status === 'resultado_desconhecido'
                          }
                          onClick={() => handleSyncToErp(order.operationUuid)}
                        >
                          <RefreshCw
                            className={`h-3.5 w-3.5 ${syncingUuid === order.operationUuid ? 'animate-spin' : ''}`}
                          />
                          {syncingUuid === order.operationUuid
                            ? 'Enviando pedido ao Nereus...'
                            : order.status === 'resultado_desconhecido'
                              ? 'Aguardando confirmação do Nereus'
                              : order.erpIntegrado
                                ? 'Pedido enviado'
                                : order.status === 'rejeitado'
                                  ? 'Reenviar Pedido'
                                  : 'Enviar Pedido'}
                        </Button>
                      )}
                    </div>
                  </div>
                </div>

                {order.erpMensagem && (
                  <p className="mt-3 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/50 p-2.5 text-xs text-[var(--text-muted)]">
                    {order.erpMensagem}
                  </p>
                )}
              </Card>
            );
          })
        )}
      </div>

      {/* Histórico de Erros de Sincronização */}
      <Card className="p-4">
        <h3 className="mb-3 text-sm font-bold">Histórico de Tentativas e Erros de Sincronização</h3>
        {!errorsQuery.data || errorsQuery.data.length === 0 ? (
          <p className="text-xs text-[var(--text-muted)]">Nenhum erro de sincronização registrado.</p>
        ) : (
          <div className="space-y-2">
            {errorsQuery.data.map((err) => (
              <div
                key={err.id}
                className="flex flex-col gap-1 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/30 p-2.5 text-xs sm:flex-row sm:items-center sm:justify-between"
              >
                <div>
                  <span className="font-mono font-bold text-amber-400">{err.errorCode}</span>
                  <span className="mx-1.5 text-[var(--text-muted)]">•</span>
                  <span className="font-mono text-[11px] text-[var(--text-muted)]">
                    {err.operationUuid.slice(0, 8)}
                  </span>
                  <p className="mt-0.5 text-[var(--text-muted)]">{err.errorMessage}</p>
                </div>
                <span className="shrink-0 text-[11px] text-[var(--text-muted)]">
                  {new Date(err.attemptedAtUtc).toLocaleString('pt-BR')}
                </span>
              </div>
            ))}
          </div>
        )}
      </Card>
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
