import { useEffect, useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Plus, Search } from 'lucide-react';
import { CartPanel } from '@/components/CartPanel';
import { Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { cacheCatalogSnapshot, loadCatalogSnapshot } from '@/lib/indexedDb';
import { formatBRL } from '@/lib/utils';
import type { CartState, FormaPagamento, Produto, UserProfile, VendedorOption } from '@/types/api';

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


export function ProdutosPage({ mode = 'catalogo', cart, user, vendedores, pagamentos, isOnline, onAddProduct, onUpdateCart, onSelectClientClick, onSubmitOrder, submitting }: ProdutosPageProps) {
  const [search, setSearch] = useState('');
  const [q, setQ] = useState('');
  const [page, setPage] = useState(1);
  const [pickerOpen, setPickerOpen] = useState(false);
  const [offlineProducts, setOfflineProducts] = useState<Produto[]>([]);
  const [sellerSearch, setSellerSearch] = useState('');
  const needsSeller = mode === 'novo-pedido' && (!cart.vendedor || cart.vendedor.idVen <= 0);
  const pageSize = 30;
  useEffect(() => {
    const t = setTimeout(() => { setQ(search.trim()); setPage(1); }, 250);
    return () => clearTimeout(t);
  }, [search]);
  const sellerQuery = useQuery({
    queryKey: ['vendedores-gate', user.id, sellerSearch],
    queryFn: () => api.getVendedores(sellerSearch || undefined),
    enabled: needsSeller && isOnline && !!sellerSearch.trim(),
  });
  const sellerList = (sellerQuery.data ?? vendedores).filter(v => (v.nome + ' ' + (v.fantasia ?? '') + ' ' + v.idVen).toLowerCase().includes(sellerSearch.toLowerCase())).slice().sort((a,b) => a.nome.localeCompare(b.nome, 'pt-BR'));
  const products = useQuery({
    queryKey: ['produtos-simples', user.id, user.idEmp, q, page],
    enabled: isOnline && !needsSeller && (mode === 'catalogo' || pickerOpen),
    queryFn: async () => {
      const res = await api.searchProdutos({ q, sort: 'desc_asc', page, pageSize, onlyPromocao: false, onlyEmEstoque: false });
      if (!q && page === 1) cacheCatalogSnapshot('produtos', res.items).catch(() => {});
      return res;
    },
  });
  useEffect(() => {
    if (!isOnline || products.isError) loadCatalogSnapshot<Produto>('produtos').then(setOfflineProducts).catch(() => {});
  }, [isOnline, products.isError, user.id]);
  const offline = !isOnline || products.isError;
  const cached = useMemo(() => offlineProducts.filter(p => (p.descricao + ' ' + p.idProd).toLowerCase().includes(q.toLowerCase())).slice().sort((a,b) => a.descricao.localeCompare(b.descricao, 'pt-BR')), [offlineProducts, q]);
  const items = offline ? cached.slice((page-1)*pageSize,page*pageSize) : products.data?.items ?? [];
  const total = offline ? cached.length : products.data?.totalCount ?? 0;
  if (needsSeller) return <section className="mx-auto max-w-xl space-y-3">
    <h1 className="text-xl font-semibold">Selecione o vendedor</h1>
    <Input placeholder="Nome do vendedor" value={sellerSearch} onChange={e => setSellerSearch(e.target.value)} />
    <Card className="divide-y divide-[var(--border-subtle)]">
      {sellerList.map(v => <button key={v.idVen} className="block w-full px-3 py-3 text-left text-sm" onClick={() => onUpdateCart(prev => ({...prev, vendedor: {idVen:v.idVen, nome:v.fantasia?.trim() || v.nome}}))}>{v.fantasia?.trim() || v.nome}</button>)}
      {!sellerList.length && <p className="p-3 text-sm">Nenhum vendedor autorizado encontrado. Verifique o vínculo do usuário.</p>}
    </Card>
  </section>;
  const list = <div className="space-y-3">
    <div className="relative"><Search className="absolute left-3 top-3 h-4 w-4 text-[var(--text-muted)]" /><Input className="pl-9 h-10" placeholder="Pesquisar produto pelo nome" value={search} onChange={e => setSearch(e.target.value)} /></div>
    {offline && <p className="text-xs text-[var(--text-muted)]">Consulta aos produtos disponíveis no aparelho.</p>}
    <div className="divide-y divide-[var(--border-subtle)] border-y border-[var(--border-subtle)]">
      {!offline && products.isLoading ? <p className="py-3 text-sm">Carregando produtos...</p> : !items.length ? <p className="py-3 text-sm">Nenhum produto encontrado.</p> : items.map(p => <div key={p.idProd} className="flex items-center gap-3 py-3">
        <div className="min-w-0 flex-1"><p className="text-sm font-medium">{p.descricao}</p><p className="text-xs text-[var(--text-muted)]">Estoque: {p.estoqueDisponivel} {p.unidade}</p></div>
        <div className="shrink-0 text-right text-sm font-semibold">{formatBRL(p.precoPromocional ?? p.precoVarejo)}<span className="block text-xs font-normal text-[var(--text-muted)]">/{p.unidade}</span></div>
        {mode === 'novo-pedido' && <button type="button" aria-label={'Adicionar ' + p.descricao} disabled={!cart.cliente || submitting} className="flex h-9 w-9 shrink-0 items-center justify-center rounded-md bg-[#005BFF] text-white disabled:opacity-50" onClick={() => onAddProduct(p,false)}><Plus className="h-4 w-4" /></button>}
      </div>)}
    </div>
    {total > pageSize && <div className="flex items-center justify-between"><Button size="sm" variant="secondary" disabled={page===1} onClick={()=>setPage(p=>p-1)}>Anterior</Button><span className="text-xs">{page} / {Math.ceil(total/pageSize)}</span><Button size="sm" variant="secondary" disabled={page*pageSize>=total} onClick={()=>setPage(p=>p+1)}>Próxima</Button></div>}
  </div>;
  if (mode === 'catalogo') return <section className="mx-auto max-w-3xl space-y-3"><h1 className="text-xl font-semibold">Produtos</h1>{list}</section>;
  return <div className="mx-auto max-w-3xl">
    <CartPanel saleFlow cart={cart} user={user} vendedores={vendedores} pagamentos={pagamentos} isOnline={isOnline} onUpdateCart={onUpdateCart} onSelectClientClick={onSelectClientClick} onSubmitOrder={onSubmitOrder} submitting={submitting}
      productPicker={<section className="space-y-3 border-b border-[var(--border-subtle)] p-3">
        <Button variant="secondary" className="w-full justify-center" onClick={()=>setPickerOpen(v=>!v)}><Plus className="h-4 w-4" />{pickerOpen ? 'Fechar pesquisa' : 'Adicionar produtos'}</Button>
        {pickerOpen && list}
      </section>} />
  </div>;
}
