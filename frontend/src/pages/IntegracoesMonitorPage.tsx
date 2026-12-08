import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Activity,
  AlertTriangle,
  CheckCircle2,
  Clock,
  Wifi,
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

export function IntegracoesMonitorPage() {
  const qc = useQueryClient();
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

  const handleReprocessAll = async () => {
    setReprocessing(true);
    setBannerMsg(null);
    try {
      const res = await api.reprocessPendingIntegrations();
      setBannerMsg(res.message);
      await qc.invalidateQueries({ queryKey: ['admin-integration-summary'] });
      await qc.invalidateQueries({ queryKey: ['local-orders'] });
    } catch (err) {
      setBannerMsg(err instanceof Error ? err.message : 'Falha ao acionar reprocessamento.');
    } finally {
      setReprocessing(false);
    }
  };

  const p = panelQuery.data;
  const s = summaryQuery.data;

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
              Integração nativa Nereus (DataSnap • ProcPedido).{' '}
              {s?.erpWriteEnabled
                ? 'Envio comercial habilitado.'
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
              <Server className={`h-4 w-4 ${p.nereusReachable ? 'text-emerald-400' : 'text-amber-400'}`} />
            </div>
            <p className="mt-1.5 text-base font-extrabold text-sky-400">
              {p.nereusReachable ? 'Porta acessível' : 'Sem resposta TCP'}
            </p>
            <p className="mt-0.5 truncate text-[11px] text-[var(--text-muted)]">{p.nereusProtocol} • {p.nereusServiceDetected ? 'Processo local detectado' : 'Processo local não detectado'}</p>
          </Card>

          <Card className="p-3.5">
            <div className="flex items-center justify-between text-xs text-[var(--text-muted)]">
              <span>Rede privada NetBird</span>
              <Wifi className={`h-4 w-4 ${p.netbirdConnected ? 'text-emerald-400' : 'text-amber-400'}`} />
            </div>
            <p className="mt-1.5 text-base font-extrabold">
              {p.netbirdStatus ?? 'Status indisponível'}
            </p>
            <p className="mt-0.5 text-[11px] text-[var(--text-muted)]">
              Contas habilitadas: {p.usuariosAtivos}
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

      {p && (
        <Card className="p-4">
          <h3 className="text-base font-bold">Acesso em celulares e tablets</h3>
          <p className="mt-1 text-xs text-[var(--text-muted)]">
            {p.netbirdFqdn || 'Nome privado não detectado'}{p.netbirdIp ? ' • ' + p.netbirdIp : ''}
          </p>
          {p.accessUrl && p.accessQrPng ? (
            <div className="mt-3 flex flex-wrap items-start gap-4">
              <img className="w-40 rounded-lg bg-white p-2" alt="QR Code de acesso WDTECH" src={`data:image/png;base64,${p.accessQrPng}`} />
              <div className="min-w-0 flex-1 space-y-2">
                <a className="break-all text-sm font-medium text-sky-400 underline" href={p.accessUrl} target="_blank" rel="noreferrer">{p.accessUrl}</a>
                <div><a className="text-sm text-sky-400 underline" href={`data:image/png;base64,${p.accessQrPng}`} download="WDTECH-QR.png">Baixar QR Code</a></div>
                <p className="text-xs text-[var(--text-muted)]">Conecte o dispositivo à rede autorizada antes de acessar. {p.accessUrl.startsWith('http:') ? 'HTTP privado: teste de acesso, não instalação PWA HTTPS.' : 'Valide o certificado e o acesso no dispositivo antes de instalar.'}</p>
              </div>
            </div>
          ) : <p className="mt-2 text-sm text-[var(--text-muted)]">Nenhum endereço de acesso detectado. Confira a conexão NetBird ou configure WDTECH_ACCESS_URL no servidor.</p>}
          <p className="mt-3 text-[11px] text-[var(--text-muted)]">Estado do agente NetBird e teste TCP do DataSnap; não comprovam que um pedido será aceito pelo ERP.</p>
        </Card>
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

    </div>
  );
}
