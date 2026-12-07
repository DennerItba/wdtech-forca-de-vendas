import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  ChevronDown,
  ClipboardList,
  DollarSign,
  Download,
  Home,
  Info,
  LogOut,
  MapPin,
  Moon,
  Package,
  PlusCircle,
  RefreshCw,
  Shield,
  ShoppingCart,
  Sun,
  Target,
  Users,
  Wifi,
  WifiOff,
} from 'lucide-react';
import { BrandLogo, BrandSplashScreen } from '@/components/BrandLogo';
import { CartPanel } from '@/components/CartPanel';
import { Badge, Button } from '@/components/ui/primitives';
import { api, clearSession, getStoredToken, getStoredUser } from '@/lib/api';
import {
  cacheCatalogSnapshot,
  loadCartFromIdb,
  loadCatalogSnapshot,
  saveCartToIdb,
  saveOfflineOrder,
  setOfflineUserScope,
} from '@/lib/indexedDb';
import { generateUuid } from '@/lib/utils';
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
  | 'sobre';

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
  const [tab, setTab] = useState<TabKey>('inicio');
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

  useEffect(() => {
    const t = setTimeout(() => setShowSplash(false), 600);
    return () => clearTimeout(t);
  }, []);

  useEffect(() => {
    const onExpired = (e: Event) => {
      const detail = (e as CustomEvent<string>).detail;
      clearSession();
      setUser(null);
      setUserMenuOpen(false);
      setSessionNotice(detail || 'Sua sessão no aplicativo expirou. Faça login novamente.');
    };
    window.addEventListener('wdtech:session-expired', onExpired);
    return () => window.removeEventListener('wdtech:session-expired', onExpired);
  }, []);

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

  useEffect(() => {
    const onOnline = () => setIsOnline(true);
    const onOffline = () => setIsOnline(false);
    window.addEventListener('online', onOnline);
    window.addEventListener('offline', onOffline);
    return () => {
      window.removeEventListener('online', onOnline);
      window.removeEventListener('offline', onOffline);
    };
  }, []);

  useEffect(() => {
    setOfflineUserScope(user?.idEmp, user?.idVen, user?.id);
    if (!user) return;
    loadCartFromIdb()
      .then((saved) => {
        if (saved && saved.operationUuid) {
          const strictTipo = resolveStrictOrderType(saved.tipo);
          setCart({ ...saved, tipo: strictTipo ?? (saved.tipo as NativeOrderType) });
        } else {
          setCart(createEmptyCart());
        }
      })
      .catch(() => {});
  }, [user]);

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
    queryKey: ['contexto-comercial', user?.id],
    queryFn: api.getContextoComercial,
    enabled: !!user && isOnline,
    staleTime: 5 * 60_000,
  });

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
    queryKey: ['vendedores', user?.id],
    queryFn: async () => {
      const list = await api.getVendedores();
      cacheCatalogSnapshot('vendedores', list).catch(() => {});
      return list;
    },
    enabled: !!user && isOnline,
    staleTime: 5 * 60_000,
  });

  useEffect(() => {
    if (vendedoresQuery.isError || !isOnline) {
      loadCatalogSnapshot<VendedorOption>('vendedores').then(setOfflineVendedores).catch(() => {});
    }
  }, [vendedoresQuery.isError, isOnline]);

  const vendedores = vendedoresQuery.data ?? offlineVendedores;

  // Identifica automaticamente o vendedor vinculado ao usuário APENAS se for vendedor ativo real em public.fn_pes
  useEffect(() => {
    if (!user || vendedores.length === 0) return;
    setCart((prev) => {
      if (prev.vendedor && vendedores.some((v) => v.idVen === prev.vendedor!.idVen)) {
        return prev;
      }
      const linked = user.idVen > 0 ? vendedores.find((v) => v.idVen === user.idVen) : undefined;
      if (linked) {
        const next: CartState = {
          ...prev,
          vendedor: { idVen: linked.idVen, nome: linked.fantasia?.trim() || linked.nome },
        };
        saveCartToIdb(next).catch(() => {});
        return next;
      }
      if (prev.vendedor) {
        const cleared: CartState = { ...prev, vendedor: null };
        saveCartToIdb(cleared).catch(() => {});
        return cleared;
      }
      return prev;
    });
  }, [user, vendedores]);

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
    updateCart((prev) => ({ ...prev, cliente: cli }));
    showToast(`Cliente ${cli.fantasia || cli.razao} selecionado para o pedido.`);
    setTab('novo-pedido');
  };

  const handleEditOrder = (order: LocalOrder) => {
    const matchedVen = vendedores.find((v) => v.idVen === order.idVen);
    updateCart(() => ({
      operationUuid: order.operationUuid,
      vendedor: matchedVen
        ? { idVen: matchedVen.idVen, nome: matchedVen.fantasia?.trim() || matchedVen.nome }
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
  const empresaNome = ctx?.empresaFantasia ?? `Empresa #${user.idEmp}`;
  const empresaCod = ctx?.idEmp ?? user.idEmp;
  const vendedorNome = ctx?.vendedorNome ?? user.nome;
  const vendedorCod = ctx?.idVen ?? user.idVen;

  const handleDuplicateErpOrder = (detail: ErpPedidoDetalhe) => {
    const cab = detail.cabecalho;
    const matchedVen = vendedores.find((v) => v.idVen === cab.idVen);
    const duplicated: CartState = {
      operationUuid: generateUuid(),
      vendedor: matchedVen
        ? { idVen: matchedVen.idVen, nome: matchedVen.fantasia?.trim() || matchedVen.nome }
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

  const commercialMenu: { key: TabKey; label: string; shortLabel: string; icon: typeof Home }[] = [
    { key: 'inicio', label: 'Início', shortLabel: 'Início', icon: Home },
    { key: 'novo-pedido', label: 'Novo Pedido', shortLabel: 'Pedido', icon: PlusCircle },
    { key: 'carteira', label: 'Minha Carteira', shortLabel: 'Clientes', icon: Users },
    { key: 'catalogo', label: 'Produtos', shortLabel: 'Produtos', icon: Package },
    { key: 'meus-pedidos', label: 'Meus Pedidos', shortLabel: 'Pedidos', icon: ClipboardList },
    { key: 'financeiro', label: 'Financeiro', shortLabel: 'Financ.', icon: DollarSign },
    { key: 'visitas', label: 'Visitas Comerciais', shortLabel: 'Visitas', icon: MapPin },
    { key: 'metas', label: 'Metas e Desempenho', shortLabel: 'Metas', icon: Target },
    { key: 'sincronizacao', label: 'Sincronização', shortLabel: 'Sync', icon: RefreshCw },
  ];

  return (
    <div className="flex min-h-screen flex-col bg-[var(--bg-primary)]">
      {/* Cabeçalho Compacto Permanente */}
      <header className="sticky top-0 z-40 flex h-12 items-center justify-between gap-2 border-b border-[#00C8FF]/15 bg-[#030817] px-3 py-1.5 text-[#E8EDF5] shadow-md sm:px-5">
        {/* Esquerda: Logomarca oficial WDTECH */}
        <button
          type="button"
          onClick={() => setTab('inicio')}
          className="flex items-center gap-2 text-left cursor-pointer shrink-0"
        >
          <BrandLogo size="xs" priority />
          <span className="text-xs font-extrabold tracking-[0.18em] text-[#00C8FF]">WDTECH</span>
        </button>

        {/* Direita: Somente Online/Offline e Ícone do Perfil */}
        <div className="flex items-center gap-2">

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
                    <p className="text-[11px] text-[#00C8FF]">
                      {empresaNome} • Emp #{empresaCod}
                    </p>
                    <p className="text-[11px] text-[#E8EDF5]/65">
                      {user.role} • Vendedor #{vendedorCod}
                    </p>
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

      <div className="flex flex-1 min-h-0">
        {/* Menu Lateral Comercial (Desktop & Tablet) */}
        <aside className="hidden md:flex md:w-60 md:flex-col md:border-r md:border-[#00C8FF]/15 bg-[#030817] text-[#E8EDF5] shrink-0">
          <nav className="flex-1 space-y-1 p-3">
            {commercialMenu.map((item) => {
              const Icon = item.icon;
              const active = tab === item.key;
              return (
                <button
                  key={item.key}
                  type="button"
                  onClick={() => setTab(item.key)}
                  className={`flex w-full items-center justify-between rounded-xl px-3.5 py-2.5 text-sm font-semibold transition-all cursor-pointer ${
                    active
                      ? 'bg-gradient-to-r from-[#005BFF] to-[#00C8FF] text-white shadow-md shadow-[#005BFF]/25'
                      : 'text-[#E8EDF5]/75 hover:bg-white/10 hover:text-white'
                  }`}
                >
                  <span className="flex items-center gap-3">
                    <Icon className="h-4 w-4" />
                    <span>{item.label}</span>
                  </span>
                  {item.key === 'novo-pedido' && cart.itens.length > 0 && (
                    <span className="flex h-5 min-w-5 items-center justify-center rounded-full bg-white/20 px-1.5 text-[11px] font-bold">
                      {cart.itens.length}
                    </span>
                  )}
                </button>
              );
            })}
          </nav>

          {isPrivileged && (
            <div className="border-t border-white/10 p-3">
              <button
                type="button"
                onClick={() => setTab('admin-area')}
                className={`flex w-full items-center gap-2.5 rounded-xl px-3 py-2 text-xs font-semibold transition-all cursor-pointer ${
                  tab === 'admin-area'
                    ? 'bg-[#7928FF]/25 text-[#00C8FF] border border-[#7928FF]/40'
                    : 'text-[#E8EDF5]/60 hover:bg-white/10 hover:text-[#E8EDF5]'
                }`}
              >
                <Shield className="h-4 w-4" />
                <span>Área Administrativa</span>
              </button>
            </div>
          )}
        </aside>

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

          {(tab === 'novo-pedido' || tab === 'catalogo') && (
            <ProdutosPage
              mode={tab === 'novo-pedido' ? 'novo-pedido' : 'catalogo'}
              cart={cart}
              user={user}
              vendedores={vendedores}
              pagamentos={pagamentos}
              isOnline={isOnline}
              onAddProduct={handleAddProduct}
              onUpdateCart={updateCart}
              onSelectClientClick={() => setTab('carteira')}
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
            <MeusPedidosPage
              isOnline={isOnline}
              onEditOrder={handleEditOrder}
              onDuplicateOrder={handleDuplicateErpOrder}
            />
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
              vendedorNome={contextoQuery.data?.vendedorNome ?? user.nome}
              onEditOrder={handleEditOrder}
            />
          )}

          {tab === 'metas' && <MetasPage />}

          {tab === 'admin-area' && isPrivileged && <AdminAreaPage />}

          {tab === 'sobre' && <SobrePage user={user} isOnline={isOnline} />}
        </main>
      </div>

      {toast && (
        <div className="fixed bottom-20 right-4 z-50 rounded-xl border border-[#00C8FF]/35 bg-[#030817] px-4 py-2.5 text-xs font-semibold text-[#E8EDF5] shadow-xl md:bottom-6 animate-fade-in">
          {toast}
        </div>
      )}

      {/* Barra Inferior Touchscreen (Smartphones) */}
      <nav className="fixed bottom-0 left-0 right-0 z-40 flex items-center justify-around border-t border-[#00C8FF]/15 bg-[#030817]/95 px-1 py-2 text-[#E8EDF5] backdrop-blur-md md:hidden">
        {[
          { key: 'inicio' as TabKey, label: 'Início', icon: Home },
          { key: 'novo-pedido' as TabKey, label: 'Vender', icon: PlusCircle },
          { key: 'carteira' as TabKey, label: 'Clientes', icon: Users },
          { key: 'carrinho' as TabKey, label: 'Carrinho', icon: ShoppingCart },
          { key: 'meus-pedidos' as TabKey, label: 'Pedidos', icon: ClipboardList },
        ].map((item) => {
          const Icon = item.icon;
          const active = tab === item.key;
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
              {item.key === 'carrinho' && cart.itens.length > 0 && (
                <span className="absolute right-1 top-0 flex h-4 min-w-4 items-center justify-center rounded-full bg-[#005BFF] px-1 text-[9px] font-bold text-white">
                  {cart.itens.length}
                </span>
              )}
            </button>
          );
        })}
      </nav>
    </div>
  );
}
