import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  Barcode,
  Box,
  Flame,
  PackageCheck,
  Plus,
  Search,
  Tag,
} from 'lucide-react';
import { BarcodeScannerModal } from '@/components/BarcodeScannerModal';
import { CartPanel } from '@/components/CartPanel';
import { Badge, Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { cacheCatalogSnapshot, loadCatalogSnapshot } from '@/lib/indexedDb';
import { formatBRL } from '@/lib/utils';
import type { CartState, FormaPagamento, Produto, UserProfile } from '@/types/api';

interface ProdutosPageProps {
  cart: CartState;
  user: UserProfile;
  pagamentos: FormaPagamento[];
  isOnline: boolean;
  onAddProduct: (produto: Produto, useAtacado: boolean) => void;
  onUpdateCart: (updater: (prev: CartState) => CartState) => void;
  onSelectClientClick: () => void;
  onSubmitOrder: (asDraft: boolean) => Promise<void>;
  submitting: boolean;
}

export function ProdutosPage({
  cart,
  user,
  pagamentos,
  isOnline,
  onAddProduct,
  onUpdateCart,
  onSelectClientClick,
  onSubmitOrder,
  submitting,
}: ProdutosPageProps) {
  const [search, setSearch] = useState('');
  const [debounced, setDebounced] = useState('');
  const [eanFilter, setEanFilter] = useState<string | undefined>(undefined);
  const [onlyPromocao, setOnlyPromocao] = useState(false);
  const [onlyEmEstoque, setOnlyEmEstoque] = useState(true);
  const [page, setPage] = useState(1);
  const [scannerOpen, setScannerOpen] = useState(false);
  const [offlineProducts, setOfflineProducts] = useState<Produto[]>([]);

  useEffect(() => {
    const t = setTimeout(() => {
      setDebounced(search);
      setEanFilter(undefined);
      setPage(1);
    }, 280);
    return () => clearTimeout(t);
  }, [search]);

  const { data, isLoading, isError } = useQuery({
    queryKey: ['produtos', debounced, eanFilter, onlyPromocao, onlyEmEstoque, page],
    queryFn: async () => {
      const res = await api.searchProdutos({
        q: debounced,
        ean: eanFilter,
        onlyPromocao,
        onlyEmEstoque,
        page,
        pageSize: 24,
      });
      if (page === 1 && !debounced && !eanFilter) {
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

  return (
    <div className="grid grid-cols-1 gap-5 lg:grid-cols-[1fr_390px] xl:grid-cols-[1fr_420px] animate-fade-in">
      {/* Catálogo Digital */}
      <div className="space-y-4 min-w-0">
        <Card className="p-4">
          <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
            <div className="relative flex-1">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
              <Input
                placeholder="Buscar produto por descrição, código, referência ou EAN-13..."
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                className="pl-9"
              />
            </div>
            <Button variant="primary" onClick={() => setScannerOpen(true)}>
              <Barcode className="h-4 w-4" />
              Ler Código
            </Button>
          </div>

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
                {data.totalCount.toLocaleString('pt-BR')} produto(s) no ANSG
              </span>
            )}
          </div>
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
                  className="flex flex-col justify-between p-4 hover:border-sky-500/45 transition-all"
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
                      {prod.emPromocao && (
                        <Badge tone="amber">
                          <Flame className="h-3 w-3" /> Promoção
                        </Badge>
                      )}
                      {prod.descontoMaximoPct > 0 && (
                        <Badge tone="slate">
                          <Tag className="h-3 w-3" /> Desc. máx {prod.descontoMaximoPct}%
                        </Badge>
                      )}
                    </div>

                    <div className="mt-3 space-y-1">
                      <div className="flex items-baseline justify-between">
                        <span className="text-xs text-[var(--text-muted)]">Varejo</span>
                        <span className="text-lg font-extrabold text-sky-400">
                          {formatBRL(precoEfetivo)}
                        </span>
                      </div>
                      {prod.emPromocao && (
                        <div className="flex items-baseline justify-between text-xs text-[var(--text-muted)]">
                          <span>De</span>
                          <span className="line-through">{formatBRL(prod.precoVarejo)}</span>
                        </div>
                      )}
                      {prod.precoAtacado && (
                        <div className="flex items-baseline justify-between text-xs">
                          <span className="text-[var(--text-muted)]">Atacado</span>
                          <span className="font-bold text-cyan-400">{formatBRL(prod.precoAtacado)}</span>
                        </div>
                      )}
                    </div>
                  </div>

                  <div className="mt-4 flex gap-2 border-t border-[var(--border-subtle)] pt-3">
                    <Button
                      size="sm"
                      className="flex-1"
                      onClick={() => onAddProduct(prod, false)}
                    >
                      <Plus className="h-3.5 w-3.5" />
                      {inCart ? `No Carrinho (${inCart.quantidade})` : 'Adicionar'}
                    </Button>
                    {prod.precoAtacado && (
                      <Button
                        size="sm"
                        variant="secondary"
                        onClick={() => onAddProduct(prod, true)}
                        title="Adicionar com preço de atacado"
                      >
                        Atac.
                      </Button>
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

      {/* Carrinho simultâneo em Tablets e Desktop */}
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
  );
}
