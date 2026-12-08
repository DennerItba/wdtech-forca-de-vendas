import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  ChevronDown,
  ClipboardList,
  Download,
  Home,
  Info,
  LogOut,
  Moon,
  Package,
  PlusCircle,
  Shield,
  Sun,
  Users,
  Wifi,
  WifiOff,
} from 'lucide-react';
import { BrandLogo, BrandSplashScreen } from '@/components/BrandLogo';
import { CartPanel } from '@/components/CartPanel';
import { Badge, Button } from '@/components/ui/primitives';
import { api, checkServerConnection, clearSession, getStoredToken, getStoredUser } from '@/lib/api';
import {
  cacheCatalogSnapshot,
  loadCartFromIdb,
  loadCatalogSnapshot,
  saveCartToIdb,
  saveOfflineOrder,
  setOfflineUserScope,
} from '@/lib/indexedDb';
import { generateUuid } from '@/lib/utils';
import { AccountSettingsPage } from '@/pages/AccountSettingsPage';
import { AdminAreaPage } from '@/pages/AdminAreaPage';
import { ClientesPage } from '@/pages/ClientesPage';
import { DashboardPage } from '@/pages/DashboardPage';
import { FinanceiroPage } from '@/pages/FinanceiroPage';
import { LoginPage } from '@/pages/LoginPage';
import { MetasPage } from '@/pages/MetasPage';
import { MeusPedidosPage } from '@/pages/MeusPedidosPage';
import { ProdutosPage } from '@/pages/ProdutosPage';
import { SincronizacaoPage } from '@/pages/SincronizacaoPage';
import { SobrePage } from '@/pages/SobrePage';
import { VisitasPage } from '@/pages/VisitasPage';
import type { CartState, Cliente, ErpPedidoDetalhe, FormaPagamento, LocalOrder, NativeOrderType, Produto, UserProfile, VendedorOption } from '@/types/api';

type TabKey =
  | 'inicio'
  | 'novo-pedido'
  | 'carteira'
  | 'catalogo'
  | 'meus-pedidos'
  | 'financeiro'
  | 'visitas'
  | 'metas'
  | 'sincronizacao'
  | 'carrinho'
  | 'admin-area'
  | 'sobre'
  | 'conta';

function resolveStrictOrderType(tipo?: string | null): NativeOrderType | null {
  const t = (tipo || '').trim().toUpperCase();
  if (t === 'DAV') return 'DAV';
  if (t === 'PRE') return 'PRE';
  if (t === 'DAV-OS' || t === 'OS') return 'DAV-OS';
  if (t === 'ORC' || t === 'ORCAMENTO') return 'ORC';
  return null;
}

function createEmptyCart(vendedor: CartState['vendedor'] = null): CartState {
  return {
    operationUuid: generateUuid(),
    vendedor,
    idOpe: null,
    cliente: null,
    tipo: 'DAV',
    idPgto: null,
    pgtoDescricao: '',
    parcelas: 1,
    pagamentos: [],
    observacoes: '',
    itens: [],
  };
}

