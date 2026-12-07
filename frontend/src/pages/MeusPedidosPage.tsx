import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  Building2,
  Calendar,
  ClipboardList,
  Copy,
  CreditCard,
  Eye,
  FileCheck2,
  Monitor,
  MessageCircle,
  Package,
  Printer,
  RefreshCw,
  User,
  X,
} from 'lucide-react';
import { BrandLoadingState } from '@/components/BrandLogo';
import { Badge, Button, Card } from '@/components/ui/primitives';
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
  const [erpStatusFilter, setErpStatusFilter] = useState<'TODOS' | 'ABERTO' | 'FECHADO' | 'CANCELADO'>('TODOS');
  const [page, setPage] = useState(1);
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const erpQuery = useQuery({
    queryKey: ['pedidos-erp', page],
    queryFn: () => api.listarPedidosErp(page, 20),
    enabled: isOnline && view === 'erp',
  });

  const detailQuery = useQuery({
    queryKey: ['pedido-erp-detalhe', selectedId],
    queryFn: () => api.obterPedidoErpDetalhe(selectedId!),
    enabled: !!selectedId,
  });

  const statusTone = (status: string): 'emerald' | 'blue' | 'amber' | 'rose' => {
    const s = status.toUpperCase();
    if (s === 'FECHADO') return 'emerald';
    if (s === 'ABERTO') return 'blue';
    if (s === 'CANCELADO' || s === 'ABORTADO') return 'rose';
    return 'amber';
  };

  const handlePrintCommercialPdf = (detail: ErpPedidoDetalhe) => {
    const win = window.open('', '_blank', 'width=860,height=720');
    if (!win) return;
    const cab = detail.cabecalho;
    const rowsHtml = detail.itens
      .map(
        (it) => `<tr>
          <td>${it.idProd}</td>
          <td>${it.descricao}</td>
          <td style="text-align:right">${it.qtde} ${it.unidade}</td>
          <td style="text-align:right">${formatBRL(it.vrVenda)}</td>
          <td style="text-align:right">${it.perDesconto.toFixed(1)}%</td>
          <td style="text-align:right"><strong>${formatBRL(it.vrTotal)}</strong></td>
        </tr>`
      )
      .join('');
    const pgtosHtml = detail.pagamentos
      .map((pg) => `<li>${pg.descricao}: <strong>${formatBRL(pg.vrPgto)}</strong></li>`)
      .join('');
    const nroLabel = cab.nroPedido && cab.nroPedido.trim() !== '0' ? `Nº ${cab.nroPedido}` : 'Sem numeração';
    win.document.write(`<!doctype html><html><head><title>Pedido Comercial ${nroLabel} - WDTECH</title>
      <style>
        body{font-family:Segoe UI,Arial,sans-serif;color:#0f172a;padding:24px;max-width:820px;margin:auto}
        .hdr{display:flex;justify-content:space-between;align-items:center;border-bottom:2px solid #005BFF;padding-bottom:12px;margin-bottom:16px}
        .brand{font-weight:800;font-size:18px;color:#030817}.slogan{font-size:11px;color:#005BFF;font-weight:600}
        .notice{background:#fef3c7;border:1px solid #f59e0b;color:#92400e;padding:8px 12px;border-radius:8px;font-size:11px;font-weight:700;margin-bottom:14px}
        .meta{display:grid;grid-template-columns:1fr 1fr;gap:6px 16px;font-size:12px;margin-bottom:16px}
        table{width:100%;border-collapse:collapse;font-size:12px}th,td{border-bottom:1px solid #e2e8f0;padding:7px 6px}
        th{background:#f8fafc;text-align:left;font-size:11px;text-transform:uppercase}
        .total{margin-top:14px;text-align:right;font-size:16px;font-weight:800;color:#005BFF}
        .foot{margin-top:24px;font-size:11px;color:#64748b;border-top:1px solid #e2e8f0;padding-top:10px}
      </style></head><body>
      <div class="hdr">
        <div><div class="brand">WDTECH Força de Vendas</div><div class="slogan">A tecnologia em suas mãos.</div></div>
        <div style="text-align:right"><strong>Pedido ${cab.tipo} ${nroLabel}</strong><br/><span style="font-size:12px">${new Date(`${cab.dtVenda}T00:00:00`).toLocaleDateString('pt-BR')} ${cab.hrVenda ?? ''}</span></div>
      </div>
      <div class="notice">DOCUMENTO COMERCIAL — ESTE PEDIDO NÃO É DOCUMENTO FISCAL (NF-e / NFC-e).</div>
      <div class="meta">
        <div><strong>Empresa:</strong> ${cab.empresaNome}</div>
        <div><strong>Situação:</strong> ${cab.status}</div>
        <div><strong>Cliente:</strong> ${cab.clienteNome}</div>
        <div><strong>Vendedor:</strong> ${cab.vendedorNome}</div>
        ${cab.estacaoNome ? `<div><strong>Estação:</strong> ${cab.estacaoNome}</div>` : ''}
      </div>
      <table><thead><tr><th>Cód.</th><th>Produto</th><th style="text-align:right">Qtde</th><th style="text-align:right">Unit.</th><th style="text-align:right">Desc.</th><th style="text-align:right">Total</th></tr></thead>
      <tbody>${rowsHtml}</tbody></table>
      <div class="total">Total do Pedido: ${formatBRL(cab.vrTotal)}</div>
      ${pgtosHtml ? `<div style="margin-top:12px;font-size:12px"><strong>Pagamentos:</strong><ul>${pgtosHtml}</ul></div>` : ''}
      <div class="foot">Emitido via WDTECH Força de Vendas • Integração Nereus.</div>
      <script>window.onload=function(){window.print();};</script></body></html>`);
    win.document.close();
  };

  return (
    <div className="space-y-4 animate-fade-in">
      <Card className="flex flex-wrap items-center justify-between gap-3 p-4">
        <div className="flex items-center gap-2.5">
          <ClipboardList className="h-5 w-5 text-[#00C8FF]" />
          <div>
            <h2 className="text-base font-extrabold">Meus Pedidos</h2>
            <p className="text-xs text-[var(--text-muted)]">
              Consulte pedidos registrados no Nereus ou acompanhe sua fila de envio.
            </p>
          </div>
        </div>
        <div className="flex items-center gap-2">
          <Button size="sm" variant={view === 'erp' ? 'primary' : 'secondary'} onClick={() => setView('erp')}>
            Pedidos no Nereus ({erpQuery.data?.totalCount?.toLocaleString('pt-BR') ?? '…'})
          </Button>
          <Button size="sm" variant={view === 'local' ? 'primary' : 'secondary'} onClick={() => setView('local')}>
            <RefreshCw className="h-3.5 w-3.5" />
            Fila Local / Pendentes
          </Button>
        </div>
      </Card>

      {view === 'local' ? (
        <SincronizacaoPage isOnline={isOnline} onEditOrder={onEditOrder} />
      ) : !isOnline ? (
        <Card className="p-8 text-center text-xs text-[var(--text-muted)]">
          Sem conexão com o servidor local para consultar pedidos no Nereus. Alterne para <strong>Fila Local / Pendentes</strong> para ver seus pedidos offline.
        </Card>
      ) : erpQuery.isLoading ? (
        <BrandLoadingState message="Consultando pedidos no Nereus..." />
      ) : erpQuery.isError ? (
        <Card className="p-6 text-center text-xs text-rose-400">
          {erpQuery.error instanceof Error ? erpQuery.error.message : 'Erro ao consultar pedidos no Nereus.'}
        </Card>
      ) : !erpQuery.data || erpQuery.data.items.length === 0 ? (
        <Card className="p-8 text-center text-xs text-[var(--text-muted)]">
          Nenhum pedido encontrado no Nereus para esta empresa/vendedor.
        </Card>
      ) : (
        <>
          <div className="flex flex-wrap items-center gap-1.5">
            {(
              [
                { key: 'TODOS', label: 'Todos' },
                { key: 'ABERTO', label: 'Integrados (Abertos)' },
                { key: 'FECHADO', label: 'Faturados' },
                { key: 'CANCELADO', label: 'Cancelados' },
              ] as const
            ).map((f) => (
              <Button
                key={f.key}
                size="sm"
                variant={erpStatusFilter === f.key ? 'primary' : 'secondary'}
                onClick={() => setErpStatusFilter(f.key)}
              >
                {f.label}
              </Button>
            ))}
          </div>
          <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
            {erpQuery.data.items
              .filter((ped: ErpPedidoResumo) =>
                erpStatusFilter === 'TODOS' ? true : ped.status.toUpperCase() === erpStatusFilter
              )
              .map((ped: ErpPedidoResumo) => (
              <Card
                key={ped.idPedido}
                className="flex flex-col justify-between p-4 hover:border-[#00C8FF]/45 transition-all"
              >
                <div>
                  <div className="flex items-start justify-between gap-2">
                    <div>
                      <p className="text-sm font-extrabold text-[#00C8FF]">
                        {ped.nroPedido && ped.nroPedido.trim() !== '0'
                          ? `Pedido Nº ${ped.nroPedido}`
                          : 'Pedido sem numeração'}
                      </p>
                      <p className="mt-0.5 text-sm font-bold">{ped.clienteNome}</p>
                    </div>
                    <div className="flex flex-col items-end gap-1">
                      <Badge tone={statusTone(ped.status)}>{ped.status}</Badge>
                      <span className="text-[10px] font-semibold text-[var(--text-muted)]">
                        {ped.tipo} {ped.situacao ? `• ${ped.situacao}` : ''}
                      </span>
                    </div>
                  </div>

                  <div className="mt-3 grid grid-cols-2 gap-1.5 text-xs text-[var(--text-muted)]">
                    <p className="flex items-center gap-1.5 truncate">
                      <Building2 className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
                      <span className="truncate">{ped.empresaNome}</span>
                    </p>
                    <p className="flex items-center gap-1.5 truncate">
                      <User className="h-3.5 w-3.5 shrink-0 text-[#7928FF]" />
                      <span className="truncate">{ped.vendedorNome}</span>
                    </p>
                    {ped.estacaoNome && (
                      <p className="flex items-center gap-1.5 truncate">
                        <Monitor className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
                        <span className="truncate">{ped.estacaoNome}</span>
                      </p>
                    )}
                    {ped.pagamentoResumo && (
                      <p className="flex items-center gap-1.5 truncate">
                        <CreditCard className="h-3.5 w-3.5 shrink-0 text-[#7928FF]" />
                        <span className="truncate">{ped.pagamentoResumo}</span>
                      </p>
                    )}
                    <p className="flex items-center gap-1.5">
                      <Calendar className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
                      {new Date(`${ped.dtVenda}T00:00:00`).toLocaleDateString('pt-BR')}
                      {ped.hrVenda ? ` ${ped.hrVenda.slice(0, 5)}` : ''}
                    </p>
                    <p className="flex items-center gap-1.5">
                      <Package className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
                      {ped.qtdeItens} {ped.qtdeItens === 1 ? 'item' : 'itens'}
                    </p>
                  </div>
                </div>

                <div className="mt-4 flex items-center justify-between border-t border-[var(--border-subtle)] pt-3">
                  <div>
                    <p className="text-base font-extrabold">{formatBRL(ped.vrTotal)}</p>
                    {ped.vrDesconto > 0 && (
                      <p className="text-[11px] text-emerald-400">Desconto: {formatBRL(ped.vrDesconto)}</p>
                    )}
                  </div>
                  <Button size="sm" variant="secondary" onClick={() => setSelectedId(ped.idPedido)}>
                    <Eye className="h-3.5 w-3.5 text-[#00C8FF]" />
                    Ver Itens e Pagamentos
                  </Button>
                </div>
              </Card>
            ))}
          </div>

          {erpQuery.data.totalCount > 20 && (
            <div className="flex items-center justify-between">
              <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                Anterior
              </Button>
              <span className="text-xs text-[var(--text-muted)]">
                Página {page} de {Math.ceil(erpQuery.data.totalCount / 20)}
              </span>
              <Button
                variant="secondary"
                size="sm"
                disabled={page * 20 >= erpQuery.data.totalCount}
                onClick={() => setPage((p) => p + 1)}
              >
                Próxima
              </Button>
            </div>
          )}
        </>
      )}

      {/* Modal Detalhe Completo do Pedido no Nereus */}
      {selectedId && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 p-4 backdrop-blur-sm">
          <Card className="w-full max-w-2xl max-h-[85vh] overflow-y-auto p-5 shadow-2xl animate-fade-in">
            <div className="mb-4 flex items-center justify-between border-b border-[var(--border-subtle)] pb-3">
              <div>
                <h3 className="text-base font-extrabold">
                  {detailQuery.data?.cabecalho.nroPedido && detailQuery.data.cabecalho.nroPedido.trim() !== '0'
                    ? `Pedido Nº ${detailQuery.data.cabecalho.nroPedido}`
                    : 'Detalhes do Pedido'}
                </h3>
                <p className="text-xs text-[var(--text-muted)]">
                  {detailQuery.data?.cabecalho.tipo ?? 'Pedido'} • {detailQuery.data?.cabecalho.status ?? ''}
                </p>
              </div>
              <Button variant="ghost" size="icon" onClick={() => setSelectedId(null)}>
                <X className="h-4 w-4" />
              </Button>
            </div>

            {detailQuery.isLoading ? (
              <p className="py-10 text-center text-xs text-[var(--text-muted)]">
                Carregando produtos e pagamentos do Nereus...
              </p>
            ) : !detailQuery.data ? (
              <p className="py-10 text-center text-xs text-rose-400">
                Não foi possível carregar os detalhes deste pedido.
              </p>
            ) : (
              <div className="space-y-4 text-xs">
                <div className="grid grid-cols-1 gap-2 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-3 sm:grid-cols-2">
                  <p>
                    <strong>Empresa:</strong> {detailQuery.data.cabecalho.empresaNome}
                  </p>
                  {detailQuery.data.cabecalho.estacaoNome && (
                    <p>
                      <strong>Estação:</strong> {detailQuery.data.cabecalho.estacaoNome}
                    </p>
                  )}
                  <p>
                    <strong>Situação:</strong> {detailQuery.data.cabecalho.status}
                  </p>
                  <p>
                    <strong>Cliente:</strong> {detailQuery.data.cabecalho.clienteNome}
                  </p>
                  <p>
                    <strong>Vendedor:</strong> {detailQuery.data.cabecalho.vendedorNome}
                  </p>
                  <p>
                    <strong>Data/Hora:</strong>{' '}
                    {new Date(`${detailQuery.data.cabecalho.dtVenda}T00:00:00`).toLocaleDateString('pt-BR')}{' '}
                    {detailQuery.data.cabecalho.hrVenda ?? ''}
                  </p>
                  <p>
                    <strong>Total:</strong>{' '}
                    <span className="font-extrabold text-[#00C8FF]">
                      {formatBRL(detailQuery.data.cabecalho.vrTotal)}
                    </span>
                  </p>
                </div>

                <div>
                  <h4 className="mb-2 flex items-center gap-1.5 font-bold">
                    <Package className="h-4 w-4 text-[#00C8FF]" />
                    Produtos ({detailQuery.data.itens.length})
                  </h4>
                  <div className="space-y-1.5">
                    {detailQuery.data.itens.map((it) => (
                      <div
                        key={`${it.sequencia}-${it.idProd}`}
                        className="flex items-center justify-between gap-2 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/30 p-2.5"
                      >
                        <div className="min-w-0">
                          <p className="truncate font-semibold">
                            #{it.idProd} • {it.descricao}
                          </p>
                          <p className="text-[11px] text-[var(--text-muted)]">
                            {it.qtde} {it.unidade} × {formatBRL(it.vrVenda)}
                            {it.vrDesconto > 0 ? ` • Desc: ${formatBRL(it.vrDesconto)}` : ''}
                          </p>
                        </div>
                        <p className="shrink-0 font-bold text-[#00C8FF]">{formatBRL(it.vrTotal)}</p>
                      </div>
                    ))}
                  </div>
                </div>

                <div>
                  <h4 className="mb-2 flex items-center gap-1.5 font-bold">
                    <CreditCard className="h-4 w-4 text-[#7928FF]" />
                    Pagamentos ({detailQuery.data.pagamentos.length})
                  </h4>
                  <div className="space-y-1.5">
                    {detailQuery.data.pagamentos.length === 0 ? (
                      <p className="text-[var(--text-muted)]">Nenhum pagamento registrado.</p>
                    ) : (
                      detailQuery.data.pagamentos.map((pg) => (
                        <div
                          key={`${pg.sequencia}-${pg.idPgto}`}
                          className="flex items-center justify-between rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/30 p-2.5"
                        >
                          <span className="font-semibold">
                            #{pg.idPgto} • {pg.descricao}
                          </span>
                          <span className="font-bold text-emerald-400">{formatBRL(pg.vrPgto)}</span>
                        </div>
                      ))
                    )}
                    <div className="flex items-center justify-end gap-2 pt-2 border-t border-[var(--border-subtle)]">
                      <Button
                        size="sm"
                        variant="secondary"
                        onClick={() => handlePrintCommercialPdf(detailQuery.data!)}
                      >
                        <Printer className="h-3.5 w-3.5 text-[#00C8FF]" />
                        PDF / Imprimir
                      </Button>
                      <a className="inline-flex items-center justify-center gap-1.5 rounded-xl bg-emerald-600 px-3 py-2 text-xs font-semibold text-white"
                         href={`https://wa.me/?text=${encodeURIComponent([
                           'Pedido comercial WDTECH',
                           detailQuery.data.cabecalho.nroPedido ? 'Pedido ' + detailQuery.data.cabecalho.nroPedido : '',
                           'Cliente: ' + detailQuery.data.cabecalho.clienteNome,
                           ...detailQuery.data.itens.map(it => `${it.qtde} ${it.unidade} — ${it.descricao}: ${formatBRL(it.vrTotal)}`),
                           'Total: ' + formatBRL(detailQuery.data.cabecalho.vrTotal),
                         ].filter(Boolean).join('\n'))}`} target="_blank" rel="noreferrer">
                        <MessageCircle className="h-3.5 w-3.5" /> WhatsApp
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
                          Duplicar Pedido
                        </Button>
                      )}
                    </div>

                    {/* Documentos Fiscais Vinculados (NF-e / NFC-e) */}
                    <div>
                      <h4 className="mb-2 flex items-center gap-1.5 font-bold">
                        <FileCheck2 className="h-4 w-4 text-emerald-400" />
                        Documentos Fiscais ({detailQuery.data.documentosFiscais?.length ?? 0})
                      </h4>
                      {!detailQuery.data.documentosFiscais || detailQuery.data.documentosFiscais.length === 0 ? (
                        <p className="text-[var(--text-muted)]">
                          Aguardando faturamento — nenhum documento fiscal (NF-e / NFC-e) vinculado ainda.
                        </p>
                      ) : (
                        <div className="space-y-1.5">
                          {detailQuery.data.documentosFiscais.map((doc, idx) => (
                            <div
                              key={`${doc.tipoDocumento}-${doc.numero}-${idx}`}
                              className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/30 p-2.5"
                            >
                              <div>
                                <p className="font-bold">
                                  {doc.tipoDocumento} Nº {doc.numero}
                                  {doc.serie ? ` • Série ${doc.serie}` : ''}
                                </p>
                                {doc.chaveAcesso && (
                                  <p className="text-[10px] font-mono text-[var(--text-muted)]">
                                    Chave: {doc.chaveAcesso}
                                  </p>
                                )}
                              </div>
                              <div className="flex items-center gap-2">
                                <Badge
                                  tone={
                                    doc.situacaoFiscal === 'Autorizado'
                                      ? 'emerald'
                                      : doc.situacaoFiscal === 'Cancelado' || doc.situacaoFiscal === 'Rejeitado'
                                        ? 'rose'
                                        : 'amber'
                                  }
                                >
                                  {doc.situacaoFiscal}
                                </Badge>
                                {doc.valorTotal > 0 && (
                                  <span className="font-bold text-[#00C8FF]">{formatBRL(doc.valorTotal)}</span>
                                )}
                              </div>
                            </div>
                          ))}
                        </div>
                      )}
                    </div>
                  </div>
                </div>
              </div>
            )}
          </Card>
        </div>
      )}
    </div>
  );
}
