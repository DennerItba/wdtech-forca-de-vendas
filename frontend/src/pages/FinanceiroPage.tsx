import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  AlertTriangle,
  Calendar,
  Clock,
  DollarSign,
  FileSpreadsheet,
  RefreshCw,
  Search,
  Users,
} from 'lucide-react';
import { BrandLoadingState } from '@/components/BrandLogo';
import { Badge, Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { formatBRL } from '@/lib/utils';

interface FinanceiroPageProps {
  isOnline: boolean;
}

export function FinanceiroPage({ isOnline }: FinanceiroPageProps) {
  const [search, setSearch] = useState('');
  const [situacao, setSituacao] = useState<'' | 'VENCIDO' | 'A_VENCER'>('');

  const query = useQuery({
    queryKey: ['financeiro-carteira', search, situacao],
    queryFn: () => api.getFinanceiroCarteira(search || undefined, situacao || undefined),
    enabled: isOnline,
  });

  const data = query.data;

  return (
    <div className="space-y-4 animate-fade-in">
      <Card className="flex flex-wrap items-center justify-between gap-3 p-4">
        <div className="flex items-center gap-2.5">
          <DollarSign className="h-5 w-5 text-[#00C8FF]" />
          <div>
            <h2 className="text-base font-extrabold">Financeiro da Carteira</h2>
            <p className="text-xs text-[var(--text-muted)]">
              Consulta comercial de títulos a receber, vencimentos e inadimplência sincronizados com o Nereus.
            </p>
          </div>
        </div>
        <Button size="sm" variant="secondary" onClick={() => query.refetch()} disabled={!isOnline}>
          <RefreshCw className="h-3.5 w-3.5" />
          Atualizar
        </Button>
      </Card>

      {!isOnline ? (
        <Card className="p-8 text-center text-xs text-[var(--text-muted)]">
          Conecte-se ao servidor para consultar a posição financeira atualizada da carteira no Nereus.
        </Card>
      ) : query.isLoading ? (
        <BrandLoadingState message="Consultando títulos a receber no Nereus..." />
      ) : query.isError ? (
        <Card className="p-6 text-center text-xs text-rose-400">
          {query.error instanceof Error ? query.error.message : 'Erro ao consultar financeiro da carteira.'}
        </Card>
      ) : data ? (
        <>
          {/* KPIs Financeiros Reais */}
          <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
            <Card className="p-4">
              <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
                <span>Total a Receber</span>
                <DollarSign className="h-4 w-4 text-[#00C8FF]" />
              </div>
              <p className="mt-2 text-lg font-extrabold text-[#00C8FF]">{formatBRL(data.totalAReceber)}</p>
              <p className="text-[11px] text-[var(--text-muted)]">{data.totalTitulosAbertos} título(s) em aberto</p>
            </Card>

            <Card className="p-4">
              <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
                <span>Total Vencido</span>
                <AlertTriangle className="h-4 w-4 text-rose-400" />
              </div>
              <p className="mt-2 text-lg font-extrabold text-rose-400">{formatBRL(data.totalVencido)}</p>
              <p className="text-[11px] text-[var(--text-muted)]">Exige atenção comercial</p>
            </Card>

            <Card className="p-4">
              <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
                <span>Total a Vencer</span>
                <Clock className="h-4 w-4 text-emerald-400" />
              </div>
              <p className="mt-2 text-lg font-extrabold text-emerald-400">{formatBRL(data.totalAVencer)}</p>
              <p className="text-[11px] text-[var(--text-muted)]">Dentro do prazo</p>
            </Card>

            <Card className="p-4">
              <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
                <span>Clientes Inadimplentes</span>
                <Users className="h-4 w-4 text-amber-400" />
              </div>
              <p className="mt-2 text-lg font-extrabold text-amber-400">{data.clientesInadimplentes}</p>
              <p className="text-[11px] text-[var(--text-muted)]">Na carteira autorizada</p>
            </Card>
          </div>

          {/* Filtros */}
          <Card className="flex flex-wrap items-center gap-2 p-3">
            <div className="relative flex-1 min-w-[200px]">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--text-muted)]" />
              <Input
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Buscar por cliente ou nº do documento..."
                className="pl-9 text-xs"
              />
            </div>
            <div className="flex gap-1.5">
              {(
                [
                  { key: '', label: 'Todos' },
                  { key: 'VENCIDO', label: 'Vencidos' },
                  { key: 'A_VENCER', label: 'A vencer' },
                ] as const
              ).map((f) => (
                <Button
                  key={f.key || 'all'}
                  size="sm"
                  variant={situacao === f.key ? 'primary' : 'secondary'}
                  onClick={() => setSituacao(f.key)}
                >
                  {f.label}
                </Button>
              ))}
            </div>
          </Card>

          {/* Lista de Títulos */}
          {data.titulos.length === 0 ? (
            <Card className="p-8 text-center text-xs text-[var(--text-muted)]">
              Nenhum título em aberto encontrado para o filtro selecionado.
            </Card>
          ) : (
            <div className="grid grid-cols-1 gap-2.5 md:grid-cols-2">
              {data.titulos.map((t) => (
                <Card key={t.idTitulo} className="p-3.5 hover:border-[#00C8FF]/40 transition-all">
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <p className="truncate text-sm font-bold">{t.clienteNome}</p>
                      <p className="mt-0.5 text-[11px] text-[var(--text-muted)]">
                        Doc. {t.nroDocumento || `#${t.idTitulo}`} • Parcela {t.parcelaNro}/{t.parcelaQtde}
                        {t.nossoNumero ? ` • Boleto ${t.nossoNumero}` : ''}
                      </p>
                    </div>
                    <Badge tone={t.situacao === 'VENCIDO' ? 'rose' : 'emerald'}>
                      {t.situacao === 'VENCIDO' ? `Vencido (${t.diasAtraso}d)` : 'A vencer'}
                    </Badge>
                  </div>
                  <div className="mt-3 flex items-center justify-between border-t border-[var(--border-subtle)] pt-2.5 text-xs">
                    <span className="flex items-center gap-1.5 text-[var(--text-muted)]">
                      <Calendar className="h-3.5 w-3.5 text-[#00C8FF]" />
                      Vencimento:{' '}
                      <strong>
                        {t.dataVencimento
                          ? new Date(`${t.dataVencimento}T00:00:00`).toLocaleDateString('pt-BR')
                          : '—'}
                      </strong>
                    </span>
                    <span className="flex items-center gap-1 text-sm font-extrabold text-[#00C8FF]">
                      <FileSpreadsheet className="h-3.5 w-3.5" />
                      {formatBRL(t.valorTitulo)}
                    </span>
                  </div>
                </Card>
              ))}
            </div>
          )}
        </>
      ) : null}
    </div>
  );
}
