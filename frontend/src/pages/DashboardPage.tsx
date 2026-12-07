import { useQuery } from '@tanstack/react-query';
import {
  Clock,
  DollarSign,
  PlusCircle,
  Receipt,
  ShoppingBag,
  Target,
  TrendingUp,
  Users,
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
import { BrandLoadingState, BrandLogo } from '@/components/BrandLogo';
import { Badge, Button, Card } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import { formatBRL } from '@/lib/utils';
import type { ContextoComercial } from '@/types/api';

interface DashboardPageProps {
  contexto?: ContextoComercial;
  onStartNewOrder: () => void;
  onOpenCarteira: () => void;
  onOpenSync: () => void;
}

export function DashboardPage({
  contexto,
  onStartNewOrder,
  onOpenCarteira,
  onOpenSync,
}: DashboardPageProps) {
  const { data, isLoading, isError } = useQuery({
    queryKey: ['dashboard'],
    queryFn: api.getDashboard,
    refetchInterval: 30_000,
  });

  if (isLoading) {
    return <BrandLoadingState message="Carregando seu painel comercial..." />;
  }

  if (isError || !data) {
    return (
      <Card className="p-6 text-center">
        <p className="text-sm font-semibold text-rose-400">
          Não foi possível carregar os indicadores comerciais agora.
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
      accent: 'from-[#005BFF] to-[#00C8FF]',
    },
    {
      label: 'Vendas do Mês',
      value: formatBRL(data.vendasMes),
      sub: `${data.pedidosMes} pedido(s) no mês`,
      icon: TrendingUp,
      accent: 'from-[#005BFF] to-[#7928FF]',
    },
    {
      label: 'Ticket Médio',
      value: formatBRL(data.ticketMedioMes),
      sub: 'Valor médio por pedido',
      icon: Receipt,
      accent: 'from-sky-500 to-cyan-400',
    },
    {
      label: 'Clientes Atendidos',
      value: String(data.clientesAtendidosMes ?? 0),
      sub: `${data.clientesSemCompraRecente ?? 0} sem compra recente (30d)`,
      icon: Users,
      accent: 'from-emerald-500 to-teal-400',
    },
    {
      label: 'Pedidos Realizados',
      value: String(data.pedidosMes),
      sub: `${data.pedidosDia} hoje • ${data.pedidosFaturadosMes ?? 0} faturado(s) no mês`,
      icon: ShoppingBag,
      accent: 'from-indigo-500 to-[#00C8FF]',
    },
    {
      label: 'Pendentes de Sync',
      value: String(data.pedidosPendentesLocais),
      sub:
        data.pedidosRejeitadosLocais > 0
          ? `${data.pedidosRejeitadosLocais} rejeitado(s) na fila`
          : 'Aguardando envio ao Nereus',
      icon: Clock,
      accent: 'from-amber-500 to-orange-400',
      onClick: onOpenSync,
    },
  ];

  return (
    <div className="space-y-5 animate-fade-in">
      {/* Hero Comercial de Produtividade */}
      <div className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-[#00C8FF]/20 bg-gradient-to-r from-[#030817] via-[#09193A] to-[#12163D] p-5 text-[#E8EDF5] electric-glow">
        <div className="flex items-center gap-3.5">
          <BrandLogo size="md" priority />
          <div>
            <p className="text-[11px] font-bold uppercase tracking-[0.18em] text-[#00C8FF]">
              {contexto ? `${contexto.empresaFantasia} • Emp #${contexto.idEmp}` : 'WDTECH Força de Vendas'}
            </p>
            <h2 className="text-lg font-extrabold tracking-tight text-[#E8EDF5]">
              Olá, {contexto?.vendedorNome ?? 'Vendedor'}
            </h2>
            <p className="text-xs text-[#E8EDF5]/70">
              Inicie um novo pedido em poucos toques ou consulte sua carteira de clientes.
            </p>
          </div>
        </div>
        <div className="flex flex-wrap items-center gap-2.5">
          <Button size="md" variant="primary" onClick={onStartNewOrder}>
            <PlusCircle className="h-4 w-4" />
            Novo Pedido
          </Button>
          <Button
            size="md"
            variant="secondary"
            className="border-[#00C8FF]/30 bg-white/10 text-[#E8EDF5] hover:bg-white/15"
            onClick={onOpenCarteira}
          >
            <Users className="h-4 w-4 text-[#00C8FF]" />
            Minha Carteira
          </Button>
        </div>
      </div>

      {/* KPIs Comerciais do Vendedor */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-3">
        {kpis.map((kpi) => {
          const Icon = kpi.icon;
          return (
            <Card
              key={kpi.label}
              onClick={kpi.onClick}
              className={`relative overflow-hidden p-4 hover:border-[#00C8FF]/40 transition-all ${
                kpi.onClick ? 'cursor-pointer' : ''
              }`}
            >
              <div className="flex items-start justify-between">
                <div>
                  <p className="text-xs font-medium text-[var(--text-muted)]">{kpi.label}</p>
                  <p className="mt-1.5 text-2xl font-extrabold tracking-tight">{kpi.value}</p>
                </div>
                <div
                  className={`flex h-10 w-10 items-center justify-center rounded-xl bg-gradient-to-br ${kpi.accent} text-white shadow-md`}
                >
                  <Icon className="h-5 w-5" />
                </div>
              </div>
              <p className="mt-2.5 text-xs text-[var(--text-muted)]">{kpi.sub}</p>
            </Card>
          );
        })}
      </div>

      {/* Evolução + Meta */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <Card className="p-5 lg:col-span-2">
          <div className="mb-4 flex items-center justify-between">
            <div>
              <h3 className="text-sm font-bold">Evolução Comercial (Últimos 7 Dias com Movimento)</h3>
              <p className="text-xs text-[var(--text-muted)]">Pedidos reais registrados no Nereus</p>
            </div>
            <Badge tone="blue">Dados Reais</Badge>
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
                  <Area type="monotone" dataKey="total" stroke="#00C8FF" strokeWidth={2.5} fill="url(#wdtechBlue)" />
                </AreaChart>
              </ResponsiveContainer>
            )}
          </div>
        </Card>

        <Card className="flex flex-col justify-between p-5">
          <div>
            <div className="flex items-center gap-2">
              <Target className="h-5 w-5 text-[#00C8FF]" />
              <h3 className="text-sm font-bold">Meta Comercial do Mês</h3>
            </div>

            {data.metaMes > 0 ? (
              <div className="mt-6">
                <div className="flex items-end justify-between">
                  <span className="text-3xl font-extrabold text-[#00C8FF]">{data.percentualMeta}%</span>
                  <span className="text-xs text-[var(--text-muted)]">Meta: {formatBRL(data.metaMes)}</span>
                </div>
                <div className="mt-3 h-3 w-full overflow-hidden rounded-full bg-[var(--bg-elevated)]">
                  <div
                    className="h-full rounded-full bg-gradient-to-r from-[#005BFF] via-[#00C8FF] to-[#7928FF] transition-all duration-500"
                    style={{ width: `${Math.min(100, data.percentualMeta)}%` }}
                  />
                </div>
              </div>
            ) : (
              <p className="mt-4 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-3 text-xs text-[var(--text-muted)]">
                Nenhuma meta cadastrada para o mês atual. Quando cadastrada no Nereus, o progresso aparecerá automaticamente aqui.
              </p>
            )}
          </div>

          <div className="mt-6 space-y-2 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/50 p-3 text-xs">
            <div className="flex justify-between">
              <span className="text-[var(--text-muted)]">Comissão estimada</span>
              <span className="font-bold text-[#00C8FF]">{formatBRL(data.comissaoEstimadaMes)}</span>
            </div>
            <div className="flex justify-between">
              <span className="text-[var(--text-muted)]">Sincronização ERP</span>
              <span className="font-semibold text-amber-400">
                {data.erpWriteEnabled ? 'Ativa' : 'Fila Local Segura'}
              </span>
            </div>
          </div>
        </Card>
      </div>
    </div>
  );
}
