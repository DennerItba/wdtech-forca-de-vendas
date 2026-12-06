import { useQuery } from '@tanstack/react-query';
import { CheckCircle2, Cpu, Globe, ShieldCheck, Smartphone } from 'lucide-react';
import { BrandLogo } from '@/components/BrandLogo';
import { Badge, Card } from '@/components/ui/primitives';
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
  const healthQuery = useQuery<HealthStatus>({
    queryKey: ['health'],
    queryFn: async () => {
      const base = getServerBaseUrl();
      const res = await fetch(`${base}/api/health`);
      if (!res.ok) throw new Error('API indisponível');
      return (await res.json()) as HealthStatus;
    },
    retry: 1,
  });

  const serverUrl = getServerBaseUrl() || window.location.origin;

  return (
    <div className="mx-auto max-w-3xl space-y-5 animate-fade-in">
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
            <Badge tone="blue">Versão {healthQuery.data?.version ?? '1.0.0-rc.1'}</Badge>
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
              <span className="font-semibold">Nereus / ANSG (Read-Only)</span>
            </div>
          </div>
        </Card>

        <Card className="p-5 space-y-3">
          <div className="flex items-center gap-2 text-sm font-bold">
            <Cpu className="h-4 w-4 text-[#7928FF]" />
            <span>Ambiente e Servidor</span>
          </div>
          <div className="space-y-2 text-xs">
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
