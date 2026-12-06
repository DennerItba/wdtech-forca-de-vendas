import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  Barcode,
  Box,
  CheckCircle2,
  Flame,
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
import type { CartState, FormaPagamento, Produto, UserProfile } from '@/types/api';

interface ProdutosPageProps {
  mode?: 'catalogo' | 'novo-pedido';
  cart: CartState;
  user: UserProfile;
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
  const [onlyEmEstoque, setOnlyEmEstoque] = useState(true);
  const [selectedCat, setSelectedCat] = useState<number | undefined>(undefined);
  const [page, setPage] = useState(1);
  const [scannerOpen, setScannerOpen] = useState(false);
  const [offlineProducts, setOfflineProducts] = useState<Produto[]>([]);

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

  const { data, isLoading, isError } = useQuery({
    queryKey: ['produtos', debounced, eanFilter, onlyPromocao, onlyEmEstoque, selectedCat, page],
    queryFn: async () => {
      const res = await api.searchProdutos({
        q: debounced,
        ean: eanFilter,
        onlyPromocao,
        onlyEmEstoque,
        idCategoria: selectedCat,
        page,
        pageSize: 24,
      });
      if (page === 1 && !debounced && !eanFilter && !selectedCat) {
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

  const items = isError ? offlineProducts : data?.items ?? [];
  const cartTotal = cart.itens.reduce(
    (acc, i) => acc + i.precoUnitario * i.quantidade * (1 - i.descontoPct / 100),
    0
  );

  // Etapas do fluxo guiado de venda
  const stepClientDone = !!cart.cliente;
  const stepProductsDone = cart.itens.length > 0;
  const stepPgtoDone = !!cart.idPgto;

  return (
    <div className="space-y-4 animate-fade-in">
      {mode === 'novo-pedido' && (
        <Card className="p-3.5 border-[#00C8FF]/20">
          <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
            <div className="flex flex-wrap items-center gap-2">
              <button
                type="button"
                onClick={onSelectClientClick}
                className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-semibold cursor-pointer ${
                  stepClientDone
                    ? 'bg-emerald-500/15 text-emerald-400 border border-emerald-500/30'
                    : 'bg-[#005BFF]/20 text-[#00C8FF] border border-[#00C8FF]/35'
                }`}
              >
                {stepClientDone ? <CheckCircle2 className="h-3.5 w-3.5" /> : <UserCheck className="h-3.5 w-3.5" />}
                1. {cart.cliente ? cart.cliente.fantasia || cart.cliente.razao : 'Selecionar Cliente'}
              </button>
              <span className="text-[var(--text-muted)]">→</span>
              <span
                className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-semibold ${
                  stepProductsDone
                    ? 'bg-emerald-500/15 text-emerald-400 border border-emerald-500/30'
                    : 'bg-[var(--bg-elevated)] text-[var(--text-muted)]'
                }`}
              >
                2. Produtos ({cart.itens.length})
              </span>
              <span className="text-[var(--text-muted)]">→</span>
              <span
                className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 font-semibold ${
                  stepPgtoDone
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
        {/* Catálogo Comercial */}
        <div className="space-y-4 min-w-0">
          <Card className="p-4">
            <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
              <div className="relative flex-1">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
                <Input
                  placeholder="Buscar produto por descrição, código, referência ou código de barras..."
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  className="pl-9 h-11"
                />
              </div>
              <Button variant="primary" size="md" onClick={() => setScannerOpen(true)}>
                <Barcode className="h-4 w-4" />
                Ler Barras
              </Button>
            </div>

            {/* Filtros rápidos + Categorias reais */}
            <div className="mt-3 flex flex-wrap items-center justify-between gap-2">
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
                  Em Estoque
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
                  {data.totalCount.toLocaleString('pt-BR')} produto(s)
                </span>
              )}
            </div>

            {categoriasQuery.data && categoriasQuery.data.length > 0 && (
              <div className="mt-3 flex gap-1.5 overflow-x-auto pb-1">
                <button
                  type="button"
                  onClick={() => {
                    setSelectedCat(undefined);
                    setPage(1);
                  }}
                  className={`shrink-0 rounded-full px-3 py-1 text-xs font-semibold transition-all cursor-pointer ${
                    selectedCat === undefined
                      ? 'bg-[#005BFF] text-white'
                      : 'bg-[var(--bg-elevated)] text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                  }`}
                >
                  Todas Categorias
                </button>
                {categoriasQuery.data.slice(0, 12).map((cat) => (
                  <button
                    key={cat.idCategoria}
                    type="button"
                    onClick={() => {
                      setSelectedCat(cat.idCategoria);
                      setPage(1);
                    }}
                    className={`shrink-0 rounded-full px-3 py-1 text-xs font-semibold transition-all cursor-pointer ${
                      selectedCat === cat.idCategoria
                        ? 'bg-[#005BFF] text-white'
                        : 'bg-[var(--bg-elevated)] text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                    }`}
                  >
                    {cat.nome}
                  </button>
                ))}
              </div>
            )}
          </Card>

          {isLoading ? (
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3">
              {Array.from({ length: 6 }).map((_, i) => (
                <Card key={i} className="h-48 animate-pulse bg-[var(--bg-elevated)]/40" />
              ))}
            </div>
          ) : items.length === 0 ? (
            <Card className="p-10 text-center text-sm text-[var(--text-muted)]">
              Nenhum produto encontrado para os filtros selecionados.
            </Card>
          ) : (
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
                        <Badge tone={prod.estoqueDisponivel > 0 ? 'emerald' : 'rose'}>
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
                            onClick={() =>
                              onUpdateCart((prev) => ({
                                ...prev,
                                itens: prev.itens
                                  .map((x) =>
                                    x.idProd === prod.idProd
                                      ? { ...x, quantidade: Math.max(0, x.quantidade - 1) }
                                      : x
                                  )
                                  .filter((x) => x.quantidade > 0),
                              }))
                            }
                            className="flex h-8 w-8 items-center justify-center rounded-lg bg-[var(--bg-surface)] hover:bg-[var(--bg-elevated)] cursor-pointer"
                            aria-label="Diminuir quantidade"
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
                            aria-label="Aumentar quantidade"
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

          {data && data.totalCount > 24 && (
            <div className="flex items-center justify-between">
              <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                Anterior
              </Button>
              <span className="text-xs text-[var(--text-muted)]">
                Página {page} de {Math.ceil(data.totalCount / 24)}
              </span>
              <Button
                variant="secondary"
                size="sm"
                disabled={page * 24 >= data.totalCount}
                onClick={() => setPage((p) => p + 1)}
              >
                Próxima
              </Button>
            </div>
          )}
        </div>

        {/* Carrinho lateral fixo em Tablets/Desktops */}
        <div className="hidden lg:block lg:sticky lg:top-20 lg:h-[calc(100vh-6.5rem)]">
          <CartPanel
            cart={cart}
            user={user}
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
