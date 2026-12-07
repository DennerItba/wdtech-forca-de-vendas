import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  AlertTriangle,
  BadgeCheck,
  CheckCircle2,
  FileText,
  Lock,
  MessageCircle,
  Minus,
  Plus,
  Printer,
  RefreshCw,
  Save,
  Search,
  Send,
  ShoppingCart,
  Trash2,
  UserCheck,
  UserRoundPen,
} from 'lucide-react';
import { ClienteEditorModal } from '@/components/ClienteEditorModal';
import { Badge, Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { buildWhatsAppMessage, formatBRL } from '@/lib/utils';
import type {
  CartState,
  FormaPagamento,
  OrderPaymentInput,
  OrderRevalidationResult,
  UserProfile,
  VendedorOption,
} from '@/types/api';

interface CartPanelProps {
  saleFlow?: boolean;
  productPicker?: import('react').ReactNode;
  cart: CartState;
  user: UserProfile;
  vendedores: VendedorOption[];
  pagamentos: FormaPagamento[];
  isOnline: boolean;
  onUpdateCart: (updater: (prev: CartState) => CartState) => void;
  onSelectClientClick: () => void;
  onSubmitOrder: (asDraft: boolean) => Promise<void>;
  submitting: boolean;
}

export function CartPanel({
  saleFlow = false,
  productPicker,
  cart,
  user,
  vendedores,
  pagamentos,
  isOnline,
  onUpdateCart,
  onSelectClientClick,
  onSubmitOrder,
  submitting,
}: CartPanelProps) {
  const [revalidation, setRevalidation] = useState<OrderRevalidationResult | null>(null);
  const [revalidating, setRevalidating] = useState(false);
  const [showManagerModal, setShowManagerModal] = useState(false);
  const [mgrUser, setMgrUser] = useState('gerente');
  const [mgrPass, setMgrPass] = useState('');
  const [mgrReason, setMgrReason] = useState('');
  const [mgrError, setMgrError] = useState<string | null>(null);
  const [editingClientId, setEditingClientId] = useState<number | null>(null);
  const [newPgtoId, setNewPgtoId] = useState<number | ''>('');
  const [newPgtoValor, setNewPgtoValor] = useState<string>('');
  const [newPgtoParcelas, setNewPgtoParcelas] = useState<number>(1);
  const [sellerPickerOpen, setSellerPickerOpen] = useState(false);
  const [sellerQuery, setSellerQuery] = useState('');
  const [debouncedSellerQuery, setDebouncedSellerQuery] = useState('');

  useEffect(() => {
    const t = setTimeout(() => setDebouncedSellerQuery(sellerQuery.trim()), 250);
    return () => clearTimeout(t);
  }, [sellerQuery]);

  const sellerSearchQuery = useQuery({
    queryKey: ['vendedores-search', debouncedSellerQuery],
    queryFn: () => api.getVendedores(debouncedSellerQuery || undefined),
    enabled: isOnline && (sellerPickerOpen || !cart.vendedor) && debouncedSellerQuery.length > 0,
    staleTime: 60_000,
  });

  const isPrivileged = user.role === 'Admin' || user.role === 'Gerente';
  const sellerSource =
    isOnline && debouncedSellerQuery.length > 0 && sellerSearchQuery.data
      ? sellerSearchQuery.data
      : vendedores;
  const filteredVendedores = sellerSource.filter((v) => {
    const q = sellerQuery.trim().toLowerCase();
    if (!q) return true;
    return (
      String(v.idVen).includes(q) ||
      v.nome.toLowerCase().includes(q) ||
      (v.fantasia ?? '').toLowerCase().includes(q)
    );
  });
  const sellerBlockingReason =
    !cart.vendedor || cart.vendedor.idVen <= 0
      ? isPrivileged
        ? 'Selecione um vendedor ativo do Nereus antes de finalizar o pedido.'
        : 'Usuário sem vendedor ativo vinculado no Nereus. Solicite a regularização ao administrador.'
      : null;

  const subtotal = Number(
    cart.itens.reduce((acc, i) => acc + i.precoUnitario * i.quantidade, 0).toFixed(2)
  );
  const descontoTotal = Number(
    cart.itens
      .reduce((acc, i) => acc + i.precoUnitario * i.quantidade * (i.descontoPct / 100), 0)
      .toFixed(2)
  );
  const total = Math.max(0, Number((subtotal - descontoTotal).toFixed(2)));
  const hasExcessDiscount = cart.itens.some((i) => i.descontoPct > i.descontoMaximoPermitidoPct);

  const cartPagamentos: OrderPaymentInput[] = cart.pagamentos ?? [];
  const totalPagamentos = Number(
    cartPagamentos.reduce((acc, p) => acc + (Number(p.valor) || 0), 0).toFixed(2)
  );
  const saldoRestante = Math.max(0, Number((total - totalPagamentos).toFixed(2)));
  const troco = Math.max(0, Number((totalPagamentos - total).toFixed(2)));

  const isCashPayment = (idPgto: number) => {
    const f = pagamentos.find((p) => p.idPgto === idPgto);
    if (!f) return false;
    const t = (f.tipo || '').toUpperCase();
    return t === 'AVISTA' || t === 'DINHEIRO' || f.descricao.toUpperCase().includes('DINHEIRO');
  };
  const hasCashInPayments = cartPagamentos.some((p) => isCashPayment(p.idPgto));

  const selectedNewForma = pagamentos.find((p) => p.idPgto === Number(newPgtoId));
  const maxParcelasNew = selectedNewForma ? Math.max(1, selectedNewForma.parcelaQtdeMax) : 1;

  const activeNativeTipo: 'DAV' | 'PRE' | 'DAV-OS' | 'ORC' | null =
    cart.tipo === 'DAV'
      ? 'DAV'
      : cart.tipo === 'PRE'
        ? 'PRE'
        : cart.tipo === 'DAV-OS'
          ? 'DAV-OS'
          : cart.tipo === 'ORC'
            ? 'ORC'
            : null;
  const isOrcamento = activeNativeTipo === 'ORC';
  const modalityBlockingReason =
    activeNativeTipo === null
      ? `Modalidade "${cart.tipo || 'vazia'}" inválida. Selecione DAV, PRE, OS ou ORC.`
      : null;

  // Validação obrigatória de fechamento para VENDA (DAV/PRE/DAV-OS); ORÇAMENTO (ORC) separado
  const paymentBlockingReason = (() => {
    if (isOrcamento) return null;
    if (cartPagamentos.length === 0) {
      return 'Selecione e adicione ao menos uma forma de pagamento autorizada para o PDV.';
    }
    for (const pg of cartPagamentos) {
      const forma = pagamentos.find((f) => f.idPgto === pg.idPgto);
      if (!forma) return `Forma de pagamento #${pg.idPgto} não autorizada para este PDV.`;
      if (pg.valor <= 0) return `Informe um valor maior que zero para ${forma.descricao}.`;
      const maxP = Math.max(1, forma.parcelaQtdeMax);
      if (pg.parcelas < 1 || pg.parcelas > maxP) {
        return `Parcelamento (${pg.parcelas}x) excede o limite de ${maxP}x para ${forma.descricao}.`;
      }
      if (forma.valorMinParcela > 0 && pg.parcelas > 1 && pg.valor / pg.parcelas < forma.valorMinParcela) {
        return `Valor mínimo por parcela em ${forma.descricao} é ${formatBRL(forma.valorMinParcela)}.`;
      }
    }
    if (saldoRestante > 0) {
      return `Falta informar ${formatBRL(saldoRestante)} em pagamentos para fechar o pedido.`;
    }
    if (troco > 0 && !hasCashInPayments) {
      return 'Total dos pagamentos excede o pedido. Troco é permitido somente para pagamento em dinheiro.';
    }
    return null;
  })();

  const handleAddPayment = () => {
    if (!selectedNewForma) return;
    const parsedValor = Number(newPgtoValor.replace(',', '.'));
    const valor = Number.isFinite(parsedValor) && parsedValor > 0 ? Number(parsedValor.toFixed(2)) : saldoRestante;
    if (valor <= 0) return;

    const parcelas = Math.max(1, Math.min(maxParcelasNew, newPgtoParcelas || 1));
    const nextList: OrderPaymentInput[] = [
      ...cartPagamentos,
      {
        idPgto: selectedNewForma.idPgto,
        descricao: selectedNewForma.descricao,
        valor,
        parcelas,
      },
    ];
    onUpdateCart((prev) => ({
      ...prev,
      idPgto: nextList[0].idPgto,
      pgtoDescricao: nextList.map((p) => p.descricao || `#${p.idPgto}`).join(' + '),
      parcelas: nextList[0].parcelas,
      pagamentos: nextList,
    }));
    setNewPgtoId('');
    setNewPgtoValor('');
    setNewPgtoParcelas(1);
  };

  const handleRemovePayment = (idx: number) => {
    const nextList = cartPagamentos.filter((_, i) => i !== idx);
    onUpdateCart((prev) => ({
      ...prev,
      idPgto: nextList[0]?.idPgto ?? null,
      pgtoDescricao: nextList.map((p) => p.descricao || `#${p.idPgto}`).join(' + '),
      parcelas: nextList[0]?.parcelas ?? 1,
      pagamentos: nextList,
    }));
  };

  const handleRevalidate = async () => {
    if (!cart.cliente || cart.itens.length === 0) return;
    setRevalidating(true);
    try {
      const res = await api.revalidarPedido({
        operationUuid: cart.operationUuid,
        idVen: cart.vendedor?.idVen ?? null,
        idCli: cart.cliente.idCli,
        clienteNome: cart.cliente.razao,
        tipo: activeNativeTipo ?? cart.tipo,
        idPgto: cart.idPgto,
        pgtoDescricao: cart.pgtoDescricao,
        parcelas: cart.parcelas,
        observacoes: cart.observacoes,
        salvarComoRascunho: false,
        gerenteAprovador: cart.gerenteAprovador,
        motivoLiberacaoDesconto: cart.motivoLiberacaoDesconto,
        itens: cart.itens,
        pagamentos: cartPagamentos,
      });
      setRevalidation(res);
    } catch {
      setRevalidation(null);
    } finally {
      setRevalidating(false);
    }
  };

  const handleManagerApprove = async (e: React.FormEvent) => {
    e.preventDefault();
    setMgrError(null);
    const maxRequestedPct = Math.max(0, ...cart.itens.map((i) => i.descontoPct));
    try {
      const res = await api.liberarDesconto(
        mgrUser,
        mgrPass,
        mgrReason || 'Liberação comercial',
        cart.operationUuid,
        Math.max(1, maxRequestedPct)
      );
      if (res.approved) {
        onUpdateCart((prev) => ({
          ...prev,
          gerenteAprovador: `${res.approvedBy} (#${res.approvalId})`,
          motivoLiberacaoDesconto: mgrReason || 'Liberação comercial',
        }));
        setShowManagerModal(false);
        setMgrPass('');
      }
    } catch (err) {
      setMgrError(err instanceof Error ? err.message : 'Falha na aprovação gerencial.');
    }
  };

  const whatsappUrl = buildWhatsAppMessage({
    tipo: isOrcamento ? 'ORCAMENTO' : 'PEDIDO',
    clienteNome: cart.cliente?.razao || 'Cliente não selecionado',
    vendedorNome: cart.vendedor ? `#${cart.vendedor.idVen} ${cart.vendedor.nome}` : user.nome,
    pgtoDescricao: cart.pgtoDescricao,
    parcelas: cart.parcelas,
    observacoes: cart.observacoes,
    itens: cart.itens,
    subtotal,
    descontoTotal,
    total,
  });

  const handlePrintQuote = () => {
    const win = window.open('', '_blank', 'width=860,height=720');
    if (!win) return;
    const logoUrl = `${window.location.origin}/branding/logo-256.png`;
    const rowsHtml = cart.itens
      .map((item) => {
        const lineTotal = item.precoUnitario * item.quantidade * (1 - item.descontoPct / 100);
        return `<tr>
          <td>${item.idProd}</td>
          <td>${item.descricao}</td>
          <td style="text-align:center">${item.quantidade} ${item.unidade}</td>
          <td style="text-align:right">${formatBRL(item.precoUnitario)}</td>
          <td style="text-align:right">${item.descontoPct.toFixed(1)}%</td>
          <td style="text-align:right"><strong>${formatBRL(lineTotal)}</strong></td>
        </tr>`;
      })
      .join('');

    win.document.write(`<!doctype html><html lang="pt-BR"><head><meta charset="utf-8" />
      <title>WDTECH Força de Vendas — ${isOrcamento ? 'Orçamento' : activeNativeTipo}</title>
      <style>
        body { font-family: Inter, Segoe UI, Arial, sans-serif; color: #030817; margin: 28px; }
        .hdr { display:flex; align-items:center; justify-content:space-between; background:#030817; color:#E8EDF5; padding:18px 22px; border-radius:14px; border-bottom:3px solid #00C8FF; }
        .brand { display:flex; align-items:center; gap:14px; }
        .brand img { width:64px; height:64px; border-radius:50%; object-fit:contain; background:#030817; }
        .badge { display:inline-block; font-size:11px; letter-spacing:2px; text-transform:uppercase; color:#00C8FF; font-weight:700; }
        .meta { display:grid; grid-template-columns:1fr 1fr; gap:12px; margin:18px 0; padding:14px; background:#f2f5fb; border-radius:10px; font-size:13px; }
        table { width:100%; border-collapse:collapse; margin-top:12px; font-size:12px; }
        th { background:#030817; color:#E8EDF5; padding:9px 8px; text-align:left; }
        td { padding:8px; border-bottom:1px solid #d9e2f2; }
        .totals { margin-top:18px; margin-left:auto; width:280px; font-size:13px; }
        .totals div { display:flex; justify-content:space-between; padding:4px 0; }
        .totals .grand { font-size:16px; font-weight:800; color:#005BFF; border-top:2px solid #030817; padding-top:8px; margin-top:6px; }
        .foot { margin-top:28px; text-align:center; font-size:11px; color:#5a6a85; border-top:1px solid #d9e2f2; padding-top:10px; }
      </style></head><body>
      <div class="hdr">
        <div class="brand">
          <img src="${logoUrl}" alt="WDTECH" />
          <div>
            <div class="badge">Força de Vendas</div>
            <div style="font-size:18px;font-weight:800;">WDTECH Força de Vendas</div>
            <div style="font-size:11px;opacity:.8;">A tecnologia em suas mãos.</div>
          </div>
        </div>
        <div style="text-align:right;font-size:12px;">
          <div style="font-size:15px;font-weight:800;color:#00C8FF;">${isOrcamento ? 'ORÇAMENTO COMERCIAL' : `RESUMO DO PEDIDO (${activeNativeTipo})`}</div>
          <div>Emissão: ${new Date().toLocaleString('pt-BR')}</div>
        </div>
      </div>
      <div class="meta">
        <div><strong>Cliente:</strong> ${cart.cliente?.razao ?? 'Não selecionado'}<br/><strong>Vendedor:</strong> ${cart.vendedor ? `#${cart.vendedor.idVen} ${cart.vendedor.nome}` : user.nome}</div>
        <div><strong>Pagamento:</strong> ${cart.pgtoDescricao || 'A definir'} (${cart.parcelas}x)<br/><strong>Observações:</strong> ${cart.observacoes || '—'}</div>
      </div>
      <table>
        <thead><tr><th>Cód.</th><th>Produto</th><th style="text-align:center">Qtd</th><th style="text-align:right">Unitário</th><th style="text-align:right">Desc.</th><th style="text-align:right">Total</th></tr></thead>
        <tbody>${rowsHtml}</tbody>
      </table>
      <div class="totals">
        <div><span>Subtotal</span><span>${formatBRL(subtotal)}</span></div>
        <div><span>Descontos</span><span>-${formatBRL(descontoTotal)}</span></div>
        <div class="grand"><span>Total</span><span>${formatBRL(total)}</span></div>
      </div>
      <div class="foot">WDTECH Força de Vendas — A tecnologia em suas mãos. • Documento gerado pelo aplicativo oficial.</div>
      <script>window.onload = function(){ window.print(); };</script>
      </body></html>`);
    win.document.close();
  };

  return (
    <Card className={saleFlow ? "flex flex-col overflow-hidden" : "flex h-full flex-col overflow-hidden"}>
      {/* Header */}
      <div className="flex items-center justify-between border-b border-[var(--border-subtle)] bg-gradient-to-r from-[#030817] via-[#0B1B3D] to-[#12163D] px-4 py-3 text-[#E8EDF5]">
        <div className="flex items-center gap-2">
          <ShoppingCart className="h-4 w-4 text-sky-400" />
          <div>
            <h2 className="text-sm font-bold leading-tight">{saleFlow ? 'Novo pedido' : 'Carrinho Persistente'}</h2>
            <p className="text-[11px] text-sky-200/80">
              {cart.vendedor ? (saleFlow ? cart.vendedor.nome : `Ven #${cart.vendedor.idVen} ${cart.vendedor.nome}`) : 'Vendedor pendente'} •{' '}
              {cart.itens.length} {cart.itens.length === 1 ? 'item' : 'itens'}
            </p>
          </div>
        </div>
        <div className="flex rounded-lg bg-white/10 p-0.5 text-[11px]">
          {(
            [
              { code: 'DAV', label: 'DAV' },
              { code: 'PRE', label: 'PRE' },
              { code: 'DAV-OS', label: 'OS' },
              { code: 'ORC', label: 'ORC' },
            ] as const
          ).map((opt) => (
            <button
              key={opt.code}
              type="button"
              onClick={() => onUpdateCart((prev) => ({ ...prev, tipo: opt.code }))}
              className={`rounded-md px-2 py-1 font-semibold transition-all cursor-pointer ${
                activeNativeTipo === opt.code ? 'bg-sky-500 text-white shadow' : 'text-sky-100/80 hover:text-white'
              }`}
            >
              {opt.label}
            </button>
          ))}
        </div>
      </div>

      {/* Vendedor do Pedido (public.fn_pes ativo) */}
      {(!saleFlow || !cart.vendedor) && <div className="border-b border-[var(--border-subtle)] p-3 pb-2.5">
        {cart.vendedor ? (
          <div className="flex items-center justify-between gap-2 rounded-xl bg-[var(--bg-elevated)]/70 p-2.5">
            <div className="min-w-0">
              <div className="flex items-center gap-1.5">
                <BadgeCheck className="h-3.5 w-3.5 shrink-0 text-emerald-400" />
                <p className="truncate text-xs font-bold">
                  #{cart.vendedor.idVen} — {cart.vendedor.nome}
                </p>
              </div>
              <p className="mt-0.5 text-[10px] text-[var(--text-muted)]">
                Vendedor ativo no Nereus (ID_VEN)
              </p>
            </div>
            {(isPrivileged || vendedores.length > 1) && (
              <Button variant="ghost" size="sm" onClick={() => setSellerPickerOpen((o) => !o)}>
                {sellerPickerOpen ? 'Fechar' : 'Trocar'}
              </Button>
            )}
          </div>
        ) : (
          <div className="rounded-xl border border-amber-500/40 bg-amber-500/10 p-2.5">
            <div className="flex items-center justify-between gap-2">
              <div className="flex items-center gap-1.5 text-xs font-semibold text-amber-300">
                <AlertTriangle className="h-3.5 w-3.5 shrink-0" />
                <span>Selecionar Vendedor Ativo</span>
              </div>
              {vendedores.length > 0 && (
                <Button size="sm" variant="secondary" onClick={() => setSellerPickerOpen((o) => !o)}>
                  {sellerPickerOpen ? 'Ocultar' : 'Selecionar'}
                </Button>
              )}
            </div>
            {vendedores.length === 0 && (
              <p className="mt-1 text-[11px] text-amber-200/80">
                Nenhum vendedor ativo vinculado a este usuário. Regularize o vínculo com o administrador.
              </p>
            )}
          </div>
        )}

        {(sellerPickerOpen || (!cart.vendedor && vendedores.length > 0)) && vendedores.length > 0 && (
          <div className="mt-2 space-y-1.5 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] p-2">
            <div className="relative">
              <Search className="pointer-events-none absolute left-2.5 top-1/2 h-3.5 w-3.5 -translate-y-1/2 text-[var(--text-muted)]" />
              <Input
                placeholder="Pesquisar vendedor por nome ou código..."
                value={sellerQuery}
                onChange={(e) => setSellerQuery(e.target.value)}
                className="h-8 pl-8 text-xs"
              />
            </div>
            <div className="max-h-36 divide-y divide-[var(--border-subtle)]/60 overflow-y-auto">
              {filteredVendedores.length === 0 ? (
                <p className="py-2 text-center text-[11px] text-[var(--text-muted)]">
                  Nenhum vendedor encontrado.
                </p>
              ) : (
                filteredVendedores.map((v) => {
                  const displayName = v.fantasia?.trim() || v.nome;
                  const selected = cart.vendedor?.idVen === v.idVen;
                  return (
                    <button
                      key={v.idVen}
                      type="button"
                      onClick={() => {
                        onUpdateCart((prev) => ({
                          ...prev,
                          vendedor: { idVen: v.idVen, nome: displayName },
                        }));
                        setSellerPickerOpen(false);
                        setSellerQuery('');
                      }}
                      className={`flex w-full items-center justify-between px-2 py-1.5 text-left text-xs transition-colors cursor-pointer ${
                        selected
                          ? 'bg-sky-500/15 font-bold text-sky-400'
                          : 'hover:bg-[var(--bg-elevated)]'
                      }`}
                    >
                      <span className="truncate">
                        <span className="font-mono text-[11px] text-[var(--text-muted)] mr-1.5">
                          #{v.idVen}
                        </span>
                        {displayName}
                      </span>
                      {selected && <CheckCircle2 className="h-3.5 w-3.5 shrink-0 text-sky-400" />}
                    </button>
                  );
                })
              )}
            </div>
          </div>
        )}
      </div>}

      {/* Cliente selecionado */}
      <div className="border-b border-[var(--border-subtle)] p-3">
        {cart.cliente ? (
          <div className="flex items-start justify-between gap-2 rounded-xl bg-[var(--bg-elevated)]/70 p-2.5">
            <div className="min-w-0">
              <div className="flex items-center gap-1.5">
                <UserCheck className="h-3.5 w-3.5 shrink-0 text-sky-400" />
                <p className="truncate text-xs font-bold">{cart.cliente.razao}</p>
              </div>
              <p className="mt-0.5 text-[11px] text-[var(--text-muted)]">
                {saleFlow ? [cart.cliente.cnpj || cart.cliente.cpf, cart.cliente.cidade].filter(Boolean).join(' • ') : `Cód. #${cart.cliente.idCli} • Limite: ${formatBRL(cart.cliente.limiteCreditoConvenio)}`}
              </p>
              {saleFlow && cart.cliente.endereco && <p className="mt-1 text-xs text-[var(--text-muted)]">{[cart.cliente.endereco, cart.cliente.bairro, cart.cliente.cep].filter(Boolean).join(' • ')}</p>}
              {cart.cliente.bloqueado && (
                <Badge tone="rose" className="mt-1">
                  Cliente com bloqueio comercial
                </Badge>
              )}
            </div>
            <Button variant="ghost" size="sm" onClick={onSelectClientClick}>
              Trocar
            </Button>
          </div>
        ) : (
          <Button variant="outline" className="w-full justify-between" onClick={onSelectClientClick}>
            <span>Selecionar Cliente</span>
            <UserCheck className="h-4 w-4 text-sky-400" />
          </Button>
        )}
      </div>

      {saleFlow && productPicker}
      {/* Lista de itens */}
      <div className={saleFlow ? 'space-y-2.5 p-3' : 'flex-1 space-y-2.5 overflow-y-auto p-3 max-h-[340px] lg:max-h-none'}>
        {cart.itens.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-10 text-center text-[var(--text-muted)]">
            <ShoppingCart className="mb-2 h-8 w-8 opacity-30" />
            <p className="text-sm font-medium">Nenhum produto adicionado</p>
            <p className="text-xs opacity-75">Adicione produtos do catálogo ou leia um código de barras.</p>
          </div>
        ) : (
          cart.itens.map((item) => {
            const itemTotal = item.precoUnitario * item.quantidade * (1 - item.descontoPct / 100);
            const excedeDesc = item.descontoPct > item.descontoMaximoPermitidoPct;
            return (
              <div
                key={item.idProd}
                className="rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-2.5"
              >
                <div className="flex items-start justify-between gap-2">
                  <div className="min-w-0">
                    <p className="line-clamp-2 text-xs font-semibold leading-snug">{item.descricao}</p>
                    <div className="mt-1 flex flex-wrap items-center gap-1.5 text-[11px] text-[var(--text-muted)]">
                      <span>{formatBRL(item.precoUnitario)} / {item.unidade}</span>
                      {item.usaAtacado && <Badge tone="blue">Atacado</Badge>}
                      {excedeDesc && <Badge tone="amber">Acima do desc. máx ({item.descontoMaximoPermitidoPct}%)</Badge>}
                    </div>
                  </div>
                  <button
                    type="button"
                    onClick={() =>
                      onUpdateCart((prev) => ({
                        ...prev,
                        itens: prev.itens.filter((x) => x.idProd !== item.idProd),
                      }))
                    }
                    className="rounded-lg p-1 text-rose-400 hover:bg-rose-500/10 cursor-pointer"
                    aria-label="Remover item"
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                  </button>
                </div>

                <div className="mt-2 flex items-center justify-between gap-2">
                  <div className="flex items-center gap-1 rounded-lg border border-[var(--border-subtle)] bg-[var(--bg-surface)] p-0.5">
                    <button
                      type="button"
                      onClick={() =>
                        onUpdateCart((prev) => ({
                          ...prev,
                          itens: prev.itens
                            .map((x) =>
                              x.idProd === item.idProd ? { ...x, quantidade: Math.max(0, x.quantidade - 1) } : x
                            )
                            .filter((x) => x.quantidade > 0),
                        }))
                      }
                      className="rounded p-1 hover:bg-[var(--bg-elevated)] cursor-pointer"
                    >
                      <Minus className="h-3 w-3" />
                    </button>
                    <span className="w-8 text-center text-xs font-bold">{item.quantidade}</span>
                    <button
                      type="button"
                      onClick={() =>
                        onUpdateCart((prev) => ({
                          ...prev,
                          itens: prev.itens.map((x) =>
                            x.idProd === item.idProd ? { ...x, quantidade: x.quantidade + 1 } : x
                          ),
                        }))
                      }
                      className="rounded p-1 hover:bg-[var(--bg-elevated)] cursor-pointer"
                    >
                      <Plus className="h-3 w-3" />
                    </button>
                  </div>

                  <div className="flex items-center gap-1.5">
                    <span className="text-[11px] text-[var(--text-muted)]">Desc %</span>
                    <input
                      type="number"
                      min={0}
                      max={99}
                      step={0.5}
                      value={item.descontoPct}
                      onChange={(e) => {
                        const val = Math.max(0, Math.min(99, Number(e.target.value) || 0));
                        onUpdateCart((prev) => ({
                          ...prev,
                          itens: prev.itens.map((x) =>
                            x.idProd === item.idProd ? { ...x, descontoPct: val } : x
                          ),
                        }));
                      }}
                      className="h-7 w-14 rounded-lg border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-1.5 text-right text-xs font-semibold"
                    />
                  </div>

                  <p className="text-xs font-bold text-sky-400">{formatBRL(itemTotal)}</p>
                </div>
              </div>
            );
          })
        )}
      </div>

      {/* Condições comerciais e fechamento multipagamento */}
      <div className="space-y-2.5 border-t border-[var(--border-subtle)] bg-[var(--bg-elevated)]/30 p-3">
        <div className="space-y-2 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)]/70 p-2.5">
          <div className="flex items-center justify-between">
            <label className="text-[11px] font-bold text-[var(--text-primary)]">
              Formas de Pagamento {!isOrcamento ? '(Obrigatório)' : '(Opcional p/ Orçamento)'}
            </label>
            <span className="text-[10px] text-[var(--text-muted)]">
              {pagamentos.length} autorizada(s) no PDV
            </span>
          </div>

          {/* Lista de pagamentos já adicionados */}
          {cartPagamentos.length > 0 && (
            <div className="space-y-1">
              {cartPagamentos.map((pg, idx) => (
                <div
                  key={`${pg.idPgto}-${idx}`}
                  className="flex items-center justify-between rounded-lg border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/50 px-2.5 py-1.5 text-xs"
                >
                  <div>
                    <span className="font-semibold">{pg.descricao || `#${pg.idPgto}`}</span>
                    <span className="ml-1.5 text-[11px] text-[var(--text-muted)]">({pg.parcelas}x)</span>
                  </div>
                  <div className="flex items-center gap-2">
                    <span className="font-bold text-emerald-400">{formatBRL(pg.valor)}</span>
                    <button
                      type="button"
                      onClick={() => handleRemovePayment(idx)}
                      className="text-rose-400 hover:text-rose-300 cursor-pointer"
                      title="Remover pagamento"
                    >
                      <Trash2 className="h-3.5 w-3.5" />
                    </button>
                  </div>
                </div>
              ))}
            </div>
          )}

          {/* Adicionar pagamento */}
          <div className="grid grid-cols-12 gap-1.5">
            <select
              value={newPgtoId}
              onChange={(e) => {
                const id = Number(e.target.value) || '';
                setNewPgtoId(id);
                const found = pagamentos.find((p) => p.idPgto === Number(id));
                setNewPgtoParcelas(found ? Math.max(1, found.parcelaQtdeDefault) : 1);
                if (saldoRestante > 0) setNewPgtoValor(saldoRestante.toFixed(2));
              }}
              className="col-span-5 h-8 rounded-lg border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2 text-xs text-[var(--text-primary)]"
            >
              <option value="">Selecione a forma...</option>
              {pagamentos.map((p) => (
                <option key={p.idPgto} value={p.idPgto}>
                  {p.descricao}
                </option>
              ))}
            </select>
            <input
              type="number"
              step="0.01"
              min="0.01"
              placeholder={saldoRestante > 0 ? saldoRestante.toFixed(2) : '0,00'}
              value={newPgtoValor}
              onChange={(e) => setNewPgtoValor(e.target.value)}
              className="col-span-3 h-8 rounded-lg border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2 text-right text-xs font-semibold"
            />
            <input
              type="number"
              min={1}
              max={maxParcelasNew}
              value={newPgtoParcelas}
              onChange={(e) =>
                setNewPgtoParcelas(Math.max(1, Math.min(maxParcelasNew, Number(e.target.value) || 1)))
              }
              title="Parcelas"
              className="col-span-2 h-8 rounded-lg border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-1.5 text-center text-xs font-semibold"
            />
            <Button
              type="button"
              size="sm"
              variant="secondary"
              disabled={!selectedNewForma || total <= 0}
              onClick={handleAddPayment}
              className="col-span-2 h-8 px-1"
            >
              <Plus className="h-3.5 w-3.5" />
            </Button>
          </div>
        </div>

        <Input
          placeholder="Observações do pedido / entrega..."
          value={cart.observacoes}
          onChange={(e) => onUpdateCart((prev) => ({ ...prev, observacoes: e.target.value }))}
          className="h-9 text-xs"
        />

        {hasExcessDiscount && !cart.gerenteAprovador && (
          <div className="flex items-center justify-between gap-2 rounded-xl border border-amber-500/30 bg-amber-500/10 p-2 text-xs text-amber-300">
            <span className="flex items-center gap-1.5">
              <Lock className="h-3.5 w-3.5 shrink-0" />
              Desconto excede o limite.
            </span>
            <Button size="sm" variant="secondary" onClick={() => setShowManagerModal(true)}>
              Liberar
            </Button>
          </div>
        )}

        {cart.gerenteAprovador && (
          <div className="flex items-center gap-1.5 rounded-xl border border-emerald-500/30 bg-emerald-500/10 px-2.5 py-1.5 text-xs text-emerald-300">
            <CheckCircle2 className="h-3.5 w-3.5" />
            Desconto liberado por {cart.gerenteAprovador}
          </div>
        )}

        {revalidation && revalidation.issues.length > 0 && (
          <div className="max-h-32 space-y-1.5 overflow-y-auto rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] p-2 text-[11px]">
            {revalidation.issues.map((iss, idx) => (
              <div
                key={idx}
                className={`flex flex-wrap items-center justify-between gap-1.5 ${
                  iss.severity === 'ERROR' ? 'text-rose-400' : 'text-amber-400'
                }`}
              >
                <span className="flex items-start gap-1.5">
                  <AlertTriangle className="mt-0.5 h-3 w-3 shrink-0" />
                  <span>{iss.message}</span>
                </span>
                {iss.code === 'CLIENT_NOT_CLASSIFIED_CLI' && cart.cliente && (
                  <Button
                    type="button"
                    size="sm"
                    variant="secondary"
                    onClick={() => setEditingClientId(cart.cliente!.idCli)}
                  >
                    <UserRoundPen className="h-3 w-3" />
                    Editar Cliente
                  </Button>
                )}
              </div>
            ))}
          </div>
        )}

        <div className="space-y-1 pt-1 text-xs">
          <div className="flex justify-between text-[var(--text-muted)]">
            <span>Subtotal</span>
            <span>{formatBRL(subtotal)}</span>
          </div>
          {descontoTotal > 0 && (
            <div className="flex justify-between text-emerald-400">
              <span>Descontos</span>
              <span>-{formatBRL(descontoTotal)}</span>
            </div>
          )}
          <div className="flex justify-between border-t border-[var(--border-subtle)] pt-1.5 text-base font-extrabold">
            <span>Total do Pedido</span>
            <span className="text-sky-400">{formatBRL(total)}</span>
          </div>
          {!isOrcamento && (
            <div className="space-y-0.5 pt-1 text-[11px]">
              <div className="flex justify-between text-[var(--text-muted)]">
                <span>Total dos Pagamentos</span>
                <span className="font-semibold text-emerald-400">{formatBRL(totalPagamentos)}</span>
              </div>
              {saldoRestante > 0 && (
                <div className="flex justify-between text-amber-400 font-semibold">
                  <span>Saldo Restante</span>
                  <span>{formatBRL(saldoRestante)}</span>
                </div>
              )}
              {troco > 0 && (
                <div className="flex justify-between text-sky-300 font-semibold">
                  <span>Troco</span>
                  <span>{formatBRL(troco)}</span>
                </div>
              )}
            </div>
          )}
        </div>

        {modalityBlockingReason && (
          <div className="flex items-start gap-1.5 rounded-xl border border-rose-500/35 bg-rose-500/10 px-2.5 py-2 text-[11px] text-rose-300">
            <AlertTriangle className="mt-0.5 h-3.5 w-3.5 shrink-0" />
            <span>{modalityBlockingReason}</span>
          </div>
        )}

        {sellerBlockingReason && (
          <div className="flex items-start gap-1.5 rounded-xl border border-rose-500/35 bg-rose-500/10 px-2.5 py-2 text-[11px] text-rose-300">
            <AlertTriangle className="mt-0.5 h-3.5 w-3.5 shrink-0" />
            <span>{sellerBlockingReason}</span>
          </div>
        )}

        {paymentBlockingReason && cart.itens.length > 0 && (
          <div className="flex items-start gap-1.5 rounded-xl border border-amber-500/35 bg-amber-500/10 px-2.5 py-2 text-[11px] text-amber-300">
            <AlertTriangle className="mt-0.5 h-3.5 w-3.5 shrink-0" />
            <span>{paymentBlockingReason}</span>
          </div>
        )}

        {!saleFlow && <div className="grid grid-cols-3 gap-2">
          <Button
            variant="secondary"
            size="sm"
            onClick={handleRevalidate}
            disabled={!isOnline || revalidating || !cart.cliente || cart.itens.length === 0}
          >
            <RefreshCw className={`h-3.5 w-3.5 ${revalidating ? 'animate-spin' : ''}`} />
            Revalidar
          </Button>
          <Button
            variant="secondary"
            size="sm"
            onClick={handlePrintQuote}
            disabled={cart.itens.length === 0}
          >
            <Printer className="h-3.5 w-3.5 text-[#00C8FF]" />
            PDF / Imp.
          </Button>
          <a
            href={whatsappUrl}
            target="_blank"
            rel="noreferrer"
            className="inline-flex h-8 items-center justify-center gap-1.5 rounded-xl bg-emerald-600 px-3 text-xs font-semibold text-white hover:bg-emerald-500 transition-colors"
          >
            <MessageCircle className="h-3.5 w-3.5" />
            WhatsApp
          </a>
        </div>}

        <div className="grid grid-cols-2 gap-2">
          <Button
            variant="outline"
            onClick={() => onSubmitOrder(true)}
            disabled={submitting || !cart.cliente || cart.itens.length === 0}
          >
            <Save className="h-4 w-4" />
            Rascunho
          </Button>
          <Button
            onClick={() => onSubmitOrder(false)}
            disabled={
              submitting ||
              !cart.cliente ||
              cart.itens.length === 0 ||
              Boolean(modalityBlockingReason) ||
              Boolean(sellerBlockingReason) ||
              Boolean(paymentBlockingReason) ||
              (hasExcessDiscount && !cart.gerenteAprovador)
            }
          >
            {isOrcamento ? <FileText className="h-4 w-4" /> : <Send className="h-4 w-4" />}
            {submitting
              ? 'Enviando...'
              : isOrcamento
                ? 'Enviar Orçamento'
                : activeNativeTipo === 'DAV-OS'
                  ? 'Enviar OS'
                  : saleFlow ? 'Finalizar e enviar' : 'Enviar Pedido'}
          </Button>
        </div>
      </div>

      {/* Modal de Liberação Gerencial */}
      {showManagerModal && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/70 p-4 backdrop-blur-sm">
          <form
            onSubmit={handleManagerApprove}
            className="w-full max-w-sm space-y-3 rounded-2xl border border-sky-500/30 bg-[var(--bg-surface)] p-5 shadow-2xl"
          >
            <h3 className="flex items-center gap-2 text-base font-bold">
              <Lock className="h-4 w-4 text-sky-400" />
              Liberação Gerencial de Desconto
            </h3>
            <p className="text-xs text-[var(--text-muted)]">
              Informe credenciais de Gerente ou Admin para autorizar o desconto acima do teto do produto.
            </p>
            <Input
              placeholder="Usuário gerencial"
              value={mgrUser}
              onChange={(e) => setMgrUser(e.target.value)}
              required
            />
            <Input
              type="password"
              placeholder="Senha gerencial"
              value={mgrPass}
              onChange={(e) => setMgrPass(e.target.value)}
              required
            />
            <Input
              placeholder="Motivo da liberação"
              value={mgrReason}
              onChange={(e) => setMgrReason(e.target.value)}
              required
            />
            {mgrError && <p className="text-xs text-rose-400">{mgrError}</p>}
            <div className="flex justify-end gap-2 pt-2">
              <Button type="button" variant="ghost" onClick={() => setShowManagerModal(false)}>
                Cancelar
              </Button>
              <Button type="submit">Autorizar</Button>
            </div>
          </form>
        </div>
      )}
      {/* Modal Edição Rápida de Cliente / Classificação CLI preservando carrinho e UUID */}
      {editingClientId !== null && (
        <ClienteEditorModal
          idPes={editingClientId}
          onClose={() => setEditingClientId(null)}
          onSaved={(cliAtualizado) => {
            onUpdateCart((prev) => ({
              ...prev,
              cliente: prev.cliente
                ? { ...prev.cliente, razao: cliAtualizado.razao, fantasia: cliAtualizado.fantasia }
                : prev.cliente,
            }));
            setTimeout(() => {
              handleRevalidate().catch(() => {});
            }, 150);
          }}
        />
      )}
    </Card>
  );
}
