import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Activity,
  Download,
  Info,
  LayoutDashboard,
  LogOut,
  Moon,
  Package,
  RefreshCw,
  Settings,
  ShoppingCart,
  Sun,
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
} from '@/lib/indexedDb';
import { generateUuid } from '@/lib/utils';
import { AdminConfigPage } from '@/pages/AdminConfigPage';
import { ClientesPage } from '@/pages/ClientesPage';
import { DashboardPage } from '@/pages/DashboardPage';
import { IntegracoesMonitorPage } from '@/pages/IntegracoesMonitorPage';
import { LoginPage } from '@/pages/LoginPage';
import { ProdutosPage } from '@/pages/ProdutosPage';
import { SincronizacaoPage } from '@/pages/SincronizacaoPage';
import { SobrePage } from '@/pages/SobrePage';
import type { CartState, Cliente, FormaPagamento, LocalOrder, Produto, UserProfile } from '@/types/api';

type TabKey = 'dashboard' | 'produtos' | 'clientes' | 'carrinho' | 'sincronizacao' | 'monitor' | 'admin' | 'sobre';

function createEmptyCart(): CartState {
  return {
    operationUuid: generateUuid(),
    cliente: null,
    tipo: 'PEDIDO',
    idPgto: null,
    pgtoDescricao: '',
    parcelas: 1,
    observacoes: '',
    itens: [],
  };
}

