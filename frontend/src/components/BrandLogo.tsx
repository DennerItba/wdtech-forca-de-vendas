import { cn } from '@/lib/utils';

type LogoSize = 'xs' | 'sm' | 'md' | 'lg' | 'xl';

const sizeMap: Record<LogoSize, { box: string; src: string }> = {
  xs: { box: 'h-9 w-9', src: '/branding/logo-128.png' },
  sm: { box: 'h-11 w-11', src: '/branding/logo-128.png' },
  md: { box: 'h-14 w-14', src: '/branding/logo-256.png' },
  lg: { box: 'h-24 w-24', src: '/branding/logo-256.png' },
  xl: { box: 'h-32 w-32', src: '/branding/logo-256.png' },
};

interface BrandLogoProps {
  size?: LogoSize;
  className?: string;
  priority?: boolean;
}

/**
 * Renderiza a logomarca oficial WDTECH (logo principal.png) sem deformacao ou alteracao de cores.
 */
export function BrandLogo({ size = 'md', className, priority }: BrandLogoProps) {
  const cfg = sizeMap[size];
  return (
    <div
      className={cn(
        'relative shrink-0 overflow-hidden rounded-full bg-[#030817] ring-1 ring-[#00C8FF]/25 shadow-md shadow-[#005BFF]/20',
        cfg.box,
        className
      )}
    >
      <img
        src={cfg.src}
        alt="WDTECH — A tecnologia em suas mãos."
        className="h-full w-full object-contain select-none"
        draggable={false}
        loading={priority ? 'eager' : 'lazy'}
      />
    </div>
  );
}

export function BrandSplashScreen({ label = 'Inicializando sistema...' }: { label?: string }) {
  return (
    <div className="fixed inset-0 z-[100] flex flex-col items-center justify-center bg-[#030817] px-6 text-[#E8EDF5]">
      <div className="pointer-events-none absolute -left-24 -top-24 h-80 w-80 rounded-full bg-[#005BFF]/20 blur-[110px]" />
      <div className="pointer-events-none absolute -bottom-24 -right-24 h-80 w-80 rounded-full bg-[#7928FF]/20 blur-[110px]" />

      <div className="relative z-10 flex flex-col items-center text-center animate-fade-in">
        <BrandLogo size="xl" priority className="h-36 w-36 ring-[#00C8FF]/35 shadow-xl shadow-[#005BFF]/25" />
        <div className="mt-5 inline-flex items-center rounded-full border border-[#00C8FF]/25 bg-[#005BFF]/15 px-3.5 py-1 text-[11px] font-bold uppercase tracking-[0.22em] text-[#00C8FF]">
          Força de Vendas
        </div>
        <p className="mt-2 text-xs text-[#E8EDF5]/70">{label}</p>
        <div className="mt-5 h-1 w-48 overflow-hidden rounded-full bg-white/10">
          <div className="h-full w-2/3 animate-pulse rounded-full bg-gradient-to-r from-[#00C8FF] via-[#005BFF] to-[#7928FF]" />
        </div>
      </div>
    </div>
  );
}

export function BrandLoadingState({ message = 'Carregando dados...' }: { message?: string }) {
  return (
    <div className="flex flex-col items-center justify-center py-16 text-center animate-fade-in">
      <BrandLogo size="md" className="animate-pulse ring-[#00C8FF]/35" />
      <p className="mt-3 text-sm font-semibold text-[var(--text-primary)]">WDTECH • Força de Vendas</p>
      <p className="mt-1 text-xs text-[var(--text-muted)]">{message}</p>
    </div>
  );
}
