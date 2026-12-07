import { useEffect, useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  AlertTriangle,
  ArrowUpDown,
  BadgeCheck,
  Barcode,
  Box,
  CheckCircle2,
  Flame,
  LayoutGrid,
  List,
  Minus,
  PackageCheck,
  Plus,
  Search,
  ShoppingCart,
  Tag,
  UserCheck,
} from 'lucide-react';
import { BarcodeScannerModal } from '@/components/BarcodeScannerModal';
import { CartPanel } from '@/components/CartPanel';
import { Badge, Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { cacheCatalogSnapshot, loadCatalogSnapshot } from '@/lib/indexedDb';
import { formatBRL } from '@/lib/utils';
import type { CartState, FormaPagamento, Produto, UserProfile, VendedorOption } from '@/types/api';

type CatalogViewMode = 'grade' | 'lista';
type ProductSort = 'desc_asc' | 'desc_desc' | 'cod_asc' | 'cod_desc' | 'ean_asc';

const VIEW_PREF_KEY = 'wdtech_catalog_view_mode';

interface ProdutosPageProps {
  mode?: 'catalogo' | 'novo-pedido';
  cart: CartState;
  user: UserProfile;
  vendedores: VendedorOption[];
  pagamentos: FormaPagamento[];
  isOnline: boolean;
  onAddProduct: (produto: Produto, useAtacado: boolean) => void;
  onUpdateCart: (updater: (prev: CartState) => CartState) => void;
  onSelectClientClick: () => void;
  onOpenCartMobile?: () => void;
  onSubmitOrder: (asDraft: boolean) => Promise<void>;
  submitting: boolean;
}

export function ProdutosPage({
  mode = 'catalogo',
  cart,
  user,
  vendedores,
  pagamentos,
  isOnline,
  onAddProduct,
  onUpdateCart,
  onSelectClientClick,
  onOpenCartMobile,
  onSubmitOrder,
  submitting,
}: ProdutosPageProps) {
  const [search, setSearch] = useState('');
  const [debounced, setDebounced] = useState('');
  const [eanFilter, setEanFilter] = useState<string | undefined>(undefined);
  const [onlyPromocao, setOnlyPromocao] = useState(false);
  const [onlyEmEstoque, setOnlyEmEstoque] = useState(false);
  const [selectedGrupo, setSelectedGrupo] = useState<number | undefined>(undefined);
  const [selectedSubgrupo, setSelectedSubgrupo] = useState<number | undefined>(undefined);
  const [sort, setSort] = useState<ProductSort>('desc_asc');
  const [viewMode, setViewMode] = useState<CatalogViewMode>(() => {
    const saved = localStorage.getItem(VIEW_PREF_KEY);
    return saved === 'lista' ? 'lista' : 'grade';
  });
  const [page, setPage] = useState(1);
  const [scannerOpen, setScannerOpen] = useState(false);
  const [offlineProducts, setOfflineProducts] = useState<Produto[]>([]);
  const [gateSellerQuery, setGateSellerQuery] = useState('');
  const [debouncedGateSellerQuery, setDebouncedGateSellerQuery] = useState('');

  useEffect(() => {
    const t = setTimeout(() => setDebouncedGateSellerQuery(gateSellerQuery.trim()), 250);
    return () => clearTimeout(t);
  }, [gateSellerQuery]);

  const gateSellerSearch = useQuery({
    queryKey: ['vendedores-gate', debouncedGateSellerQuery],
    queryFn: () => api.getVendedores(debouncedGateSellerQuery || undefined),
    enabled: mode === 'novo-pedido' && !cart.vendedor && isOnline && debouncedGateSellerQuery.length > 0,
    staleTime: 60_000,
  });

  const gateSellerList = useMemo(() => {
    const src =
      isOnline && debouncedGateSellerQuery.length > 0 && gateSellerSearch.data
        ? gateSellerSearch.data
        : vendedores;
    const q = gateSellerQuery.trim().toLowerCase();
    if (!q) return src;
    return src.filter(
      (v) =>
        String(v.idVen).includes(q) ||
        v.nome.toLowerCase().includes(q) ||
        (v.fantasia ?? '').toLowerCase().includes(q)
    );
  }, [isOnline, debouncedGateSellerQuery, gateSellerSearch.data, vendedores, gateSellerQuery]);

  const requiresSellerBeforeSale = mode === 'novo-pedido' && (!cart.vendedor || cart.vendedor.idVen <= 0);

  const handleViewMode = (next: CatalogViewMode) => {
    setViewMode(next);
    localStorage.setItem(VIEW_PREF_KEY, next);
  };

  useEffect(() => {
    const t = setTimeout(() => {
      setDebounced(search);
      setEanFilter(undefined);
      setPage(1);
    }, 260);
    return () => clearTimeout(t);
  }, [search]);

  const categoriasQuery = useQuery({
    queryKey: ['categorias'],
    queryFn: api.getCategorias,
    enabled: isOnline,
    staleTime: 5 * 60_000,
  });

  const subgruposQuery = useQuery({
    queryKey: ['subgrupos', selectedGrupo],
    queryFn: () => api.getSubgrupos(selectedGrupo),
    enabled: isOnline,
    staleTime: 5 * 60_000,
  });

  const { data, isLoading, isError } = useQuery({
    queryKey: ['produtos', debounced, eanFilter, onlyPromocao, onlyEmEstoque, selectedGrupo, selectedSubgrupo, sort, page],
    queryFn: async () => {
      const res = await api.searchProdutos({
        q: debounced,
        ean: eanFilter,
        onlyPromocao,
        onlyEmEstoque,
        idCategoria: selectedGrupo,
        idSubgrupo: selectedSubgrupo,
        sort,
        page,
        pageSize: viewMode === 'lista' ? 30 : 24,
      });
      if (page === 1 && !debounced && !eanFilter && !selectedGrupo && !selectedSubgrupo && sort === 'desc_asc') {
        cacheCatalogSnapshot('produtos', res.items).catch(() => {});
      }
      return res;
    },
  });

  useEffect(() => {
    if (isError) {
      loadCatalogSnapshot<Produto>('produtos').then(setOfflineProducts).catch(() => {});
    }
  }, [isError]);

  const sortedOffline = useMemo(() => {
    const qLower = debounced.trim().toLowerCase();
    const filtered = offlineProducts.filter((p) => {
      if (onlyEmEstoque && p.estoqueDisponivel <= 0) return false;
      if (onlyPromocao && !p.emPromocao) return false;
      if (eanFilter && p.ean13 !== eanFilter) return false;
      if (qLower) {
        const hit =
          p.descricao.toLowerCase().includes(qLower) ||
          String(p.idProd) === qLower ||
          (p.ean13 || '').toLowerCase().includes(qLower);
        if (!hit) return false;
      }
      return true;
    });
    return [...filtered].sort((a, b) => {
      switch (sort) {
        case 'desc_desc':
          return b.descricao.localeCompare(a.descricao, 'pt-BR');
        case 'cod_asc':
          return a.idProd - b.idProd;
        case 'cod_desc':
          return b.idProd - a.idProd;
        case 'ean_asc':
          return (a.ean13 || 'ZZZZZZZZZZZZZZ').localeCompare(b.ean13 || 'ZZZZZZZZZZZZZZ');
        default:
          return a.descricao.localeCompare(b.descricao, 'pt-BR');
      }
    });
  }, [offlineProducts, debounced, eanFilter, onlyEmEstoque, onlyPromocao, sort]);

  const items = isError ? sortedOffline : data?.items ?? [];
  const pageSize = viewMode === 'lista' ? 30 : 24;
  const cartTotal = cart.itens.reduce(
    (acc, i) => acc + i.precoUnitario * i.quantidade * (1 - i.descontoPct / 100),
    0
  );

  const decrementProduct = (idProd: number) => {
    onUpdateCart((prev) => ({
      ...prev,
      itens: prev.itens
        .map((x) => (x.idProd === idProd ? { ...x, quantidade: Math.max(0, x.quantidade - 1) } : x))
        .filter((x) => x.quantidade > 0),
    }));
  };

  return (
    <div className="space-y-4 animate-fade-in">
      {mode === 'novo-pedido' && requiresSellerBeforeSale && (
        <Card className="p-4 border-amber-500/40 bg-amber-500/5 space-y-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="flex items-center gap-2">
              <AlertTriangle className="h-4 w-4 text-amber-400 shrink-0" />
              <div>
                <h3 className="text-sm font-bold text-amber-200">
                  Identifique o Vendedor Ativo do Nereus antes de iniciar a venda
                </h3>
                <p className="text-xs text-[var(--text-muted)]">
                  Pesquise pelo código ou nome entre todos os vendedores ativos autorizados no cadastro do Nereus.
                </p>
              </div>
            </div>
            <Badge tone="amber">{gateSellerList.length} vendedor(es)</Badge>
          </div>

          {vendedores.length === 0 ? (
            <div className="rounded-xl border border-rose-500/30 bg-rose-500/10 p-3 text-xs text-rose-300">
              Usuário sem vendedor ativo vinculado no Nereus. Solicite a regularização ao administrador.
            </div>
          ) : (
            <>
              <div className="relative">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
                <Input
                  placeholder="Pesquisar vendedor autorizado por nome ou código..."
                  value={gateSellerQuery}
                  onChange={(e) => setGateSellerQuery(e.target.value)}
                  className="pl-9 h-10"
                />
              </div>
              <div className="grid grid-cols-1 gap-1.5 sm:grid-cols-2 lg:grid-cols-3 max-h-56 overflow-y-auto pr-1">
                {gateSellerList.map((v) => {
                  const displayName = v.fantasia?.trim() || v.nome;
                  return (
                    <button
                      key={v.idVen}
                      type="button"
                      onClick={() => {
                        onUpdateCart((prev) => ({
                          ...prev,
                          vendedor: { idVen: v.idVen, nome: displayName },
                        }));
                        setGateSellerQuery('');
                      }}
                      className="flex items-center justify-between gap-2 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-3 py-2 text-left text-xs hover:border-[#00C8FF]/50 hover:bg-[#005BFF]/10 transition-all cursor-pointer"
                    >
                      <span className="truncate font-semibold">
                        <span className="font-mono text-[11px] text-[#00C8FF] mr-1.5">#{v.idVen}</span>
                        {displayName}
                      </span>
                      <BadgeCheck className="h-3.5 w-3.5 shrink-0 text-emerald-400 opacity-75" />
                    </button>
                  );
                })}
              </div>
            </>
          )}
        </Card>
      )}

      {mode === 'novo-pedido' && (
        <Card className="p-3.5 border-[#00C8FF]/20">
          <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
            <div className="flex flex-wrap items-center gap-2">
              <button
                type="button"
                onClick={onSelectClientClick}
                className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-semibold cursor-pointer ${
                  cart.cliente
                    ? 'bg-emerald-500/15 text-emerald-400 border border-emerald-500/30'
                    : 'bg-[#005BFF]/20 text-[#00C8FF] border border-[#00C8FF]/35'
                }`}
              >
                {cart.cliente ? <CheckCircle2 className="h-3.5 w-3.5" /> : <UserCheck className="h-3.5 w-3.5" />}
                1. {cart.cliente ? cart.cliente.fantasia || cart.cliente.razao : 'Selecionar Cliente'}
              </button>
              <span className="text-[var(--text-muted)]">→</span>
              <span
                className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-semibold ${
                  cart.itens.length > 0
                    ? 'bg-emerald-500/15 text-emerald-400 border border-emerald-500/30'
                    : 'bg-[var(--bg-elevated)] text-[var(--text-muted)]'
                }`}
              >
                2. Produtos ({cart.itens.length})
              </span>
              <span className="text-[var(--text-muted)]">→</span>
              <span
                className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-semibold ${
                  cart.idPgto
                    ? 'bg-emerald-500/15 text-emerald-400 border border-emerald-500/30'
                    : 'bg-[var(--bg-elevated)] text-[var(--text-muted)]'
                }`}
              >
                3. Pagamento & Desconto
              </span>
              <span className="text-[var(--text-muted)]">→</span>
              <span className="inline-flex items-center gap-1.5 rounded-full bg-[var(--bg-elevated)] px-3 py-1 font-semibold text-[var(--text-muted)]">
                4. Revisão & Confirmar
              </span>
            </div>

            {onOpenCartMobile && (
              <Button size="sm" variant="primary" className="lg:hidden" onClick={onOpenCartMobile}>
                <ShoppingCart className="h-3.5 w-3.5" />
                Revisar ({formatBRL(cartTotal)})
              </Button>
            )}
          </div>
        </Card>
      )}

      <div className="grid grid-cols-1 gap-5 lg:grid-cols-[1fr_390px] xl:grid-cols-[1fr_420px]">
        <div className="space-y-4 min-w-0">
          <Card className="p-4 space-y-3">
            {/* Linha 1: Pesquisa + Leitor + Alternar Lista/Grade */}
            <div className="flex flex-col gap-2.5 sm:flex-row sm:items-center">
              <div className="relative flex-1">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
                <Input
                  placeholder="Pesquisar por descrição, código ou EAN-13..."
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  className="pl-9 h-10"
                />
              </div>
              <div className="flex items-center gap-2">
                <Button variant="primary" size="md" onClick={() => setScannerOpen(true)}>
                  <Barcode className="h-4 w-4" />
                  Ler Barras
                </Button>
                <div className="inline-flex rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/60 p-0.5">
                  <button
                    type="button"
                    onClick={() => handleViewMode('lista')}
                    className={`inline-flex items-center gap-1 rounded-lg px-2.5 py-1.5 text-xs font-semibold cursor-pointer ${
                      viewMode === 'lista' ? 'bg-[#005BFF] text-white' : 'text-[var(--text-muted)]'
                    }`}
                    title="Lista compacta"
                  >
                    <List className="h-3.5 w-3.5" />
                    Lista
                  </button>
                  <button
                    type="button"
                    onClick={() => handleViewMode('grade')}
                    className={`inline-flex items-center gap-1 rounded-lg px-2.5 py-1.5 text-xs font-semibold cursor-pointer ${
                      viewMode === 'grade' ? 'bg-[#005BFF] text-white' : 'text-[var(--text-muted)]'
                    }`}
                    title="Grade"
                  >
                    <LayoutGrid className="h-3.5 w-3.5" />
                    Grade
                  </button>
                </div>
              </div>
            </div>

            {/* Linha 2: Ordenação + Grupo + Subgrupo + Filtros */}
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-3">
              <div className="flex items-center gap-1.5">
                <ArrowUpDown className="h-3.5 w-3.5 shrink-0 text-[#00C8FF]" />
                <select
                  value={sort}
                  onChange={(e) => {
                    setSort(e.target.value as ProductSort);
                    setPage(1);
                  }}
                  className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2.5 text-xs text-[var(--text-primary)]"
                >
                  <option value="desc_asc">Descrição A–Z</option>
                  <option value="desc_desc">Descrição Z–A</option>
                  <option value="cod_asc">Código Crescente</option>
                  <option value="cod_desc">Código Decrescente</option>
                  <option value="ean_asc">Código de Barras (EAN)</option>
                </select>
              </div>

              <select
                value={selectedGrupo ?? ''}
                onChange={(e) => {
                  const val = Number(e.target.value) || undefined;
                  setSelectedGrupo(val);
                  setSelectedSubgrupo(undefined);
                  setPage(1);
                }}
                className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2.5 text-xs text-[var(--text-primary)]"
              >
                <option value="">Todos os Grupos</option>
                {(categoriasQuery.data ?? []).map((cat) => (
                  <option key={cat.idCategoria} value={cat.idCategoria}>
                    {cat.nome} ({cat.totalProdutos})
                  </option>
                ))}
              </select>

              <select
                value={selectedSubgrupo ?? ''}
                onChange={(e) => {
                  setSelectedSubgrupo(Number(e.target.value) || undefined);
                  setPage(1);
                }}
                className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2.5 text-xs text-[var(--text-primary)]"
              >
                <option value="">Todos os Subgrupos</option>
                {(subgruposQuery.data ?? []).map((sg) => (
                  <option key={sg.idCategoria} value={sg.idCategoria}>
                    {sg.nome} ({sg.totalProdutos})
                  </option>
                ))}
              </select>
            </div>

            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex flex-wrap items-center gap-2">
                <Button
                  size="sm"
                  variant={onlyEmEstoque ? 'primary' : 'secondary'}
                  onClick={() => {
                    setOnlyEmEstoque((v) => !v);
                    setPage(1);
                  }}
                >
                  <PackageCheck className="h-3.5 w-3.5" />
                  Apenas com Estoque
                </Button>
                <Button
                  size="sm"
                  variant={onlyPromocao ? 'primary' : 'secondary'}
                  onClick={() => {
                    setOnlyPromocao((v) => !v);
                    setPage(1);
                  }}
                >
                  <Flame className="h-3.5 w-3.5" />
                  Promoções
                </Button>
                {eanFilter && (
                  <Badge tone="blue" className="cursor-pointer" onClick={() => setEanFilter(undefined)}>
                    EAN: {eanFilter} ×
                  </Badge>
                )}
              </div>
              {data && (
                <span className="text-xs text-[var(--text-muted)]">
                  {data.totalCount.toLocaleString('pt-BR')} produto(s) ativos
                </span>
              )}
            </div>
          </Card>

          {isLoading ? (
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
              {Array.from({ length: 6 }).map((_, i) => (
                <Card key={i} className="h-40 animate-pulse bg-[var(--bg-elevated)]/40" />
              ))}
            </div>
          ) : items.length === 0 ? (
            <Card className="p-10 text-center text-sm text-[var(--text-muted)]">
              Nenhum produto encontrado para os filtros selecionados.
            </Card>
          ) : viewMode === 'lista' ? (
            /* VISUALIZAÇÃO EM LISTA COMPACTA */
            <Card className="divide-y divide-[var(--border-subtle)] overflow-hidden">
              {items.map((prod) => {
                const inCart = cart.itens.find((i) => i.idProd === prod.idProd);
                const precoEfetivo = prod.precoPromocional ?? prod.precoVarejo;
                return (
                  <div
                    key={prod.idProd}
                    className={`flex flex-wrap items-center justify-between gap-3 px-4 py-2.5 transition-colors ${
                      inCart ? 'bg-[#005BFF]/8' : 'hover:bg-[var(--bg-elevated)]/40'
                    }`}
                  >
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="font-mono text-[11px] font-bold text-[#00C8FF]">#{prod.idProd}</span>
                        <p className="truncate text-sm font-bold">{prod.descricao}</p>
                        {prod.emPromocao && <Badge tone="amber">Promo</Badge>}
                      </div>
                      <div className="mt-0.5 flex flex-wrap items-center gap-2 text-[11px] text-[var(--text-muted)]">
                        {prod.ean13 && <span className="font-mono">EAN: {prod.ean13}</span>}
                        {prod.categoria && <span>• {prod.categoria}</span>}
                        <span className={prod.estoqueDisponivel > 0 ? 'text-emerald-400 font-semibold' : 'text-amber-400 font-semibold'}>
                          • Estoque: {prod.estoqueDisponivel.toLocaleString('pt-BR')} {prod.unidade}
                        </span>
                      </div>
                    </div>

                    <div className="flex items-center gap-3 shrink-0">
                      <div className="text-right">
                        <p className="text-sm font-extrabold text-[#00C8FF]">
                          {formatBRL(precoEfetivo)}
                          <span className="ml-0.5 text-[10px] font-normal text-[var(--text-muted)]">/{prod.unidade}</span>
                        </p>
                        {prod.precoAtacado && prod.precoAtacado < precoEfetivo && (
                          <p className="text-[10px] font-semibold text-emerald-400">
                            Atac: {formatBRL(prod.precoAtacado)}
                          </p>
                        )}
                      </div>

                      {inCart ? (
                        <div className="flex items-center gap-1 rounded-xl border border-[#00C8FF]/35 bg-[#005BFF]/10 p-1">
                          <button
                            type="button"
                            onClick={() => decrementProduct(prod.idProd)}
                            className="flex h-7 w-7 items-center justify-center rounded-lg bg-[var(--bg-surface)] cursor-pointer"
                          >
                            <Minus className="h-3.5 w-3.5" />
                          </button>
                          <span className="min-w-7 text-center text-xs font-extrabold">{inCart.quantidade}</span>
                          <button
                            type="button"
                            onClick={() => onAddProduct(prod, inCart.usaAtacado)}
                            className="flex h-7 w-7 items-center justify-center rounded-lg bg-[#005BFF] text-white cursor-pointer"
                          >
                            <Plus className="h-3.5 w-3.5" />
                          </button>
                        </div>
                      ) : (
                        <Button size="sm" variant="primary" onClick={() => onAddProduct(prod, false)}>
                          <Plus className="h-3.5 w-3.5" />
                          Incluir
                        </Button>
                      )}
                    </div>
                  </div>
                );
              })}
            </Card>
          ) : (
            /* VISUALIZAÇÃO EM GRADE */
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
              {items.map((prod) => {
                const inCart = cart.itens.find((i) => i.idProd === prod.idProd);
                const precoEfetivo = prod.precoPromocional ?? prod.precoVarejo;
                return (
                  <Card
                    key={prod.idProd}
                    className={`flex flex-col justify-between p-4 transition-all ${
                      inCart ? 'border-[#00C8FF]/55 ring-1 ring-[#00C8FF]/25' : 'hover:border-[#00C8FF]/40'
                    }`}
                  >
                    <div>
                      <div className="flex items-start justify-between gap-2">
                        <span className="text-[11px] font-mono text-[var(--text-muted)]">
                          #{prod.idProd} {prod.ean13 ? `• ${prod.ean13}` : ''}
                        </span>
                        <Badge tone={prod.estoqueDisponivel > 0 ? 'emerald' : 'amber'}>
                          <Box className="h-3 w-3" />
                          {prod.estoqueDisponivel.toLocaleString('pt-BR')} {prod.unidade}
                        </Badge>
                      </div>

                      <h3 className="mt-2 line-clamp-2 text-sm font-bold leading-snug">{prod.descricao}</h3>

                      <div className="mt-2 flex flex-wrap gap-1.5">
                        {prod.categoria && <Badge tone="slate">{prod.categoria}</Badge>}
                        {prod.emPromocao && (
                          <Badge tone="amber">
                            <Flame className="h-3 w-3" /> Promoção
                          </Badge>
                        )}
                        {prod.descontoMaximoPct > 0 && (
                          <Badge tone="blue">
                            <Tag className="h-3 w-3" /> Desc. máx {prod.descontoMaximoPct}%
                          </Badge>
                        )}
                      </div>
                    </div>

                    <div className="mt-4 space-y-2.5 border-t border-[var(--border-subtle)] pt-3">
                      <div className="flex items-baseline justify-between">
                        <div>
                          {prod.emPromocao && (
                            <span className="mr-1.5 text-xs line-through text-[var(--text-muted)]">
                              {formatBRL(prod.precoVarejo)}
                            </span>
                          )}
                          <span className="text-lg font-extrabold text-[#00C8FF]">
                            {formatBRL(precoEfetivo)}
                          </span>
                          <span className="ml-1 text-[11px] text-[var(--text-muted)]">/{prod.unidade}</span>
                        </div>
                        {prod.precoAtacado && prod.precoAtacado < precoEfetivo && (
                          <span className="text-[11px] font-semibold text-emerald-400">
                            Atac: {formatBRL(prod.precoAtacado)}
                          </span>
                        )}
                      </div>

                      {inCart ? (
                        <div className="flex items-center justify-between gap-2 rounded-xl border border-[#00C8FF]/35 bg-[#005BFF]/10 p-1.5">
                          <button
                            type="button"
                            onClick={() => decrementProduct(prod.idProd)}
                            className="flex h-8 w-8 items-center justify-center rounded-lg bg-[var(--bg-surface)] hover:bg-[var(--bg-elevated)] cursor-pointer"
                          >
                            <Minus className="h-4 w-4" />
                          </button>
                          <span className="text-sm font-extrabold">
                            {inCart.quantidade} {prod.unidade}
                          </span>
                          <button
                            type="button"
                            onClick={() => onAddProduct(prod, inCart.usaAtacado)}
                            className="flex h-8 w-8 items-center justify-center rounded-lg bg-[#005BFF] text-white hover:brightness-110 cursor-pointer"
                          >
                            <Plus className="h-4 w-4" />
                          </button>
                        </div>
                      ) : (
                        <div className="flex gap-2">
                          <Button
                            size="sm"
                            variant="primary"
                            className="flex-1 h-9"
                            onClick={() => onAddProduct(prod, false)}
                          >
                            <Plus className="h-3.5 w-3.5" />
                            Incluir
                          </Button>
                          {prod.precoAtacado && prod.precoAtacado > 0 && (
                            <Button
                              size="sm"
                              variant="secondary"
                              className="h-9"
                              onClick={() => onAddProduct(prod, true)}
                            >
                              Atacado
                            </Button>
                          )}
                        </div>
                      )}
                    </div>
                  </Card>
                );
              })}
            </div>
          )}

          {data && data.totalCount > pageSize && (
            <div className="flex items-center justify-between">
              <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                Anterior
              </Button>
              <span className="text-xs text-[var(--text-muted)]">
                Página {page} de {Math.ceil(data.totalCount / pageSize)}
              </span>
              <Button
                variant="secondary"
                size="sm"
                disabled={page * pageSize >= data.totalCount}
                onClick={() => setPage((p) => p + 1)}
              >
                Próxima
              </Button>
            </div>
          )}
        </div>

        <div className="hidden lg:block lg:sticky lg:top-20 lg:h-[calc(100vh-6.5rem)]">
          <CartPanel
            cart={cart}
            user={user}
            vendedores={vendedores}
            pagamentos={pagamentos}
            isOnline={isOnline}
            onUpdateCart={onUpdateCart}
            onSelectClientClick={onSelectClientClick}
            onSubmitOrder={onSubmitOrder}
            submitting={submitting}
          />
        </div>

        <BarcodeScannerModal
          open={scannerOpen}
          onClose={() => setScannerOpen(false)}
          onDetected={(code) => {
            setEanFilter(code);
            setSearch(code);
            setPage(1);
          }}
        />
      </div>
    </div>
  );
}
