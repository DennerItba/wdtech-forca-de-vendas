import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { ChevronRight, Copy, MessageCircle, Printer, X } from 'lucide-react';
import { Button, Card } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { formatBRL } from '@/lib/utils';
import { SincronizacaoPage } from '@/pages/SincronizacaoPage';
import type { ErpPedidoDetalhe, ErpPedidoResumo, LocalOrder } from '@/types/api';

interface MeusPedidosPageProps {
  isOnline: boolean;
  onEditOrder?: (order: LocalOrder) => void;
  onDuplicateOrder?: (detail: ErpPedidoDetalhe) => void;
}

export function MeusPedidosPage({ isOnline, onEditOrder, onDuplicateOrder }: MeusPedidosPageProps) {
  const [view, setView] = useState<'erp' | 'local'>('erp');
  const [page, setPage] = useState(1);
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const erpQuery = useQuery({
    queryKey: ['pedidos-erp', page],
    queryFn: () => api.listarPedidosErp(page, 25),
    enabled: isOnline && view === 'erp',
  });

  const detailQuery = useQuery({
    queryKey: ['pedido-erp-detalhe', selectedId],
    queryFn: () => api.obterPedidoErpDetalhe(selectedId!),
    enabled: !!selectedId,
  });

  const handlePrintCommercialPdf = (detail: ErpPedidoDetalhe) => {
    const win = window.open('', '_blank', 'width=860,height=720');
    if (!win) return;
    const cab = detail.cabecalho;
    const rowsHtml = detail.itens
      .map(
        (it) => `<tr>
          <td>${it.descricao}</td>
          <td style="text-align:right">${it.qtde} ${it.unidade}</td>
          <td style="text-align:right">${formatBRL(it.vrVenda)}</td>
          <td style="text-align:right">${it.perDesconto > 0 ? `${it.perDesconto.toFixed(1)}%` : '—'}</td>
          <td style="text-align:right"><strong>${formatBRL(it.vrTotal)}</strong></td>
        </tr>`
      )
      .join('');
    const pgtosHtml = detail.pagamentos
      .map((pg) => `<li>${pg.descricao}: <strong>${formatBRL(pg.vrPgto)}</strong></li>`)
      .join('');
    const nroLabel = cab.nroPedido && cab.nroPedido.trim() !== '0' ? `Nº ${cab.nroPedido}` : 'Sem numeração';
    win.document.write(`<!doctype html><html><head><title>Pedido ${nroLabel} - WDTECH</title>
      <style>
        body{font-family:Segoe UI,Arial,sans-serif;color:#0f172a;padding:24px;max-width:820px;margin:auto}
        .hdr{display:flex;justify-content:space-between;align-items:center;border-bottom:2px solid #005BFF;padding-bottom:12px;margin-bottom:16px}
        .brand{font-weight:800;font-size:18px;color:#030817}
        .notice{background:#fef3c7;border:1px solid #f59e0b;color:#92400e;padding:8px 12px;border-radius:8px;font-size:11px;font-weight:700;margin-bottom:14px}
        .meta{display:grid;grid-template-columns:1fr 1fr;gap:6px 16px;font-size:12px;margin-bottom:16px}
        table{width:100%;border-collapse:collapse;font-size:12px}th,td{border-bottom:1px solid #e2e8f0;padding:7px 6px}
        th{background:#f8fafc;text-align:left;font-size:11px;text-transform:uppercase}
        .total{margin-top:14px;text-align:right;font-size:16px;font-weight:800;color:#005BFF}
        .foot{margin-top:24px;font-size:11px;color:#64748b;border-top:1px solid #e2e8f0;padding-top:10px}
      </style></head><body>
      <div class="hdr">
        <div class="brand">WDTECH Força de Vendas</div>
        <div style="text-align:right"><strong>Pedido ${cab.tipo} ${nroLabel}</strong><br/><span style="font-size:12px">${new Date(`${cab.dtVenda}T00:00:00`).toLocaleDateString('pt-BR')} ${cab.hrVenda ?? ''}</span></div>
      </div>
      <div class="notice">DOCUMENTO COMERCIAL — ESTE PEDIDO NÃO É DOCUMENTO FISCAL (NF-e / NFC-e).</div>
      <div class="meta">
        <div><strong>Cliente:</strong> ${cab.clienteNome}</div>
        <div><strong>Situação:</strong> ${cab.status}</div>
        <div><strong>Vendedor:</strong> ${cab.vendedorNome}</div>
      </div>
      <table><thead><tr><th>Produto</th><th style="text-align:right">Qtde</th><th style="text-align:right">Unit.</th><th style="text-align:right">Desc.</th><th style="text-align:right">Total</th></tr></thead>
      <tbody>${rowsHtml}</tbody></table>
      <div class="total">Total do Pedido: ${formatBRL(cab.vrTotal)}</div>
      ${pgtosHtml ? `<div style="margin-top:12px;font-size:12px"><strong>Pagamento:</strong><ul>${pgtosHtml}</ul></div>` : ''}
      <div class="foot">Emitido via WDTECH Força de Vendas • Integração Nereus.</div>
      <script>window.onload=function(){window.print();};</script></body></html>`);
    win.document.close();
  };

  return (
    <div className="space-y-3">
      <div className="flex items-center gap-2">
        <Button size="sm" variant={view === 'erp' ? 'primary' : 'secondary'} onClick={() => setView('erp')}>
          Pedidos enviados
        </Button>
        <Button size="sm" variant={view === 'local' ? 'primary' : 'secondary'} onClick={() => setView('local')}>
          Pendentes / Offline
        </Button>
      </div>

      {view === 'local' ? (
        <SincronizacaoPage isOnline={isOnline} onEditOrder={onEditOrder} />
      ) : !isOnline ? (
        <p className="py-6 text-sm text-[var(--text-muted)]">
          Sem conexão com o servidor. Alterne para <strong>Pendentes / Offline</strong> para consultar seus pedidos locais.
        </p>
      ) : erpQuery.isLoading ? (
        <p className="py-6 text-sm text-[var(--text-muted)]">Carregando pedidos...</p>
      ) : erpQuery.isError ? (
        <p className="py-6 text-sm text-rose-400">
          {erpQuery.error instanceof Error ? erpQuery.error.message : 'Erro ao consultar pedidos.'}
        </p>
      ) : !erpQuery.data || erpQuery.data.items.length === 0 ? (
        <p className="py-6 text-sm text-[var(--text-muted)]">Nenhum pedido encontrado.</p>
      ) : (
        <>
          <div className="divide-y divide-[var(--border-subtle)] border-y border-[var(--border-subtle)]">
            {erpQuery.data.items.map((ped: ErpPedidoResumo) => (
              <button
                key={ped.idPedido}
                type="button"
                onClick={() => setSelectedId(ped.idPedido)}
                className="flex w-full items-center justify-between gap-3 py-3 text-left hover:bg-[var(--bg-elevated)]/40 transition-colors cursor-pointer"
              >
                <div className="min-w-0 flex-1">
                  <p className="truncate text-sm font-medium">{ped.clienteNome}</p>
                  <p className="truncate text-xs text-[var(--text-muted)]">
                    {ped.nroPedido && ped.nroPedido.trim() !== '0' ? `Pedido ${ped.nroPedido}` : 'Pedido'} •{' '}
                    {new Date(`${ped.dtVenda}T00:00:00`).toLocaleDateString('pt-BR')} • {ped.status}
                  </p>
                </div>
                <div className="flex items-center gap-2 shrink-0">
                  <span className="text-sm font-semibold">{formatBRL(ped.vrTotal)}</span>
                  <ChevronRight className="h-4 w-4 text-[var(--text-muted)]" />
                </div>
              </button>
            ))}
          </div>

          {erpQuery.data.totalCount > 25 && (
            <div className="flex items-center justify-between">
              <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                Anterior
              </Button>
              <span className="text-xs text-[var(--text-muted)]">
                {page} / {Math.ceil(erpQuery.data.totalCount / 25)}
              </span>
              <Button
                variant="secondary"
                size="sm"
                disabled={page * 25 >= erpQuery.data.totalCount}
                onClick={() => setPage((p) => p + 1)}
              >
                Próxima
              </Button>
            </div>
          )}
        </>
      )}

      {/* Modal Simples de Detalhes do Pedido */}
      {selectedId && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/70 p-4">
          <Card className="w-full max-w-xl max-h-[85vh] overflow-y-auto p-5 space-y-4">
            <div className="flex items-start justify-between gap-2 border-b border-[var(--border-subtle)] pb-3">
              <div>
                <h3 className="text-base font-semibold">
                  {detailQuery.data?.cabecalho.nroPedido && detailQuery.data.cabecalho.nroPedido.trim() !== '0'
                    ? `Pedido Nº ${detailQuery.data.cabecalho.nroPedido}`
                    : 'Detalhes do Pedido'}
                </h3>
                {detailQuery.data && (
                  <p className="text-xs text-[var(--text-muted)]">
                    {detailQuery.data.cabecalho.tipo} • {detailQuery.data.cabecalho.status}
                  </p>
                )}
              </div>
              <button
                type="button"
                onClick={() => setSelectedId(null)}
                className="p-1 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                aria-label="Fechar"
              >
                <X className="h-4 w-4" />
              </button>
            </div>

            {detailQuery.isLoading ? (
              <p className="py-6 text-center text-sm text-[var(--text-muted)]">Carregando pedido...</p>
            ) : !detailQuery.data ? (
              <p className="py-6 text-center text-sm text-rose-400">Não foi possível carregar o pedido.</p>
            ) : (
              <div className="space-y-4 text-sm">
                <div className="space-y-1 text-xs">
                  <p>
                    <span className="text-[var(--text-muted)]">Cliente:</span>{' '}
                    <strong>{detailQuery.data.cabecalho.clienteNome}</strong>
                  </p>
                  <p>
                    <span className="text-[var(--text-muted)]">Vendedor:</span>{' '}
                    {detailQuery.data.cabecalho.vendedorNome}
                  </p>
                  <p>
                    <span className="text-[var(--text-muted)]">Data:</span>{' '}
                    {new Date(`${detailQuery.data.cabecalho.dtVenda}T00:00:00`).toLocaleDateString('pt-BR')}{' '}
                    {detailQuery.data.cabecalho.hrVenda ?? ''}
                  </p>
                </div>

                <div className="divide-y divide-[var(--border-subtle)] border-y border-[var(--border-subtle)]">
                  {detailQuery.data.itens.map((it) => (
                    <div key={`${it.sequencia}-${it.idProd}`} className="flex items-center justify-between gap-2 py-2.5 text-xs">
                      <div className="min-w-0">
                        <p className="truncate font-medium">{it.descricao}</p>
                        <p className="text-[var(--text-muted)]">
                          {it.qtde} {it.unidade} × {formatBRL(it.vrVenda)}
                          {it.vrDesconto > 0 ? ` • Desc. ${formatBRL(it.vrDesconto)}` : ''}
                        </p>
                      </div>
                      <span className="shrink-0 font-semibold">{formatBRL(it.vrTotal)}</span>
                    </div>
                  ))}
                </div>

                {detailQuery.data.pagamentos.length > 0 && (
                  <div className="space-y-1 text-xs">
                    <p className="font-semibold text-[var(--text-muted)]">Pagamento</p>
                    {detailQuery.data.pagamentos.map((pg) => (
                      <div key={`${pg.sequencia}-${pg.idPgto}`} className="flex justify-between">
                        <span>{pg.descricao}</span>
                        <span className="font-semibold">{formatBRL(pg.vrPgto)}</span>
                      </div>
                    ))}
                  </div>
                )}

                <div className="flex items-center justify-between border-t border-[var(--border-subtle)] pt-3 text-base font-bold">
                  <span>Total</span>
                  <span>{formatBRL(detailQuery.data.cabecalho.vrTotal)}</span>
                </div>

                <div className="flex flex-wrap items-center justify-end gap-2 pt-1">
                  <Button size="sm" variant="secondary" onClick={() => handlePrintCommercialPdf(detailQuery.data!)}>
                    <Printer className="h-3.5 w-3.5" />
                    PDF / Imprimir
                  </Button>
                  <a
                    className="inline-flex h-8 items-center justify-center gap-1.5 rounded-xl bg-emerald-600 px-3 text-xs font-semibold text-white hover:bg-emerald-500"
                    href={`https://wa.me/?text=${encodeURIComponent(
                      [
                        'Pedido comercial WDTECH',
                        detailQuery.data.cabecalho.nroPedido ? `Pedido ${detailQuery.data.cabecalho.nroPedido}` : '',
                        `Cliente: ${detailQuery.data.cabecalho.clienteNome}`,
                        ...detailQuery.data.itens.map(
                          (it) => `${it.qtde} ${it.unidade} — ${it.descricao}: ${formatBRL(it.vrTotal)}`
                        ),
                        `Total: ${formatBRL(detailQuery.data.cabecalho.vrTotal)}`,
                      ]
                        .filter(Boolean)
                        .join('\n')
                    )}`}
                    target="_blank"
                    rel="noreferrer"
                  >
                    <MessageCircle className="h-3.5 w-3.5" />
                    WhatsApp
                  </a>
                  {onDuplicateOrder && (
                    <Button
                      size="sm"
                      variant="primary"
                      onClick={() => {
                        onDuplicateOrder(detailQuery.data!);
                        setSelectedId(null);
                      }}
                    >
                      <Copy className="h-3.5 w-3.5" />
                      Duplicar
                    </Button>
                  )}
                </div>
              </div>
            )}
          </Card>
        </div>
      )}
    </div>
  );
}
