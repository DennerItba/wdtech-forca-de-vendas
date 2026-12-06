import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Activity,
  AlertTriangle,
  CheckCircle2,
  Clock,
  Cloud,
  Database,
  HardDrive,
  Lock,
  RefreshCw,
  Server,
  ShieldAlert,
  ShieldCheck,
  Users,
} from 'lucide-react';
import { Badge, Button, Card } from '@/components/ui/primitives';
import { api } from '@/lib/api';

const OUTCOME_TONE: Record<string, 'emerald' | 'amber' | 'rose' | 'blue' | 'slate'> = {
  CONFIRMED: 'emerald',
  DUPLICATE_RECONCILED: 'blue',
  BLOCKED_SAFETY: 'amber',
  TIMEOUT: 'rose',
  REJECTED_BUSINESS: 'rose',
  REJECTED_PROTOCOL: 'rose',
  ERROR_TRANSPORT: 'rose',
};

export function IntegracoesMonitorPage() {
  const qc = useQueryClient();
  const [outcomeFilter, setOutcomeFilter] = useState<string>('ALL');
  const [reprocessing, setReprocessing] = useState(false);
  const [bannerMsg, setBannerMsg] = useState<string | null>(null);

  const panelQuery = useQuery({
    queryKey: ['admin-system-panel'],
    queryFn: api.getAdminPanel,
    refetchInterval: 20_000,
  });

  const summaryQuery = useQuery({
    queryKey: ['admin-integration-summary'],
    queryFn: api.getIntegrationSummary,
    refetchInterval: 15_000,
  });

  const attemptsQuery = useQuery({
    queryKey: ['admin-integration-attempts'],
    queryFn: () => api.getIntegrationAttempts(100),
    refetchInterval: 15_000,
  });

  const handleReprocessAll = async () => {
    setReprocessing(true);
    setBannerMsg(null);
    try {
      const res = await api.reprocessPendingIntegrations();
      setBannerMsg(res.message);
      await qc.invalidateQueries({ queryKey: ['admin-integration-summary'] });
      await qc.invalidateQueries({ queryKey: ['admin-integration-attempts'] });
      await qc.invalidateQueries({ queryKey: ['local-orders'] });
    } catch (err) {
      setBannerMsg(err instanceof Error ? err.message : 'Falha ao acionar reprocessamento.');
    } finally {
      setReprocessing(false);
    }
  };

  const p = panelQuery.data;
  const s = summaryQuery.data;
  const attempts = (attemptsQuery.data ?? []).filter(
    (a) => outcomeFilter === 'ALL' || a.outcome === outcomeFilter
  );

  return (
    <div className="space-y-5 animate-fade-in">
      {/* Banner de Governança Nereus */}
      <div className="flex flex-wrap items-center justify-between gap-4 rounded-2xl border border-sky-500/25 bg-gradient-to-r from-[#06142E] via-[#0B2559] to-[#0E3678] p-5 text-white electric-glow">
        <div className="flex items-start gap-3">
          <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl border border-sky-400/30 bg-sky-500/20">
            <Server className="h-5 w-5 text-cyan-300" />
          </div>
          <div>
            <p className="text-xs font-semibold uppercase tracking-wider text-sky-300">
              Monitor Administrativo de Integração — ERP Nereus
            </p>
            <h2 className="mt-0.5 text-base font-extrabold">
              {s?.protocolStatus ?? 'Carregando estado da integração...'}
            </h2>
            <p className="mt-1 text-xs text-sky-200/80">
              Integração nativa Nereus (127.0.0.1:8888 • ProcPedido).{' '}
              {s?.erpWriteEnabled
                ? 'Envio comercial ativo e operacional.'
                : 'Envio temporariamente pausado pelo administrador.'}
            </p>
          </div>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Badge tone={s?.erpWriteEnabled ? 'emerald' : 'amber'}>
            <Lock className="h-3 w-3" />
            {s?.erpWriteEnabled ? 'Integração Ativa' : 'Envio Pausado'}
          </Badge>
          <Button size="sm" variant="primary" onClick={handleReprocessAll} disabled={reprocessing}>
            <RefreshCw className={`h-3.5 w-3.5 ${reprocessing ? 'animate-spin' : ''}`} />
            {reprocessing ? 'Reprocessando...' : 'Reprocessar Pendentes'}
          </Button>
        </div>
      </div>

      {bannerMsg && (
        <div className="flex items-center gap-2 rounded-2xl border border-amber-500/35 bg-amber-500/10 p-3.5 text-xs text-amber-300">
          <ShieldAlert className="h-4 w-4 shrink-0" />
          <span>{bannerMsg}</span>
        </div>
      )}

      {/* Painel Administrativo Executivo (Sprint 7) */}
      {p && (
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5">
          <Card className="p-3.5">
            <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
              <span>Status API / Versão</span>
              <Activity className="h-4 w-4 text-emerald-400" />
            </div>
            <p className="mt-1.5 text-base font-extrabold text-emerald-400">{p.apiStatus}</p>
            <p className="mt-0.5 text-[11px] text-[var(--text-muted)]">
              v{p.appVersion} • {Math.floor(p.uptimeSeconds / 60)} min online
            </p>
          </Card>

          <Card className="p-3.5">
            <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
              <span>PostgreSQL ANSG</span>
              <Database className={`h-4 w-4 ${p.postgresConnected ? 'text-emerald-400' : 'text-rose-400'}`} />
            </div>
            <p className={`mt-1.5 text-base font-extrabold ${p.postgresConnected ? 'text-emerald-400' : 'text-rose-400'}`}>
              {p.postgresConnected ? 'Conectado' : 'Desconectado'}
            </p>
            <p className="mt-0.5 text-[11px] text-[var(--text-muted)]">
              {p.postgresUser || '—'} ({p.postgresLatencyMs}ms)
            </p>
          </Card>

          <Card className="p-3.5">
            <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
              <span>Serviço Nereus</span>
              <Server className={`h-4 w-4 ${p.nereusServiceDetected ? 'text-sky-400' : 'text-amber-400'}`} />
            </div>
            <p className="mt-1.5 text-base font-extrabold text-sky-400">
              {p.nereusServiceDetected ? 'anServer Ativo' : 'Não detectado'}
            </p>
            <p className="mt-0.5 truncate text-[11px] text-[var(--text-muted)]">{p.nereusProtocol}</p>
          </Card>

          <Card className="p-3.5">
            <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
              <span>Cloudflare Tunnel</span>
              <Cloud className={`h-4 w-4 ${p.cloudflareTunnelActive ? 'text-emerald-400' : 'text-amber-400'}`} />
            </div>
            <p className="mt-1.5 text-base font-extrabold">
              {p.cloudflareTunnelActive ? 'Ativo (HTTPS)' : p.cloudflareInstalled ? 'Instalado (Inativo)' : 'Não instalado'}
            </p>
            <p className="mt-0.5 text-[11px] text-[var(--text-muted)]">
              Usuários ativos: {p.usuariosAtivos}
            </p>
          </Card>

          <Card className="p-3.5">
            <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
              <span>Último Backup</span>
              <HardDrive className="h-4 w-4 text-cyan-400" />
            </div>
            <p className="mt-1.5 text-sm font-extrabold text-cyan-400">
              {p.lastBackupUtc ? new Date(p.lastBackupUtc).toLocaleString('pt-BR') : 'Sem backup'}
            </p>
            <p className="mt-0.5 flex items-center gap-1 text-[11px] text-[var(--text-muted)]">
              <Users className="h-3 w-3" />
              {p.lastBackupEncrypted ? 'Criptografado (AES-256)' : 'Local'} • Reconc.: {p.pedidosReconciliacao}
            </p>
          </Card>
        </div>
      )}

      {/* KPIs */}
      {s && (
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-6">
          {[
            { label: 'Pedidos Locais', val: s.totalPedidosLocais, icon: Activity, tone: 'text-sky-400' },
            { label: 'Pendentes', val: s.pendentes, icon: Clock, tone: 'text-amber-400' },
            { label: 'Confirmados ERP', val: s.confirmados, icon: CheckCircle2, tone: 'text-emerald-400' },
            { label: 'Rejeitados', val: s.rejeitados, icon: AlertTriangle, tone: 'text-rose-400' },
            { label: 'Tentativas', val: s.totalTentativas, icon: RefreshCw, tone: 'text-cyan-400' },
            { label: 'Bloqueios Seg.', val: s.tentativasBloqueadas, icon: ShieldCheck, tone: 'text-amber-300' },
          ].map((k) => {
            const Icon = k.icon;
            return (
              <Card key={k.label} className="p-3.5">
                <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
                  <span>{k.label}</span>
                  <Icon className={`h-4 w-4 ${k.tone}`} />
                </div>
                <p className={`mt-2 text-2xl font-extrabold ${k.tone}`}>{k.val}</p>
              </Card>
            );
          })}
        </div>
      )}

      {/* Tabela de Tentativas de Integração */}
      <Card className="p-4">
        <div className="mb-4 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h3 className="text-sm font-bold">Histórico de Tentativas de Integração</h3>
            <p className="text-xs text-[var(--text-muted)]">
              Rastreabilidade completa por UUID, latência, código HTTP, identificador ERP e motivo.
            </p>
          </div>
          <div className="flex flex-wrap gap-1.5">
            {['ALL', 'BLOCKED_SAFETY', 'CONFIRMED', 'DUPLICATE_RECONCILED', 'TIMEOUT', 'REJECTED_BUSINESS'].map(
              (f) => (
                <Button
                  key={f}
                  size="sm"
                  variant={outcomeFilter === f ? 'primary' : 'secondary'}
                  onClick={() => setOutcomeFilter(f)}
                >
                  {f === 'ALL' ? 'Todos' : f}
                </Button>
              )
            )}
          </div>
        </div>

        {attempts.length === 0 ? (
          <p className="py-10 text-center text-xs text-[var(--text-muted)]">
            Nenhuma tentativa de integração registrada para o filtro atual.
          </p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="border-b border-[var(--border-subtle)] text-[11px] uppercase text-[var(--text-muted)]">
                <tr>
                  <th className="py-2 pr-3">Data/Hora</th>
                  <th className="py-2 pr-3">UUID</th>
                  <th className="py-2 pr-3">Resultado</th>
                  <th className="py-2 pr-3">Código</th>
                  <th className="py-2 pr-3">HTTP / Latência</th>
                  <th className="py-2 pr-3">ID ERP</th>
                  <th className="py-2">Mensagem</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[var(--border-subtle)]">
                {attempts.map((a) => (
                  <tr key={a.id} className="hover:bg-[var(--bg-elevated)]/30">
                    <td className="py-2.5 pr-3 whitespace-nowrap text-[var(--text-muted)]">
                      {new Date(a.attemptedAtUtc).toLocaleString('pt-BR')}
                    </td>
                    <td className="py-2.5 pr-3 font-mono">{a.operationUuid.slice(0, 8)}</td>
                    <td className="py-2.5 pr-3">
                      <Badge tone={OUTCOME_TONE[a.outcome] ?? 'slate'}>{a.outcome}</Badge>
                    </td>
                    <td className="py-2.5 pr-3 font-mono font-semibold">{a.code}</td>
                    <td className="py-2.5 pr-3 whitespace-nowrap text-[var(--text-muted)]">
                      {a.httpStatusCode ?? '-'} • {a.durationMs}ms ({a.attemptsMade}x)
                    </td>
                    <td className="py-2.5 pr-3 font-mono text-emerald-400">{a.erpPedidoId ?? '—'}</td>
                    <td className="py-2.5 text-[var(--text-muted)] max-w-md">{a.message}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  );
}
