import { useQuery } from '@tanstack/react-query';
import {
  Activity,
  Award,
  Clock,
  DollarSign,
  ShieldAlert,
  ShieldCheck,
  Target,
  TrendingUp,
} from 'lucide-react';
import {
  Area,
  AreaChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { Badge, Card } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { formatBRL } from '@/lib/utils';

export function DashboardPage() {
  const { data, isLoading, isError } = useQuery({
    queryKey: ['dashboard'],
    queryFn: api.getDashboard,
    refetchInterval: 30_000,
  });

  if (isLoading) {
    return (
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-4">
        {Array.from({ length: 4 }).map((_, i) => (
          <Card key={i} className="h-32 animate-pulse bg-[var(--bg-elevated)]/40" />
        ))}
      </div>
    );
  }

  if (isError || !data) {
    return (
      <Card className="p-6 text-center">
        <p className="text-sm font-semibold text-rose-400">
          Não foi possível carregar os indicadores do servidor local.
        </p>
      </Card>
    );
  }

  const kpis = [
    {
      label: 'Vendas do Dia',
      value: formatBRL(data.vendasDia),
      sub: `${data.pedidosDia} pedido(s) hoje`,
      icon: DollarSign,
      accent: 'from-sky-500 to-cyan-400',
    },
    {
      label: 'Vendas do Mês',
      value: formatBRL(data.vendasMes),
      sub: `${data.pedidosMes} pedido(s) • Ticket médio ${formatBRL(data.ticketMedioMes)}`,
      icon: TrendingUp,
      accent: 'from-blue-600 to-sky-400',
    },
    {
      label: 'Comissão Estimada',
      value: formatBRL(data.comissaoEstimadaMes),
      sub: 'Baseada em itens faturados/abertos',
      icon: Award,
      accent: 'from-indigo-500 to-sky-400',
    },
    {
      label: 'Pedidos Pendentes',
      value: String(data.pedidosPendentesLocais),
      sub: `${data.pedidosRejeitadosLocais} rejeitado(s) na fila local`,
      icon: Clock,
      accent: 'from-amber-500 to-orange-400',
    },
  ];

  return (
    <div className="space-y-5 animate-fade-in">
      {/* Banner de Status Nereus */}
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-sky-500/25 bg-gradient-to-r from-[#06142E] via-[#0B2559] to-[#0E3678] p-4 text-white electric-glow">
        <div className="flex items-center gap-3">
          <div className="flex h-11 w-11 items-center justify-center rounded-xl bg-sky-500/20 border border-sky-400/30">
            <Activity className="h-5 w-5 text-cyan-300" />
          </div>
          <div>
            <p className="text-xs font-medium uppercase tracking-wider text-sky-300">
              Status de Integração Nereus (ANSG)
            </p>
            <h2 className="text-base font-bold">
              {data.nereusConectado ? 'PostgreSQL ANSG Conectado (Somente Leitura)' : 'Desconectado do ANSG'}
            </h2>
          </div>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Badge tone={data.nereusConectado ? 'emerald' : 'rose'}>
            {data.nereusConectado ? (
              <>
                <ShieldCheck className="h-3.5 w-3.5" /> Leitura Real Ativa
              </>
            ) : (
              <>
                <ShieldAlert className="h-3.5 w-3.5" /> Modo Offline
              </>
            )}
          </Badge>
          <Badge tone={data.erpWriteEnabled ? 'emerald' : 'amber'}>
            ERP_WRITE_ENABLED={String(data.erpWriteEnabled)}
          </Badge>
        </div>
      </div>

      {/* KPI Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {kpis.map((kpi) => {
          const Icon = kpi.icon;
          return (
            <Card key={kpi.label} className="relative overflow-hidden p-4 hover:border-sky-500/40">
              <div className="flex items-start justify-between">
                <div>
                  <p className="text-xs font-medium text-[var(--text-muted)]">{kpi.label}</p>
                  <p className="mt-1.5 text-2xl font-extrabold tracking-tight">{kpi.value}</p>
                </div>
                <div className={`flex h-10 w-10 items-center justify-center rounded-xl bg-gradient-to-br ${kpi.accent} text-white shadow-md`}>
                  <Icon className="h-5 w-5" />
                </div>
              </div>
              <p className="mt-2.5 text-xs text-[var(--text-muted)]">{kpi.sub}</p>
            </Card>
          );
        })}
      </div>

      {/* Gráfico + Meta */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <Card className="p-5 lg:col-span-2">
          <div className="mb-4 flex items-center justify-between">
            <div>
              <h3 className="text-sm font-bold">Evolução de Vendas (Últimos 7 Dias com Movimento)</h3>
              <p className="text-xs text-[var(--text-muted)]">Dados reais consultados em public.vnd_pedido</p>
            </div>
            <Badge tone="blue">ANSG Real</Badge>
          </div>
          <div className="h-64 w-full">
            {data.serieUltimos7Dias.length === 0 ? (
              <div className="flex h-full items-center justify-center text-xs text-[var(--text-muted)]">
                Sem movimentos recentes registrados no período.
              </div>
            ) : (
              <ResponsiveContainer width="100%" height="100%">
                <AreaChart data={data.serieUltimos7Dias}>
                  <defs>
                    <linearGradient id="wdtechBlue" x1="0" y1="0" x2="0" y2="1">
                      <stop offset="5%" stopColor="#0090FF" stopOpacity={0.5} />
                      <stop offset="95%" stopColor="#0090FF" stopOpacity={0.02} />
                    </linearGradient>
                  </defs>
                  <CartesianGrid strokeDasharray="3 3" stroke="rgba(148,163,184,0.15)" />
                  <XAxis dataKey="data" stroke="#94a3b8" fontSize={12} />
                  <YAxis stroke="#94a3b8" fontSize={12} tickFormatter={(v) => `R$${Math.round(v / 1000)}k`} />
                  <Tooltip
                    formatter={(val: number) => [formatBRL(val), 'Vendas']}
                    contentStyle={{
                      backgroundColor: '#081833',
                      borderColor: 'rgba(56,189,248,0.3)',
                      borderRadius: '12px',
                      color: '#fff',
                    }}
                  />
                  <Area
                    type="monotone"
                    dataKey="total"
                    stroke="#00A8FF"
                    strokeWidth={2.5}
                    fill="url(#wdtechBlue)"
                  />
                </AreaChart>
              </ResponsiveContainer>
            )}
          </div>
        </Card>

        <Card className="flex flex-col justify-between p-5">
          <div>
            <div className="flex items-center gap-2">
              <Target className="h-5 w-5 text-sky-400" />
              <h3 className="text-sm font-bold">Meta Comercial do Mês</h3>
            </div>
            <p className="mt-1 text-xs text-[var(--text-muted)]">
              Acompanhamento de meta cadastrada em vnd_metas_funcionario
            </p>

            <div className="mt-6">
              <div className="flex items-end justify-between">
                <span className="text-3xl font-extrabold text-sky-400">{data.percentualMeta}%</span>
                <span className="text-xs text-[var(--text-muted)]">Meta: {formatBRL(data.metaMes)}</span>
              </div>
              <div className="mt-3 h-3 w-full overflow-hidden rounded-full bg-[var(--bg-elevated)]">
                <div
                  className="h-full rounded-full bg-gradient-to-r from-[#0066FF] to-[#00E5FF] transition-all duration-500"
                  style={{ width: `${Math.min(100, data.percentualMeta)}%` }}
                />
              </div>
            </div>
          </div>

          <div className="mt-6 space-y-2 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/50 p-3 text-xs">
            <div className="flex justify-between">
              <span className="text-[var(--text-muted)]">Modo de integração</span>
              <span className="font-semibold">{data.modoIntegracao}</span>
            </div>
            <div className="flex justify-between">
              <span className="text-[var(--text-muted)]">Escrita no ERP</span>
              <span className="font-semibold text-amber-400">
                {data.erpWriteEnabled ? 'Habilitada' : 'Bloqueada (Seguro)'}
              </span>
            </div>
          </div>
        </Card>
      </div>
    </div>
  );
}