export default function App() {
  const qc = useQueryClient();
  const [user, setUser] = useState<UserProfile | null>(() => (getStoredToken() ? getStoredUser() : null));
  const [tab, setTab] = useState<TabKey>('meus-pedidos');
  const [darkMode, setDarkMode] = useState(true);
  const [isOnline, setIsOnline] = useState(() => navigator.onLine);
  const [cart, setCart] = useState<CartState>(() => createEmptyCart());
  const [submitting, setSubmitting] = useState(false);
  const [toast, setToast] = useState<string | null>(null);
  const [offlinePgtos, setOfflinePgtos] = useState<FormaPagamento[]>([]);
  const [offlineVendedores, setOfflineVendedores] = useState<VendedorOption[]>([]);
  const [installPrompt, setInstallPrompt] = useState<{ prompt: () => Promise<void> } | null>(null);
  const [showSplash, setShowSplash] = useState(true);
  const [sessionNotice, setSessionNotice] = useState<string | null>(null);
  const [userMenuOpen, setUserMenuOpen] = useState(false);
  const [selectingClient, setSelectingClient] = useState(false);
  const [confirmedSeller, setConfirmedSeller] = useState<number | null>(null);
  const [selectedSellerId, setSelectedSellerId] = useState('');
  const [cartLoadError, setCartLoadError] = useState(false);
  const [cartLoadAttempt, setCartLoadAttempt] = useState(0);
  const [cartReady, setCartReady] = useState(false);
  const [loadedCartOwner, setLoadedCartOwner] = useState('');
  const cartOwner = user ? `${user.idEmp}:${user.idVen}:${user.id}` : '';
  const [companyCache, setCompanyCache] = useState('');

  useEffect(() => {
    const t = setTimeout(() => setShowSplash(false), 600);
    return () => clearTimeout(t);
  }, []);

  useEffect(() => {
    const onExpired = (e: Event) => {
      const detail = (e as CustomEvent<string>).detail;
      clearSession();
      qc.clear();
      setTab('meus-pedidos');
      setUser(null);
      setUserMenuOpen(false);
      setSessionNotice(detail || 'Sua sessão no aplicativo expirou. Faça login novamente.');
    };
    window.addEventListener('wdtech:session-expired', onExpired);
    return () => window.removeEventListener('wdtech:session-expired', onExpired);
  }, [qc]);

  useEffect(() => {
    if (!user || !isOnline) return;
    api.me().catch(() => {});
  }, [user, isOnline]);

  useEffect(() => {
    const handler = (e: Event) => {
      e.preventDefault();
      setInstallPrompt(e as unknown as { prompt: () => Promise<void> });
    };
    window.addEventListener('beforeinstallprompt', handler);
    return () => window.removeEventListener('beforeinstallprompt', handler);
  }, []);

  useEffect(() => {
    document.documentElement.classList.toggle('dark', darkMode);
  }, [darkMode]);

  // Wi-Fi/4G alone does not mean the WDTECH server is reachable.
  // Only probe the current origin/configured server; do not replay writes
  // or switch the origin of IndexedDB orders.
  useEffect(() => {
    let active = true;
    let pending: AbortController | null = null;
    const probe = () => {
      pending?.abort();
      if (!navigator.onLine) {
        setIsOnline(false);
        return;
      }
      const controller = new AbortController();
      pending = controller;
      void checkServerConnection(controller.signal).then(available => {
        if (active && !controller.signal.aborted) setIsOnline(available);
      });
    };
    const onOffline = () => {
      pending?.abort();
      setIsOnline(false);
    };
    const onVisible = () => {
      if (document.visibilityState === 'visible') probe();
    };
    probe();
    const interval = window.setInterval(() => {
      if (document.visibilityState === 'visible') probe();
    }, 30_000);
    window.addEventListener('online', probe);
    window.addEventListener('offline', onOffline);
    window.addEventListener('focus', probe);
    document.addEventListener('visibilitychange', onVisible);
    return () => {
      active = false;
      pending?.abort();
      window.clearInterval(interval);
      window.removeEventListener('online', probe);
      window.removeEventListener('offline', onOffline);
      window.removeEventListener('focus', probe);
      document.removeEventListener('visibilitychange', onVisible);
    };
  }, [user]);

  useEffect(() => {
    let cancelled = false;
    setOfflineUserScope(user?.idEmp, user?.idVen, user?.id);
    setConfirmedSeller(null);
    setSelectedSellerId('');
    setCartLoadError(false);
    setCartReady(false);
    setLoadedCartOwner('');
    setCart(createEmptyCart());
    setCompanyCache('');
    setOfflineVendedores([]);
    if (!user) return;
    try { setCompanyCache(localStorage.getItem('wdtech:company:' + user.idEmp + ':' + user.id) || ''); } catch { /* ignore */ }
    const timeout = window.setTimeout(() => {
      if (!cancelled) setCartLoadError(true);
    }, 5000);
    loadCartFromIdb().then(saved => {
      window.clearTimeout(timeout);
      if (cancelled) return;
      if (saved && saved.operationUuid) {
        const strictTipo = resolveStrictOrderType(saved.tipo);
        setCart({ ...saved, tipo: strictTipo ?? (saved.tipo as NativeOrderType) });
      } else {
        setCart(createEmptyCart());
      }
      setCartLoadError(false);
      setLoadedCartOwner(cartOwner);
      setCartReady(true);
    }).catch(() => {
      window.clearTimeout(timeout);
      if (!cancelled) {
        setCartLoadError(true);
        setCartReady(false);
      }
    });
    return () => { cancelled = true; window.clearTimeout(timeout); };
  }, [user, cartOwner, cartLoadAttempt]);


  const updateCart = (updater: (prev: CartState) => CartState) => {
    setCart((prev) => {
      const next = updater(prev);
      saveCartToIdb(next).catch(() => {});
      return next;
    });
  };

  const showToast = (message: string) => {
    setToast(message);
    setTimeout(() => setToast((cur) => (cur === message ? null : cur)), 4000);
  };

  const contextoQuery = useQuery({
    queryKey: ['contexto-comercial', user?.id, user?.idEmp],
    queryFn: api.getContextoComercial,
    enabled: !!user && isOnline,
    staleTime: 5 * 60_000,
  });

  useEffect(() => {
    const ctx = contextoQuery.data;
    if (!user || !ctx || ctx.idEmp !== user.idEmp) return;
    const name = ctx.empresaFantasia?.trim() || ctx.empresaRazao?.trim();
    if (name) {
      setCompanyCache(name);
      try { localStorage.setItem('wdtech:company:' + user.idEmp + ':' + user.id, name); } catch { /* ignore */ }
    }
  }, [user, contextoQuery.data]);

  const pgtosQuery = useQuery({
    queryKey: ['pagamentos'],
    queryFn: async () => {
      const list = await api.getPagamentos();
      cacheCatalogSnapshot('pagamentos', list).catch(() => {});
      return list;
    },
    enabled: !!user && isOnline,
  });

  useEffect(() => {
    if (pgtosQuery.isError || !isOnline) {
      loadCatalogSnapshot<FormaPagamento>('pagamentos').then(setOfflinePgtos).catch(() => {});
    }
  }, [pgtosQuery.isError, isOnline]);

  const vendedoresQuery = useQuery({
    queryKey: ['vendedores', user?.id, user?.idEmp],
    queryFn: async () => {
      const list = await api.getVendedores();
      cacheCatalogSnapshot('vendedores', list).catch(() => {});
      return list;
    },
    enabled: !!user && isOnline,
    staleTime: 0,
    refetchOnMount: 'always',
  });

  useEffect(() => {
    let cancelled = false;
    if (user && !isOnline) {
      loadCatalogSnapshot<VendedorOption>('vendedores').then(list => {
        if (!cancelled) setOfflineVendedores(list);
      }).catch(() => {});
    }
    return () => { cancelled = true; };
  }, [user, isOnline]);

  const canChooseSeller = user?.role === 'Admin' || user?.role === 'Gerente';
  // A API é a fonte de elegibilidade; um vendedor comum só pode confirmar o próprio vínculo.
  const vendedores = (isOnline ? (vendedoresQuery.isSuccess ? vendedoresQuery.data ?? [] : []) : offlineVendedores)
    .filter(v => canChooseSeller || v.idVen === user?.idVen);
  const sellerOptions = vendedores
    .slice().sort((a,b) => a.nome.localeCompare(b.nome, 'pt-BR'));
  // Vendedor comum entra exclusivamente com o vínculo da sua própria conta.
  // Admin/Gerente mantêm seleção explícita para operar em nome de vendedores autorizados.
  const sessionSeller = vendedores.find(v => v.idVen === (canChooseSeller ? confirmedSeller : user?.idVen));
  const draftHasContent = !!cart.cliente || cart.itens.length > 0 || (cart.pagamentos?.length ?? 0) > 0;
  const conflictingSeller = !!user && !canChooseSeller && draftHasContent
    && !!cart.vendedor && cart.vendedor.idVen !== user.idVen;
  const ownCartReady = cartReady && !cartLoadError && loadedCartOwner === cartOwner;
  const sellerConfirmed = !!sessionSeller && ownCartReady && !conflictingSeller && cart.vendedor?.idVen === sessionSeller.idVen;

  // Após restaurar a sacola da conta, vincular automaticamente o vendedor validado.
  // Nunca transferir um pedido já iniciado de outro vendedor nem sobrescrever dados antes de carregar o IndexedDB.
  const autoSellerId = !canChooseSeller ? sessionSeller?.idVen : undefined;
  const autoSellerName = !canChooseSeller ? sessionSeller?.nome.trim() : undefined;
  useEffect(() => {
    if (!user || !ownCartReady || conflictingSeller || !autoSellerId || !autoSellerName) return;
    if (cart.vendedor?.idVen === autoSellerId && cart.vendedor.nome === autoSellerName) return;
    const next = { ...cart, vendedor: { idVen: autoSellerId, nome: autoSellerName } };
    setCart(next);
    saveCartToIdb(next).catch(() => {});
  }, [user, ownCartReady, conflictingSeller, autoSellerId, autoSellerName, cart]);

  const pagamentos = pgtosQuery.data ?? offlinePgtos;

  const handleAddProduct = (prod: Produto, useAtacado: boolean) => {
    const preco =
      useAtacado && prod.precoAtacado ? prod.precoAtacado : (prod.precoPromocional ?? prod.precoVarejo);

    updateCart((prev) => {
      const existing = prev.itens.find((i) => i.idProd === prod.idProd);
      if (existing) {
        return {
          ...prev,
          itens: prev.itens.map((i) =>
            i.idProd === prod.idProd
              ? { ...i, quantidade: i.quantidade + 1, precoUnitario: preco, usaAtacado: useAtacado }
              : i
          ),
        };
      }
      return {
        ...prev,
        itens: [
          ...prev.itens,
          {
            idProd: prod.idProd,
            descricao: prod.descricao,
            ean13: prod.ean13,
            unidade: prod.unidade,
            quantidade: 1,
            precoUnitario: preco,
            descontoPct: 0,
            descontoMaximoPermitidoPct: prod.descontoMaximoPct,
            usaAtacado: useAtacado,
            estoqueDisponivel: prod.estoqueDisponivel,
          },
        ],
      };
    });
    showToast(`${prod.descricao} incluído no pedido.`);
  };

  const handleSelectClient = (cli: Cliente) => {
    setSelectingClient(false);
    updateCart((prev) => ({ ...prev, cliente: cli }));
    showToast(`Cliente ${cli.fantasia || cli.razao} selecionado para o pedido.`);
    setTab('novo-pedido');
  };

  const handleEditOrder = (order: LocalOrder) => {
    if (!sessionSeller || order.idVen !== sessionSeller.idVen) { showToast('Este pedido pertence a outro vendedor. Preserve o pedido e acesse com o vendedor responsável.'); return; }
    const matchedVen = sessionSeller;
    updateCart(() => ({
      operationUuid: order.operationUuid,
      vendedor: matchedVen
        ? { idVen: matchedVen.idVen, nome: matchedVen.nome.trim() }
        : null,
      idOpe: order.idOpe ?? null,
      cliente: {
        idCli: order.idCli,
        razao: order.clienteNome,
        limiteCreditoConvenio: 0,
        limiteCreditoCheque: 0,
        crediarioLiberado: false,
        bloqueado: false,
      },
      tipo: resolveStrictOrderType(order.tipo) ?? (order.tipo as NativeOrderType),
      idPgto: order.idPgto ?? null,
      pgtoDescricao: order.pgtoDescricao ?? '',
      parcelas: order.parcelas || 1,
      pagamentos:
        order.pagamentos && order.pagamentos.length > 0
          ? order.pagamentos
          : order.idPgto && order.vrTotal > 0
            ? [
                {
                  idPgto: order.idPgto,
                  descricao: order.pgtoDescricao ?? '',
                  valor: order.vrTotal,
                  parcelas: order.parcelas || 1,
                },
              ]
            : [],
      observacoes: order.observacoes ?? '',
      itens: order.itens,
    }));
    showToast(`Pedido ${order.operationUuid.slice(0, 8)} carregado para correção mantendo UUID e itens.`);
    setTab('novo-pedido');
  };

  const handleSubmitOrder = async (asDraft: boolean) => {
    if (!user || !cart.cliente || cart.itens.length === 0) return;
    if (!sellerConfirmed) { showToast('Confirme um vendedor autorizado antes de enviar.'); return; }
    const exactTipo = resolveStrictOrderType(cart.tipo);
    if (!exactTipo) {
      showToast(`Modalidade de pedido "${cart.tipo || 'vazia'}" inválida. Selecione DAV, PRE, OS ou ORC.`);
      return;
    }
    if (!asDraft && (!cart.vendedor || cart.vendedor.idVen <= 0)) {
      showToast('Selecione um vendedor ativo do Nereus antes de finalizar a venda.');
      return;
    }
    setSubmitting(true);

    const subtotal = cart.itens.reduce((acc, i) => acc + i.precoUnitario * i.quantidade, 0);
    const vrDesconto = cart.itens.reduce(
      (acc, i) => acc + i.precoUnitario * i.quantidade * (i.descontoPct / 100),
      0
    );
    const vrTotal = Math.max(0, subtotal - vrDesconto);
    const effectiveIdVen = cart.vendedor?.idVen ?? null;

    // Operador (ID_OPE) é resolvido exclusivamente no backend; nunca enviado arbitrariamente pelo frontend
    const payload = {
      operationUuid: cart.operationUuid,
      idVen: effectiveIdVen,
      idCli: cart.cliente.idCli,
      clienteNome: cart.cliente.razao,
      tipo: exactTipo,
      idPgto: cart.idPgto,
      pgtoDescricao: cart.pgtoDescricao,
      parcelas: cart.parcelas,
      pagamentos: cart.pagamentos ?? [],
      observacoes: cart.observacoes,
      salvarComoRascunho: asDraft,
      gerenteAprovador: cart.gerenteAprovador,
      motivoLiberacaoDesconto: cart.motivoLiberacaoDesconto,
      itens: cart.itens,
    };

    let shouldClearCart = false;

    try {
      if (isOnline) {
        if (!asDraft) {
          showToast('Enviando pedido ao Nereus...');
        }
        const res = await api.salvarPedido(payload);
        if (!asDraft && res.order.status === 'pendente') {
          try {
            const syncRes = await api.sincronizarPedido(res.order.operationUuid);
            showToast(syncRes.message || 'Pedido enviado com sucesso!');
            if (syncRes.integrated) {
              shouldClearCart = true;
              qc.invalidateQueries({ queryKey: ['erp-orders'] });
            }
          } catch (syncErr) {
            // Falha na transmissão: NÃO apagar o carrinho!
            const errMsg =
              syncErr instanceof Error && syncErr.message
                ? syncErr.message
                : 'Falha na transmissão ao Nereus. Carrinho preservado para correção ou reenvio.';
            showToast(errMsg);
          }
        } else if (!asDraft && (res.order.status === 'confirmado' || res.wasDuplicate)) {
          shouldClearCart = true;
          showToast(res.wasDuplicate ? 'Pedido já registrado anteriormente.' : 'Pedido enviado com sucesso!');
        } else {
          // Rascunho salvo ou rejeitado na validação: NÃO apagar o carrinho!
          showToast(
            asDraft
              ? 'Rascunho salvo com sucesso.'
              : res.order.status === 'rejeitado'
                ? `Pedido não enviado: ${res.order.erpMensagem || 'verifique os dados do pedido.'}`
                : 'Pedido pendente de envio.'
          );
        }
        qc.invalidateQueries({ queryKey: ['local-orders'] });
        qc.invalidateQueries({ queryKey: ['dashboard'] });
      } else {
        throw new Error('offline');
      }
    } catch (err) {
      const apiErr = err as Error & { status?: number };
      // Se foi erro HTTP retornado pela API online (ex.: 400/403/422), NÃO gravar offline e NÃO apagar carrinho!
      if (isOnline && typeof apiErr?.status === 'number') {
        showToast(apiErr.message || 'Falha na validação do pedido. Carrinho preservado.');
      } else {
        const offlineOrder: LocalOrder = {
          operationUuid: cart.operationUuid,
          idEmp: user.idEmp,
          idVen: effectiveIdVen ?? 0,
          idCli: cart.cliente.idCli,
          clienteNome: cart.cliente.razao,
          tipo: exactTipo,
          status: asDraft ? 'rascunho' : 'pendente',
          idPgto: cart.idPgto,
          pgtoDescricao: cart.pgtoDescricao,
          parcelas: cart.parcelas,
          pagamentos: cart.pagamentos ?? [],
          observacoes: cart.observacoes,
          subtotal,
          vrDesconto,
          perDesconto: subtotal > 0 ? Number(((vrDesconto / subtotal) * 100).toFixed(2)) : 0,
          vrTotal,
          itens: cart.itens,
          erpIntegrado: false,
          erpMensagem: 'Aguardando conexão com o servidor.',
          createdAtUtc: new Date().toISOString(),
          updatedAtUtc: new Date().toISOString(),
          offlineOnly: true,
        };
        await saveOfflineOrder(offlineOrder);
        shouldClearCart = !asDraft;
        showToast('Aguardando conexão com o servidor. Pedido salvo na fila offline.');
      }
    } finally {
      setSubmitting(false);
      if (!asDraft && shouldClearCart) {
        const fresh = createEmptyCart(cart.vendedor ?? null);
        setCart(fresh);
        saveCartToIdb(fresh).catch(() => {});
        setTab('meus-pedidos');
      }
    }
  };

  if (showSplash) {
    return <BrandSplashScreen />;
  }

  if (!user) {
    return (
      <LoginPage
        initialNotice={sessionNotice}
        onLoginSuccess={(u) => {
          setSessionNotice(null);
          setUser(u);
        }}
      />
    );
  }

  const isPrivileged = user.role === 'Admin' || user.role === 'Gerente';
  const ctx = contextoQuery.data;
  const empresaNome = (ctx?.idEmp === user.idEmp ? (ctx.empresaFantasia?.trim() || ctx.empresaRazao?.trim()) : '') || companyCache;
  const vendedorNome = sessionSeller?.nome.trim() || user.nome;

  const handleDuplicateErpOrder = (detail: ErpPedidoDetalhe) => {
    const cab = detail.cabecalho;
    const matchedVen = sessionSeller;
    const duplicated: CartState = {
      operationUuid: generateUuid(),
      vendedor: matchedVen
        ? { idVen: matchedVen.idVen, nome: matchedVen.nome.trim() }
        : cart.vendedor ?? null,
      cliente: {
        idCli: cab.idCli,
        razao: cab.clienteNome,
        fantasia: cab.clienteNome,
        limiteCreditoConvenio: 0,
        limiteCreditoCheque: 0,
        crediarioLiberado: true,
        bloqueado: false,
      },
      tipo: resolveStrictOrderType(cab.tipo) ?? (cab.tipo as NativeOrderType),
      idPgto: detail.pagamentos[0]?.idPgto ?? null,
      pgtoDescricao: detail.pagamentos.map((p) => p.descricao).join(' + '),
      parcelas: 1,
      pagamentos: detail.pagamentos.map((p) => ({
        idPgto: p.idPgto,
        descricao: p.descricao,
        valor: p.vrPgto,
        parcelas: 1,
      })),
      observacoes: '',
      itens: detail.itens.map((it) => ({
        idProd: it.idProd,
        descricao: it.descricao,
        unidade: it.unidade,
        quantidade: it.qtde,
        precoUnitario: it.vrVenda,
        descontoPct: it.perDesconto,
        descontoMaximoPermitidoPct: Math.max(it.perDesconto, 100),
        usaAtacado: false,
      })),
    };
    setCart(duplicated);
    saveCartToIdb(duplicated).catch(() => {});
    setTab('novo-pedido');
    showToast('Pedido duplicado com nova identificação. Revalide antes de enviar.');
  };

  const commercialMenu: { key: TabKey; label: string; icon: typeof Home }[] = [
    { key: 'carteira', label: 'Clientes', icon: Users },
    { key: 'catalogo', label: 'Produtos', icon: Package },
    { key: 'meus-pedidos', label: 'Vendas', icon: ClipboardList },
  ];
  const activeMenu = ['novo-pedido', 'carrinho', 'meus-pedidos'].includes(tab) ? 'meus-pedidos' : tab;

  if ((!sellerConfirmed || !empresaNome) && tab !== 'conta' && !(isPrivileged && tab === 'admin-area')) {
    const selected = sellerOptions.find(v => String(v.idVen) === selectedSellerId);
    const canEnter = !!selected && ownCartReady && !!empresaNome;
    return <main className="flex min-h-[100dvh] items-center justify-center p-5">
      <form className="w-full max-w-sm space-y-4 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] p-6" onSubmit={e => {
        e.preventDefault();
        if (!canChooseSeller || !selected || !canEnter) return;
        updateCart(prev => ({ ...prev, vendedor: { idVen: selected.idVen, nome: selected.nome.trim() } }));
        setConfirmedSeller(selected.idVen);
        setTab('meus-pedidos');
      }}>
        <div className="flex flex-col items-center gap-1.5 text-center">
          <BrandLogo size="sm" priority />
          <h1 className="text-lg font-bold tracking-tight">Força de Vendas</h1>
          <p className="text-xs text-[#00C8FF]">A tecnologia em suas mãos.</p>
          <p className="pt-1 text-xs font-medium text-[var(--text-muted)]">{empresaNome || 'Identificando empresa...'}</p>
        </div>
        {canChooseSeller ? (
          <div className="space-y-1.5">
            <label htmlFor="seller-entry" className="text-sm font-medium">Vendedor</label>
            <select id="seller-entry" required value={selectedSellerId} onChange={e => setSelectedSellerId(e.target.value)}
              className="h-11 w-full rounded-md border border-[var(--border-subtle)] bg-[var(--bg-primary)] px-3 text-sm">
              <option value="">Selecione o vendedor</option>
              {sellerOptions.map(v => <option key={v.idVen} value={String(v.idVen)}>{v.nome.trim()}</option>)}
            </select>
          </div>
        ) : (
          <div className="space-y-1 text-center">
            <p className="text-sm font-semibold">{user.nome}</p>
            <p role="status" className="text-xs text-[var(--text-muted)]">
              {conflictingSeller ? 'Pedido de outro vendedor preservado. Contate o administrador para recuperar o pedido sem transferir a autoria.' : 'Validando seu vínculo e preparando o acesso...'}
            </p>
          </div>
        )}
        {!cartReady && <p role="status" className="text-xs text-[var(--text-muted)]">Preparando acesso...</p>}
        {isOnline && vendedoresQuery.isError && <p role="alert" className="text-xs text-amber-300">Não foi possível consultar os vendedores.</p>}
        {cartLoadError || (isOnline && (vendedoresQuery.isError || contextoQuery.isError)) ? <Button type="button" variant="secondary" className="w-full justify-center" onClick={() => { setCartLoadAttempt(n => n + 1); if (isOnline) { void vendedoresQuery.refetch(); void contextoQuery.refetch(); } }}>Tentar novamente</Button> : null}
        {isOnline && vendedoresQuery.isSuccess && sellerOptions.length === 0 && <p className="text-xs text-[var(--text-muted)]">Nenhum vendedor autorizado. Verifique o vínculo no Nereus.</p>}
        {draftHasContent && cartReady && cart.vendedor && <p className="text-xs text-[var(--text-muted)]">Pedido em andamento salvo preservado.</p>}
        {canChooseSeller && <Button type="submit" variant="primary" className="w-full justify-center" disabled={!canEnter}>Entrar</Button>}
        {!isOnline && <p className="text-center text-xs text-[var(--text-muted)]">Modo offline · última carga disponível</p>}
        <div className="flex items-center justify-center gap-4 text-xs text-[var(--text-muted)]">
          {isPrivileged && <button type="button" className="underline hover:text-[var(--text-primary)] cursor-pointer" onClick={() => setTab('admin-area')}>Configurações</button>}
          <button type="button" className="underline hover:text-[var(--text-primary)] cursor-pointer" onClick={() => setTab('conta')}>Usuário e senha</button>
          <button type="button" className="underline hover:text-[var(--text-primary)] cursor-pointer" onClick={() => { clearSession(); qc.clear(); setUser(null); setTab('meus-pedidos'); }}>Sair</button>
        </div>
      </form>
    </main>;
  }

  return (
    <div className="flex min-h-screen flex-col bg-[var(--bg-primary)]">
      {/* Cabeçalho Compacto Permanente */}
      <header className="sticky top-0 z-40 flex h-12 items-center justify-between gap-2 border-b border-[#00C8FF]/15 bg-[#030817] px-3 py-1.5 text-[#E8EDF5] shadow-md sm:px-5">
        {/* Esquerda: Logomarca oficial WDTECH */}
        <button
          type="button"
          onClick={() => setTab('meus-pedidos')}
          className="flex items-center gap-2 text-left cursor-pointer shrink-0"
        >
          <BrandLogo size="xs" priority />
          <span className="text-xs font-extrabold tracking-[0.18em] text-[#00C8FF]">WDTECH</span>
        </button>

        {/* Direita: Somente Online/Offline e Ícone do Perfil */}
        <div className="flex min-w-0 items-center gap-2">
          <div className="min-w-0 max-w-[40vw] text-right leading-tight sm:max-w-[260px]">
            <p className="truncate text-[11px] font-medium" title={empresaNome}>{empresaNome}</p>
            <p className="truncate text-[10px] text-[#E8EDF5]/70" title={vendedorNome}>{sessionSeller ? vendedorNome : 'Vendedor não selecionado'}</p>
          </div>

          {installPrompt && (
            <Button
              size="sm"
              variant="primary"
              className="hidden sm:inline-flex"
              onClick={async () => {
                await installPrompt.prompt();
                setInstallPrompt(null);
              }}
            >
              <Download className="h-3.5 w-3.5" />
              Instalar
            </Button>
          )}

          <Badge tone={isOnline ? 'emerald' : 'amber'} className="shrink-0">
            {isOnline ? <Wifi className="h-3 w-3" /> : <WifiOff className="h-3 w-3" />}
            <span className="hidden sm:inline">{isOnline ? 'Online' : 'Offline'}</span>
          </Badge>

          {/* Menu do Usuário */}
          <div className="relative">
            <button
              type="button"
              onClick={() => setUserMenuOpen((v) => !v)}
              className="inline-flex h-9 items-center gap-1.5 rounded-xl border border-[#00C8FF]/25 bg-white/10 px-2.5 text-xs font-semibold text-[#E8EDF5] hover:bg-white/15 cursor-pointer"
              aria-label="Menu do usuário"
            >
              <span className="flex h-6 w-6 items-center justify-center rounded-full bg-gradient-to-br from-[#005BFF] to-[#7928FF] text-[11px] font-bold">
                {vendedorNome.slice(0, 1).toUpperCase()}
              </span>
              <ChevronDown className="h-3.5 w-3.5 text-[#00C8FF]" />
            </button>

            {userMenuOpen && (
              <>
                <div className="fixed inset-0 z-40" onClick={() => setUserMenuOpen(false)} />
                <div className="absolute right-0 z-50 mt-2 w-64 rounded-2xl border border-[#00C8FF]/25 bg-[#081126] p-2 text-xs text-[#E8EDF5] shadow-2xl animate-fade-in">
                  <div className="border-b border-white/10 px-3 py-2.5">
                    <p className="font-bold text-sm">{vendedorNome}</p>
                    <p className="text-[11px] text-[#00C8FF]">{empresaNome}</p>
                  </div>

                  <div className="py-1 space-y-0.5">
                    <button
                      type="button"
                      onClick={() => {
                        setDarkMode((d) => !d);
                        setUserMenuOpen(false);
                      }}
                      className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2 hover:bg-white/10 cursor-pointer"
                    >
                      {darkMode ? <Sun className="h-4 w-4 text-amber-400" /> : <Moon className="h-4 w-4 text-[#00C8FF]" />}
                      <span>{darkMode ? 'Alternar para Tema Claro' : 'Alternar para Tema Escuro'}</span>
                    </button>

                    <button
                      type="button"
                      onClick={() => {
                        setTab('sobre');
                        setUserMenuOpen(false);
                      }}
                      className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2 hover:bg-white/10 cursor-pointer"
                    >
                      <Info className="h-4 w-4 text-[#00C8FF]" />
                      <span>Sobre o Aplicativo</span>
                    </button>

                    <button type="button" onClick={() => { setTab('conta'); setUserMenuOpen(false); }}
                      className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2 hover:bg-white/10 cursor-pointer">
                      <Shield className="h-4 w-4 text-[#00C8FF]" />
                      <span>Alterar usuário e senha</span>
                    </button>

                    {isPrivileged && (
                      <button
                        type="button"
                        onClick={() => {
                          setTab('admin-area');
                          setUserMenuOpen(false);
                        }}
                        className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2 text-[#00C8FF] hover:bg-[#005BFF]/20 cursor-pointer"
                      >
                        <Shield className="h-4 w-4" />
                        <span>Área Administrativa Restrita</span>
                      </button>
                    )}
                  </div>

                  <div className="border-t border-white/10 pt-1">
                    <button
                      type="button"
                      onClick={() => {
                        setUserMenuOpen(false);
                        clearSession();
                        qc.clear();
                        setTab('meus-pedidos');
                        setUser(null);
                      }}
                      className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2 text-rose-300 hover:bg-rose-500/15 cursor-pointer"
                    >
                      <LogOut className="h-4 w-4" />
                      <span>Sair da Conta</span>
                    </button>
                  </div>
                </div>
              </>
            )}
          </div>
        </div>
      </header>

      <div className="flex flex-1 min-h-0 flex-col">
        <nav aria-label="Menu comercial" className="hidden md:flex items-center justify-center gap-2 border-b border-[var(--border-subtle)] bg-[var(--bg-surface)] p-2">
          {commercialMenu.map((item) => {
            const Icon = item.icon;
            return <button key={item.key} type="button" onClick={() => setTab(item.key)}
              className={`flex items-center gap-2 rounded-xl px-6 py-2.5 text-sm font-semibold ${activeMenu === item.key ? 'bg-[#005BFF] text-white' : 'text-[var(--text-primary)] hover:bg-[var(--bg-elevated)]'}`}>
              <Icon className="h-4 w-4" />{item.label}
            </button>;
          })}
        </nav>

        {/* Conteúdo Principal */}
        <main className="flex-1 min-w-0 p-4 pb-24 md:p-6 md:pb-6">
          {tab === 'inicio' && (
            <DashboardPage
              contexto={ctx}
              onStartNewOrder={() => setTab('novo-pedido')}
              onOpenCarteira={() => setTab('carteira')}
              onOpenSync={() => setTab('sincronizacao')}
            />
          )}

          {tab === 'novo-pedido' && cart.vendedor && (!cart.cliente || selectingClient) && (
            <div className="mx-auto max-w-3xl space-y-3">
              <div className="flex items-center justify-between gap-2">
                <h1 className="text-xl font-bold">Novo pedido — Cliente</h1>
                <Button variant="secondary" size="sm" onClick={() => { setSelectingClient(false); setTab('meus-pedidos'); }}>Voltar</Button>
              </div>
              <ClientesPage selectionMode selectedClientId={cart.cliente?.idCli} onSelectClient={handleSelectClient} />
            </div>
          )}

          {(tab === 'catalogo' || (tab === 'novo-pedido' && (!cart.vendedor || (cart.cliente && !selectingClient)))) && (
            <ProdutosPage
              mode={tab === 'novo-pedido' ? 'novo-pedido' : 'catalogo'}
              cart={cart}
              user={user}
              vendedores={vendedores}
              pagamentos={pagamentos}
              isOnline={isOnline}
              onAddProduct={handleAddProduct}
              onUpdateCart={updateCart}
              onSelectClientClick={() => { setSelectingClient(true); setTab('novo-pedido'); }}
              onOpenCartMobile={() => setTab('carrinho')}
              onSubmitOrder={handleSubmitOrder}
              submitting={submitting}
            />
          )}

          {tab === 'carteira' && (
            <ClientesPage selectedClientId={cart.cliente?.idCli} onSelectClient={handleSelectClient} />
          )}

          {tab === 'carrinho' && (
            <CartPanel
              cart={cart}
              user={user}
              vendedores={vendedores}
              pagamentos={pagamentos}
              isOnline={isOnline}
              onUpdateCart={updateCart}
              onSelectClientClick={() => setTab('carteira')}
              onSubmitOrder={handleSubmitOrder}
              submitting={submitting}
            />
          )}

          {tab === 'meus-pedidos' && (
            <div className="mx-auto max-w-3xl space-y-3">
              <div className="flex items-center justify-between gap-2">
                <h1 className="text-xl font-semibold">Vendas</h1>
                <Button size="sm" onClick={() => { setSelectingClient(false); setTab('novo-pedido'); }}>
                  <PlusCircle className="h-4 w-4" /> {cart.cliente || cart.itens.length ? 'Continuar pedido' : 'Novo pedido'}
                </Button>
              </div>
              <MeusPedidosPage isOnline={isOnline} onEditOrder={handleEditOrder} onDuplicateOrder={handleDuplicateErpOrder} />
            </div>
          )}

          {tab === 'financeiro' && <FinanceiroPage isOnline={isOnline} />}

          {tab === 'visitas' && (
            <VisitasPage
              isOnline={isOnline}
              onStartOrderForClient={(idCli, clienteNome) => {
                handleSelectClient({
                  idCli,
                  razao: clienteNome,
                  fantasia: clienteNome,
                  limiteCreditoConvenio: 0,
                  limiteCreditoCheque: 0,
                  crediarioLiberado: true,
                  bloqueado: false,
                });
              }}
            />
          )}

          {tab === 'sincronizacao' && (
            <SincronizacaoPage
              isOnline={isOnline}
              vendedorNome={vendedorNome}
              onEditOrder={handleEditOrder}
            />
          )}

          {tab === 'metas' && <MetasPage />}

          {tab === 'admin-area' && isPrivileged && <AdminAreaPage onAccount={() => setTab('conta')} />}

          {tab === 'sobre' && <SobrePage user={user} isOnline={isOnline} />}
          {tab === 'conta' && <AccountSettingsPage user={user} onBack={() => setTab('meus-pedidos')}
            onRelogin={() => {
              clearSession();
              qc.clear();
              setSessionNotice('Credenciais atualizadas. Entre novamente.');
              setUser(null);
              setTab('meus-pedidos');
            }} />}
        </main>
      </div>

      {toast && (
        <div className="fixed bottom-20 right-4 z-50 rounded-xl border border-[#00C8FF]/35 bg-[#030817] px-4 py-2.5 text-xs font-semibold text-[#E8EDF5] shadow-xl md:bottom-6 animate-fade-in">
          {toast}
        </div>
      )}

      {/* Barra Inferior Touchscreen (Smartphones) */}
      <nav className="fixed bottom-0 left-0 right-0 z-40 flex items-center justify-around border-t border-[#00C8FF]/15 bg-[#030817]/95 px-1 py-2 text-[#E8EDF5] backdrop-blur-md md:hidden">
        {commercialMenu.map((item) => {
          const Icon = item.icon;
          const active = activeMenu === item.key;
          return (
            <button
              key={item.key}
              type="button"
              onClick={() => setTab(item.key)}
              className={`relative flex flex-col items-center gap-0.5 rounded-xl px-2.5 py-1 text-[10px] font-semibold cursor-pointer ${
                active ? 'text-[#00C8FF]' : 'text-[#E8EDF5]/65'
              }`}
            >
              <Icon className="h-5 w-5" />
              <span>{item.label}</span>

            </button>
          );
        })}
      </nav>
    </div>
  );
}
