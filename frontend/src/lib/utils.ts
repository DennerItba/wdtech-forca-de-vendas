import { clsx, type ClassValue } from 'clsx';
import { twMerge } from 'tailwind-merge';
import type { CartItem } from '@/types/api';

export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs));
}

export function formatBRL(value: number | null | undefined): string {
  const num = Number.isFinite(value) ? Number(value) : 0;
  return new Intl.NumberFormat('pt-BR', {
    style: 'currency',
    currency: 'BRL',
  }).format(num);
}

export function formatDoc(cpf?: string | null, cnpj?: string | null): string {
  const raw = (cnpj || cpf || '').replace(/\D/g, '');
  if (raw.length === 14) {
    return raw.replace(/^(\d{2})(\d{3})(\d{3})(\d{4})(\d{2})$/, '$1.$2.$3/$4-$5');
  }
  if (raw.length === 11) {
    return raw.replace(/^(\d{3})(\d{3})(\d{3})(\d{2})$/, '$1.$2.$3-$4');
  }
  return cnpj || cpf || 'Sem documento';
}

export function generateUuid(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0;
    const v = c === 'x' ? r : (r & 0x3) | 0x8;
    return v.toString(16);
  });
}

export function buildWhatsAppMessage(params: {
  tipo: 'PEDIDO' | 'ORCAMENTO';
  clienteNome: string;
  vendedorNome: string;
  pgtoDescricao?: string;
  parcelas: number;
  observacoes?: string;
  itens: CartItem[];
  subtotal: number;
  descontoTotal: number;
  total: number;
}): string {
  const linhas = [
    `*WDTECH Força de Vendas*`,
    `*${params.tipo === 'ORCAMENTO' ? 'ORÇAMENTO COMERCIAL' : 'RESUMO DE PEDIDO'}*`,
    `Cliente: ${params.clienteNome}`,
    `Vendedor: ${params.vendedorNome}`,
    `Pagamento: ${params.pgtoDescricao || 'A definir'} (${params.parcelas}x)`,
    ``,
    `*Itens:*`,
    ...params.itens.map(
      (i, idx) =>
        `${idx + 1}. ${i.descricao} (${i.quantidade} ${i.unidade} x ${formatBRL(i.precoUnitario)}${
          i.descontoPct > 0 ? ` -${i.descontoPct}%` : ''
        }) = *${formatBRL(i.quantidade * i.precoUnitario * (1 - i.descontoPct / 100))}*`
    ),
    ``,
    `Subtotal: ${formatBRL(params.subtotal)}`,
    params.descontoTotal > 0 ? `Desconto: -${formatBRL(params.descontoTotal)}` : '',
    `*Total: ${formatBRL(params.total)}*`,
    params.observacoes ? `Obs: ${params.observacoes}` : '',
    ``,
    `_WDTECH — A tecnologia em suas mãos._`,
  ].filter(Boolean);

  return `https://wa.me/?text=${encodeURIComponent(linhas.join('\n'))}`;
}
