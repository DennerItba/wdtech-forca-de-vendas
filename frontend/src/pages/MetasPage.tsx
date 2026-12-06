import { useQuery } from '@tanstack/react-query';
import { Award, Receipt, Target, TrendingUp, Users } from 'lucide-react';
import {
  Area,
  AreaChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { BrandLoadingState } from '@/components/BrandLogo';
import { Badge, Card } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { formatBRL } from '@/lib/utils';

export function MetasPage() {
  const { data, isLoading, isError } = useQuery({
    queryKey: ['dashboard'],
    queryFn: api.getDashboard,
    refetchInterval: 30_000,
  });

  if (isLoading) {
    return <BrandLoadingState message="Carregando metas e desempenho comercial..." />;
  }

  if (isError || !data) {
    return (
      <Card className="p-6 text-center text-sm text-rose-400">
        Não foi possível consultar os indicadores de metas no momento.
      </Card>
    );
  }

  const hasMeta = data.metaMes > 0;

  return (
    <div className="space-y-5 animate-fade-in">
      <Card className="p-5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-3">
            <div className="flex h-11 w-11 items-center justify-center rounded-xl bg-gradient-to-br from-[#005BFF] to-[#7928FF] text-white">
              <Target className="h-5 w-5" />
            </div>
            <div>
              <h2 className="text-base font-extrabold">Metas e Desempenho Comercial</h2>
              <p className="text-xs text-[var(--text-muted)]">
                Resultados reais consolidados do mês atual para o vendedor autenticado.
              </p>
            </div>
          </div>
          <Badge tone={hasMeta ? 'blue' : 'slate'}>
            {hasMeta ? `Atingimento: ${data.percentualMeta}%` : 'Sem meta cadastrada no período'}
          </Badge>
        </div>

        {hasMeta ? (
          <div className="mt-5">
            <div className="flex items-end justify-between text-sm">
              <span className="font-bold text-[#00C8FF]">{formatBRL(data.vendasMes)} realizados</span>
              <span className="text-xs text-[var(--text-muted)]">Meta do mês: {formatBRL(data.metaMes)}</span>
            </div>
            <div className="mt-2 h-3.5 w-full overflow-hidden rounded-full bg-[var(--bg-elevated)]">
              <div
                className="h-full rounded-full bg-gradient-to-r from-[#005BFF] via-[#00C8FF] to-[#7928FF] transition-all duration-500"
                style={{ width: `${Math.min(100, data.percentualMeta)}%` }}
              />
            </div>
          </div>
        ) : (
          <p className="mt-4 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-3 text-xs text-[var(--text-muted)]">
            Nenhuma meta comercial foi cadastrada para o mês atual no Nereus. Os indicadores reais de vendas, ticket médio, clientes atendidos e comissão estimada seguem atualizados abaixo.
          </p>
        )}
      </Card>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <Card className="p-4">
          <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
            <span>Vendas do Mês</span>
            <TrendingUp className="h-4 w-4 text-[#00C8FF]" />
          </div>
          <p className="mt-2 text-2xl font-extrabold">{formatBRL(data.vendasMes)}</p>
          <p className="mt-1 text-xs text-[var(--text-muted)]">{data.pedidosMes} pedido(s) faturados/abertos</p>
        </Card>

        <Card className="p-4">
          <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
            <span>Ticket Médio</span>
            <Receipt className="h-4 w-4 text-[#005BFF]" />
          </div>
          <p className="mt-2 text-2xl font-extrabold">{formatBRL(data.ticketMedioMes)}</p>
          <p className="mt-1 text-xs text-[var(--text-muted)]">Média por pedido no mês</p>
        </Card>

        <Card className="p-4">
          <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
            <span>Clientes Atendidos</span>
            <Users className="h-4 w-4 text-emerald-400" />
          </div>
          <p className="mt-2 text-2xl font-extrabold">{data.clientesAtendidosMes ?? 0}</p>
          <p className="mt-1 text-xs text-[var(--text-muted)]">Clientes únicos com compra no mês</p>
        </Card>

        <Card className="p-4">
          <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
            <span>Comissão Estimada</span>
            <Award className="h-4 w-4 text-[#7928FF]" />
          </div>
          <p className="mt-2 text-2xl font-extrabold">{formatBRL(data.comissaoEstimadaMes)}</p>
          <p className="mt-1 text-xs text-[var(--text-muted)]">Cálculo sobre itens vendidos</p>
        </Card>
      </div>

      <Card className="p-5">
        <div className="mb-4 flex items-center justify-between">
          <div>
            <h3 className="text-sm font-bold">Curva de Vendas Recente</h3>
            <p className="text-xs text-[var(--text-muted)]">Últimos 7 dias com movimento comercial</p>
          </div>
          <Badge tone="blue">Dados Reais</Badge>
        </div>
        <div className="h-64 w-full">
          {data.serieUltimos7Dias.length === 0 ? (
            <div className="flex h-full items-center justify-center text-xs text-[var(--text-muted)]">
              Sem vendas registradas nos últimos dias.
            </div>
          ) : (
            <ResponsiveContainer width="100%" height="100%">
              <AreaChart data={data.serieUltimos7Dias}>
                <defs>
                  <linearGradient id="wdtechMetas" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="5%" stopColor="#00C8FF" stopOpacity={0.45} />
                    <stop offset="55%" stopColor="#005BFF" stopOpacity={0.2} />
                    <stop offset="95%" stopColor="#7928FF" stopOpacity={0.02} />
                  </linearGradient>
                </defs>
                <CartesianGrid strokeDasharray="3 3" stroke="rgba(148,163,184,0.15)" />
                <XAxis dataKey="data" stroke="#94a3b8" fontSize={12} />
                <YAxis stroke="#94a3b8" fontSize={12} tickFormatter={(v) => `R$${Math.round(v / 1000)}k`} />
                <Tooltip
                  formatter={(val: number) => [formatBRL(val), 'Vendas']}
                  contentStyle={{
                    backgroundColor: '#030817',
                    borderColor: 'rgba(0,200,255,0.3)',
                    borderRadius: '12px',
                    color: '#E8EDF5',
                  }}
                />
                <Area type="monotone" dataKey="total" stroke="#00C8FF" strokeWidth={2.5} fill="url(#wdtechMetas)" />
              </AreaChart>
            </ResponsiveContainer>
          )}
        </div>
      </Card>
    </div>
  );
}