export default function App() {
  const qc = useQueryClient();
  const [user, setUser] = useState<UserProfile | null>(() => (getStoredToken() ? getStoredUser() : null));
  const [tab, setTab] = useState<TabKey>('dashboard');
  const [darkMode, setDarkMode] = useState(true);
  const [isOnline, setIsOnline] = useState(() => navigator.onLine);
  const [cart, setCart] = useState<CartState>(() => createEmptyCart());
  const [submitting, setSubmitting] = useState(false);
  const [toast, setToast] = useState<string | null>(null);
  const [offlinePgtos, setOfflinePgtos] = useState<FormaPagamento[]>([]);
  const [installPrompt, setInstallPrompt] = useState<{ prompt: () => Promise<void> } | null>(null);
  const [showSplash, setShowSplash] = useState(true);
  const [sessionNotice, setSessionNotice] = useState<string | null>(null);

  useEffect(() => {
    const t = setTimeout(() => setShowSplash(false), 650);
    return () => clearTimeout(t);
  }, []);

  // Redireciona automaticamente ao login se o JWT expirar ou for invalidado pelo servidor
  useEffect(() => {
    const onExpired = (e: Event) => {
      const detail = (e as CustomEvent<string>).detail;
      clearSession();
      setUser(null);
      setSessionNotice(detail || 'Sua sessão no aplicativo expirou. Faça login novamente.');
    };
    window.addEventListener('wdtech:session-expired', onExpired);
    return () => window.removeEventListener('wdtech:session-expired', onExpired);
  }, []);

  // Valida sessão restaurada do localStorage ao iniciar online
  useEffect(() => {
    if (!user || !isOnline) return;
    api.me().catch(() => {
      // Se retornar 401, o evento wdtech:session-expired já limpa a sessão e exibe o aviso
    });
  }, [user, isOnline]);

  useEffect(() => {
    const handler = (e: Event) => {
      e.preventDefault();
      setInstallPrompt(e as unknown as { prompt: () => Promise<void> });
    };
    window.addEventListener('beforeinstallprompt', handler);
    return () => window.removeEventListener('beforeinstallprompt', handler);
  }, []);

  // Tema claro/escuro
  useEffect(() => {
    document.documentElement.classList.toggle('dark', darkMode);
  }, [darkMode]);

  // Monitoramento online/offline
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

  // Restaura carrinho persistente do IndexedDB
  useEffect(() => {
    loadCartFromIdb()
      .then((saved) => {
        if (saved && saved.operationUuid) setCart(saved);
      })
      .catch(() => {});
  }, []);

  const updateCart = (updater: (prev: CartState) => CartState) => {
    setCart((prev) => {
      const next = updater(prev);
      saveCartToIdb(next).catch(() => {});
      return next;
    });
  };

  const showToast = (message: string) => {
    setToast(message);
    setTimeout(() => setToast((cur) => (cur === message ? null : cur)), 4500);
  };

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

  const pagamentos = pgtosQuery.data ?? offlinePgtos;

  const handleAddProduct = (prod: Produto, useAtacado: boolean) => {
    const preco = useAtacado && prod.precoAtacado
      ? prod.precoAtacado
      : (prod.precoPromocional ?? prod.precoVarejo);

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
    showToast(`${prod.descricao} adicionado ao carrinho.`);
  };

  const handleSelectClient = (cli: Cliente) => {
    updateCart((prev) => ({ ...prev, cliente: cli }));
    showToast(`Cliente ${cli.razao} selecionado.`);
    setTab('produtos');
  };

  const handleSubmitOrder = async (asDraft: boolean) => {
    if (!user || !cart.cliente || cart.itens.length === 0) return;
    setSubmitting(true);

    const subtotal = cart.itens.reduce((acc, i) => acc + i.precoUnitario * i.quantidade, 0);
    const vrDesconto = cart.itens.reduce(
      (acc, i) => acc + i.precoUnitario * i.quantidade * (i.descontoPct / 100),
      0
    );
    const vrTotal = Math.max(0, subtotal - vrDesconto);

    const payload = {
      operationUuid: cart.operationUuid,
      idCli: cart.cliente.idCli,
      clienteNome: cart.cliente.razao,
      tipo: cart.tipo,
      idPgto: cart.idPgto,
      pgtoDescricao: cart.pgtoDescricao,
      parcelas: cart.parcelas,
      observacoes: cart.observacoes,
      salvarComoRascunho: asDraft,
      gerenteAprovador: cart.gerenteAprovador,
      motivoLiberacaoDesconto: cart.motivoLiberacaoDesconto,
      itens: cart.itens,
    };

    try {
      if (isOnline) {
        const res = await api.salvarPedido(payload);
        showToast(
          res.wasDuplicate
            ? 'Duplicidade prevenida por UUID: pedido já estava registrado.'
            : `${cart.tipo} salvo na fila local (${res.order.status.toUpperCase()}).`
        );
        qc.invalidateQueries({ queryKey: ['local-orders'] });
        qc.invalidateQueries({ queryKey: ['dashboard'] });
      } else {
        throw new Error('offline');
      }
    } catch {
      const offlineOrder: LocalOrder = {
        operationUuid: cart.operationUuid,
        idEmp: user.idEmp,
        idVen: user.idVen,
        idCli: cart.cliente.idCli,
        clienteNome: cart.cliente.razao,
        tipo: cart.tipo,
        status: asDraft ? 'rascunho' : 'pendente',
        idPgto: cart.idPgto,
        pgtoDescricao: cart.pgtoDescricao,
        parcelas: cart.parcelas,
        observacoes: cart.observacoes,
        subtotal,
        vrDesconto,
        perDesconto: subtotal > 0 ? Number(((vrDesconto / subtotal) * 100).toFixed(2)) : 0,
        vrTotal,
        itens: cart.itens,
        erpIntegrado: false,
        erpMensagem: 'Salvo no IndexedDB (modo offline). Aguardando reconexão para envio ao servidor local.',
        createdAtUtc: new Date().toISOString(),
        updatedAtUtc: new Date().toISOString(),
        offlineOnly: true,
      };
      await saveOfflineOrder(offlineOrder);
      showToast('Sem conexão: pedido salvo com segurança no IndexedDB (fila offline).');
    } finally {
      setSubmitting(false);
      if (!asDraft) {
        const fresh = createEmptyCart();
        setCart(fresh);
        saveCartToIdb(fresh).catch(() => {});
        setTab('sincronizacao');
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
  const navItems: { key: TabKey; label: string; icon: typeof LayoutDashboard; mobileOnly?: boolean; adminOnly?: boolean }[] = [
    { key: 'dashboard', label: 'Dashboard', icon: LayoutDashboard },
    { key: 'produtos', label: 'Catálogo', icon: Package },
    { key: 'clientes', label: 'Clientes', icon: Users },
    { key: 'carrinho', label: 'Carrinho', icon: ShoppingCart, mobileOnly: true },
    { key: 'sincronizacao', label: 'Fila / Sync', icon: RefreshCw },
    { key: 'monitor', label: 'Monitor Nereus', icon: Activity, adminOnly: true },
    { key: 'admin', label: 'Config. ANSG', icon: Settings, adminOnly: true },
    { key: 'sobre', label: 'Sobre', icon: Info },
  ];

  return (
    <div className="flex min-h-screen flex-col md:flex-row">
      {/* Sidebar Desktop / Tablet */}
      <aside className="hidden md:flex md:w-64 md:flex-col md:border-r md:border-[#00C8FF]/15 bg-[#030817] text-[#E8EDF5] shrink-0">
        <div className="flex items-center gap-3 border-b border-white/10 px-4 py-4">
          <BrandLogo size="sm" priority />
          <div className="min-w-0">
            <p className="text-xs font-extrabold tracking-[0.2em] text-[#00C8FF]">WDTECH</p>
            <p className="text-sm font-bold leading-tight text-[#E8EDF5]">Força de Vendas</p>
            <p className="truncate text-[10px] text-[#E8EDF5]/65">A tecnologia em suas mãos.</p>
          </div>
        </div>

        <nav className="flex-1 space-y-1 p-3">
          {navItems
            .filter((n) => !n.mobileOnly && (!n.adminOnly || isPrivileged))
            .map((item) => {
              const Icon = item.icon;
              const active = tab === item.key;
              return (
                <button
                  key={item.key}
                  type="button"
                  onClick={() => setTab(item.key)}
                  className={`flex w-full items-center gap-3 rounded-xl px-3.5 py-2.5 text-sm font-semibold transition-all cursor-pointer ${
                    active
                      ? 'bg-gradient-to-r from-[#005BFF] to-[#00C8FF] text-white shadow-md shadow-[#005BFF]/25'
                      : 'text-[#E8EDF5]/75 hover:bg-white/10 hover:text-white'
                  }`}
                >
                  <Icon className="h-4 w-4" />
                  <span>{item.label}</span>
                </button>
              );
            })}
        </nav>

        <div className="border-t border-white/10 p-4 text-xs">
          <p className="font-bold text-[#E8EDF5]">{user.nome}</p>
          <p className="text-[#E8EDF5]/65">
            {user.role} • Emp #{user.idEmp} • Ven #{user.idVen}
          </p>
          <Button
            variant="ghost"
            size="sm"
            className="mt-3 w-full justify-start text-rose-300 hover:bg-rose-500/15 hover:text-rose-200"
            onClick={() => {
              clearSession();
              setUser(null);
            }}
          >
            <LogOut className="h-4 w-4" />
            Sair
          </Button>
        </div>
      </aside>

      {/* Conteúdo Principal */}
      <div className="flex flex-1 flex-col min-w-0">
        {/* Topbar */}
        <header className="sticky top-0 z-30 flex h-16 items-center justify-between border-b border-[var(--border-subtle)] bg-[var(--bg-surface)]/92 px-4 backdrop-blur-md">
          <div className="flex items-center gap-2.5">
            <BrandLogo size="xs" priority className="md:hidden" />
            <div>
              <h1 className="text-sm font-extrabold sm:text-base">
                {navItems.find((n) => n.key === tab)?.label ?? 'WDTECH Força de Vendas'}
              </h1>
              <p className="hidden text-[11px] text-[var(--text-muted)] sm:block">
                WDTECH Força de Vendas — A tecnologia em suas mãos.
              </p>
            </div>
          </div>

          <div className="flex items-center gap-2">
            {installPrompt && (
              <Button
                size="sm"
                variant="primary"
                onClick={async () => {
                  await installPrompt.prompt();
                  setInstallPrompt(null);
                }}
              >
                <Download className="h-3.5 w-3.5" />
                Instalar PWA
              </Button>
            )}
            <Badge tone={isOnline ? 'emerald' : 'amber'}>
              {isOnline ? <Wifi className="h-3 w-3" /> : <WifiOff className="h-3 w-3" />}
              {isOnline ? 'Online' : 'Offline'}
            </Badge>
            <Button
              variant="secondary"
              size="icon"
              onClick={() => setTab('sobre')}
              aria-label="Sobre o aplicativo"
              title="Sobre o aplicativo"
            >
              <Info className="h-4 w-4 text-[#00C8FF]" />
            </Button>
            <Button
              variant="secondary"
              size="icon"
              onClick={() => setDarkMode((d) => !d)}
              aria-label="Alternar tema claro/escuro"
            >
              {darkMode ? <Sun className="h-4 w-4 text-amber-400" /> : <Moon className="h-4 w-4 text-[#005BFF]" />}
            </Button>
          </div>
        </header>

        {toast && (
          <div className="fixed bottom-20 right-4 z-50 rounded-xl border border-[#00C8FF]/35 bg-[#030817] px-4 py-2.5 text-xs font-semibold text-[#E8EDF5] shadow-xl md:bottom-6 animate-fade-in">
            {toast}
          </div>
        )}

        <main className="flex-1 p-4 pb-24 md:p-6 md:pb-6">
          {tab === 'dashboard' && <DashboardPage />}
          {tab === 'produtos' && (
            <ProdutosPage
              cart={cart}
              user={user}
              pagamentos={pagamentos}
              isOnline={isOnline}
              onAddProduct={handleAddProduct}
              onUpdateCart={updateCart}
              onSelectClientClick={() => setTab('clientes')}
              onSubmitOrder={handleSubmitOrder}
              submitting={submitting}
            />
          )}
          {tab === 'clientes' && (
            <ClientesPage selectedClientId={cart.cliente?.idCli} onSelectClient={handleSelectClient} />
          )}
          {tab === 'carrinho' && (
            <CartPanel
              cart={cart}
              user={user}
              pagamentos={pagamentos}
              isOnline={isOnline}
              onUpdateCart={updateCart}
              onSelectClientClick={() => setTab('clientes')}
              onSubmitOrder={handleSubmitOrder}
              submitting={submitting}
            />
          )}
          {tab === 'sincronizacao' && <SincronizacaoPage isOnline={isOnline} />}
          {tab === 'monitor' && isPrivileged && <IntegracoesMonitorPage />}
          {tab === 'admin' && isPrivileged && <AdminConfigPage />}
          {tab === 'sobre' && <SobrePage user={user} isOnline={isOnline} />}
        </main>
      </div>

      {/* Bottom Navigation Mobile */}
      <nav className="fixed bottom-0 left-0 right-0 z-40 flex items-center justify-around border-t border-[var(--border-subtle)] bg-[var(--bg-surface)]/95 px-2 py-2 backdrop-blur-md md:hidden">
        {navItems
          .filter((n) => !n.adminOnly || isPrivileged)
          .slice(0, 5)
          .map((item) => {
            const Icon = item.icon;
            const active = tab === item.key;
            return (
              <button
                key={item.key}
                type="button"
                onClick={() => setTab(item.key)}
                className={`relative flex flex-col items-center gap-0.5 rounded-xl px-2.5 py-1 text-[10px] font-semibold ${
                  active ? 'text-sky-400' : 'text-[var(--text-muted)]'
                }`}
              >
                <Icon className="h-5 w-5" />
                <span>{item.label}</span>
                {item.key === 'carrinho' && cart.itens.length > 0 && (
                  <span className="absolute right-1 top-0 flex h-4 min-w-4 items-center justify-center rounded-full bg-sky-500 px-1 text-[9px] font-bold text-white">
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
