import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { AlertTriangle, CheckCircle2, Cpu, GitCommitHorizontal, Globe, RefreshCw, ShieldCheck, Smartphone } from 'lucide-react';
import { BrandLogo } from '@/components/BrandLogo';
import { Badge, Button, Card } from '@/components/ui/primitives';
import { getServerBaseUrl } from '@/lib/api';
import type { UserProfile } from '@/types/api';

interface HealthStatus {
  service: string;
  version: string;
  status: string;
  erpWriteEnabled: boolean;
}

interface SobrePageProps {
  user: UserProfile;
  isOnline: boolean;
}

export function SobrePage({ user, isOnline }: SobrePageProps) {
  const [updatingApp, setUpdatingApp] = useState(false);

  const healthQuery = useQuery<HealthStatus>({
    queryKey: ['health'],
    queryFn: async () => {
      const base = getServerBaseUrl();
      const res = await fetch(`${base}/api/health`, { cache: 'no-store' });
      if (!res.ok) throw new Error('API indisponível');
      return (await res.json()) as HealthStatus;
    },
    retry: 1,
  });

  const appVersion = typeof __APP_VERSION__ !== 'undefined' ? __APP_VERSION__ : '2.0.0';
  const gitCommit = typeof __GIT_COMMIT__ !== 'undefined' ? __GIT_COMMIT__ : 'local';
  const buildDateIso = typeof __BUILD_DATE__ !== 'undefined' ? __BUILD_DATE__ : '';
  const buildDateFormatted = buildDateIso
    ? new Date(buildDateIso).toLocaleString('pt-BR')
    : '—';

  const apiVersion = healthQuery.data?.version;
  const hasVersionMismatch = Boolean(apiVersion && apiVersion !== appVersion);
  const serverUrl = getServerBaseUrl() || window.location.origin;

  // Atualiza Service Worker e caches HTTP da PWA sem apagar IndexedDB (pedidos offline preservados)
  const handleSafeRefreshApp = async () => {
    setUpdatingApp(true);
    try {
      if ('serviceWorker' in navigator) {
        const regs = await navigator.serviceWorker.getRegistrations();
        await Promise.all(regs.map((r) => r.unregister()));
      }
      if ('caches' in window) {
        const keys = await caches.keys();
        await Promise.all(keys.map((k) => caches.delete(k)));
      }
    } finally {
      window.location.reload();
    }
  };

  return (
    <div className="mx-auto max-w-3xl space-y-5 animate-fade-in">
      {hasVersionMismatch && (
        <Card className="flex flex-wrap items-center justify-between gap-3 border-amber-500/40 bg-amber-500/10 p-4 text-xs">
          <div className="flex items-center gap-2.5 text-amber-200">
            <AlertTriangle className="h-4 w-4 shrink-0 text-amber-400" />
            <span>
              Divergência de versão detectada: Aplicativo <strong>v{appVersion}</strong> × Servidor{' '}
              <strong>v{apiVersion}</strong>. Atualize o aplicativo para carregar a versão mais recente (seus pedidos offline serão preservados).
            </span>
          </div>
          <Button size="sm" variant="primary" disabled={updatingApp} onClick={handleSafeRefreshApp}>
            <RefreshCw className="h-3.5 w-3.5" />
            {updatingApp ? 'Atualizando...' : 'Atualizar Aplicativo'}
          </Button>
        </Card>
      )}

      <Card className="relative overflow-hidden border-[#00C8FF]/20 bg-[#030817] p-8 text-center text-[#E8EDF5]">
        <div className="pointer-events-none absolute -left-20 -top-20 h-64 w-64 rounded-full bg-[#005BFF]/20 blur-[90px]" />
        <div className="pointer-events-none absolute -bottom-20 -right-20 h-64 w-64 rounded-full bg-[#7928FF]/20 blur-[90px]" />

        <div className="relative z-10 flex flex-col items-center">
          <BrandLogo size="xl" priority className="h-36 w-36 ring-[#00C8FF]/35" />
          <div className="mt-5 inline-flex items-center rounded-full border border-[#00C8FF]/30 bg-[#005BFF]/15 px-4 py-1 text-xs font-bold uppercase tracking-[0.22em] text-[#00C8FF]">
            Força de Vendas
          </div>
          <h2 className="mt-3 text-2xl font-extrabold tracking-tight text-[#E8EDF5]">
            WDTECH Força de Vendas
          </h2>
          <p className="mt-1 text-sm text-[#E8EDF5]/75">A tecnologia em suas mãos.</p>

          <div className="mt-4 flex flex-wrap items-center justify-center gap-2">
            <Badge tone="blue">Versão {appVersion}</Badge>
            <Badge tone={isOnline ? 'emerald' : 'amber'}>
              {isOnline ? 'Conectado' : 'Modo Offline'}
            </Badge>
            <Badge tone={healthQuery.data?.erpWriteEnabled ? 'emerald' : 'amber'}>
              {healthQuery.data?.erpWriteEnabled ? 'Integração Nereus Ativa' : 'Envio Pausado'}
            </Badge>
          </div>
        </div>
      </Card>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <Card className="p-5 space-y-3">
          <div className="flex items-center gap-2 text-sm font-bold">
            <ShieldCheck className="h-4 w-4 text-[#00C8FF]" />
            <span>Sessão e Segurança</span>
          </div>
          <div className="space-y-2 text-xs">
            <div className="flex justify-between">
              <span className="text-[var(--text-muted)]">Usuário</span>
              <span className="font-semibold">{user.nome}</span>
            </div>
            <div className="flex justify-between">
              <span className="text-[var(--text-muted)]">Perfil</span>
              <span className="font-semibold">{user.role}</span>
            </div>
            <div className="flex justify-between">
              <span className="text-[var(--text-muted)]">Empresa / Vendedor</span>
              <span className="font-semibold">
                Emp #{user.idEmp} • Ven #{user.idVen}
              </span>
            </div>
            <div className="flex justify-between">
              <span className="text-[var(--text-muted)]">Integração ERP</span>
              <span className="font-semibold">Nereus Integrado</span>
            </div>
          </div>
        </Card>

        <Card className="p-5 space-y-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-sm font-bold">
              <Cpu className="h-4 w-4 text-[#7928FF]" />
              <span>Controle de Versão</span>
            </div>
            <Button size="sm" variant="ghost" disabled={updatingApp} onClick={handleSafeRefreshApp}>
              <RefreshCw className="h-3.5 w-3.5" />
              Verificar
            </Button>
          </div>
          <div className="space-y-2 text-xs">
            <div className="flex items-center justify-between gap-2">
              <span className="text-[var(--text-muted)]">Versão do Aplicativo</span>
              <span className="font-mono font-semibold">v{appVersion}</span>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span className="text-[var(--text-muted)]">Versão da API</span>
              <span className="font-mono font-semibold">
                {apiVersion ? `v${apiVersion}` : isOnline ? 'verificando...' : 'offline'}
              </span>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span className="text-[var(--text-muted)] flex items-center gap-1">
                <GitCommitHorizontal className="h-3.5 w-3.5" /> Commit GitHub
              </span>
              <span className="font-mono font-semibold">{gitCommit}</span>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span className="text-[var(--text-muted)]">Compilação</span>
              <span className="font-semibold">{buildDateFormatted}</span>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span className="text-[var(--text-muted)] flex items-center gap-1">
                <Globe className="h-3.5 w-3.5" /> Servidor
              </span>
              <span className="truncate font-mono text-[11px] font-semibold">{serverUrl}</span>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span className="text-[var(--text-muted)] flex items-center gap-1">
                <Smartphone className="h-3.5 w-3.5" /> Plataformas
              </span>
              <span className="font-semibold">Web • PWA • Android • iOS</span>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span className="text-[var(--text-muted)] flex items-center gap-1">
                <CheckCircle2 className="h-3.5 w-3.5 text-emerald-400" /> Status API
              </span>
              <span className="font-semibold capitalize">
                {healthQuery.data?.status ?? (isOnline ? 'verificando...' : 'offline')}
              </span>
            </div>
          </div>
        </Card>
      </div>
    </div>
  );
}
