import { useState } from 'react';
import { Lock, Server, ShieldCheck, User } from 'lucide-react';
import { BrandLogo } from '@/components/BrandLogo';
import { Button, Input } from '@/components/ui/primitives';
import { api, getServerBaseUrl, saveSession, setServerBaseUrl } from '@/lib/api';
import type { UserProfile } from '@/types/api';

interface LoginPageProps {
  onLoginSuccess: (user: UserProfile) => void;
  initialNotice?: string | null;
}

export function LoginPage({ onLoginSuccess, initialNotice }: LoginPageProps) {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [serverUrl, setServerUrl] = useState(() => getServerBaseUrl());
  const [showServerCfg, setShowServerCfg] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setLoading(true);
    setError(null);
    setServerBaseUrl(serverUrl);
    try {
      const res = await api.login(username, password);
      saveSession(res);
      onLoginSuccess(res.user);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Falha na autenticação.');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="relative flex min-h-screen items-center justify-center overflow-hidden bg-[#030817] p-4 text-[#E8EDF5]">
      <div className="pointer-events-none absolute -left-32 -top-32 h-96 w-96 rounded-full bg-[#005BFF]/20 blur-[120px]" />
      <div className="pointer-events-none absolute -bottom-32 -right-32 h-96 w-96 rounded-full bg-[#7928FF]/20 blur-[120px]" />

      <div className="relative z-10 w-full max-w-md rounded-3xl border border-[#00C8FF]/20 bg-[#081126]/92 p-7 shadow-2xl shadow-[#005BFF]/15 backdrop-blur-xl animate-fade-in">
        <div className="mb-6 flex flex-col items-center text-center">
          <BrandLogo size="xl" priority className="mb-4 h-36 w-36 ring-[#00C8FF]/35 shadow-xl shadow-[#005BFF]/25" />
          <span className="inline-flex items-center rounded-full border border-[#00C8FF]/30 bg-[#005BFF]/15 px-3.5 py-1 text-[11px] font-bold uppercase tracking-[0.22em] text-[#00C8FF]">
            Força de Vendas
          </span>
          <h1 className="mt-2.5 text-xl font-extrabold tracking-tight text-[#E8EDF5]">
            WDTECH Força de Vendas
          </h1>
          <p className="mt-0.5 text-xs text-[#E8EDF5]/70">A tecnologia em suas mãos.</p>
        </div>

        <p className="mb-4 text-center text-sm text-[#E8EDF5]/80">Entre com seu usuário e senha. Seu vendedor será identificado automaticamente.</p>
        <form onSubmit={handleSubmit} className="space-y-4">
          <div>
            <label className="mb-1.5 block text-xs font-semibold text-[#E8EDF5]/80">Usuário</label>
            <div className="relative">
              <User className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[#00C8FF]/75" />
              <Input
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                placeholder="Seu usuário" 
                autoComplete="username" autoCapitalize="none" spellCheck={false}
                className="pl-9 bg-[#0F1C3A]/85 border-[#00C8FF]/20 text-[#E8EDF5]"
                required
              />
            </div>
          </div>

          <div>
            <label className="mb-1.5 block text-xs font-semibold text-[#E8EDF5]/80">Senha</label>
            <div className="relative">
              <Lock className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[#00C8FF]/75" />
              <Input
                type="password"
                autoComplete="current-password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="••••••••"
                className="pl-9 bg-[#0F1C3A]/85 border-[#00C8FF]/20 text-[#E8EDF5]"
                required
              />
            </div>
          </div>

          {initialNotice && !error && (
            <p className="rounded-xl border border-amber-500/40 bg-amber-500/15 p-2.5 text-xs text-amber-200">
              {initialNotice}
            </p>
          )}

          {error && (
            <p className="rounded-xl border border-rose-500/40 bg-rose-500/15 p-2.5 text-xs text-rose-200">
              {error}
            </p>
          )}

          <Button type="submit" size="lg" className="w-full" disabled={loading}>
            {loading ? 'Autenticando...' : 'Entrar'}
          </Button>

          <div className="pt-1 text-center">
            <button
              type="button"
              onClick={() => setShowServerCfg((v) => !v)}
              className="inline-flex items-center gap-1.5 text-xs text-[#00C8FF]/85 hover:text-[#00C8FF] cursor-pointer"
            >
              <Server className="h-3.5 w-3.5" />
              {showServerCfg ? 'Ocultar endereço do servidor' : 'Configurar endereço do servidor (App Mobile)'}
            </button>
          </div>

          {showServerCfg && (
            <div className="rounded-xl border border-[#00C8FF]/20 bg-[#030817]/80 p-3">
              <label className="mb-1 block text-[11px] font-semibold text-[#E8EDF5]/80">
                URL do Servidor WDTECH (vazio = mesma origem)
              </label>
              <Input
                value={serverUrl}
                onChange={(e) => setServerUrl(e.target.value)}
                placeholder="http://192.168.1.11:5080 ou https://vendas.dominio.com.br"
                className="h-9 bg-[#0F1C3A]/85 border-[#00C8FF]/20 text-xs text-[#E8EDF5]"
              />
            </div>
          )}
        </form>

        <div className="mt-6 flex items-center justify-center gap-2 rounded-xl border border-[#00C8FF]/15 bg-[#030817]/75 px-3 py-2 text-[11px] text-[#E8EDF5]/70">
          <ShieldCheck className="h-4 w-4 text-emerald-400 shrink-0" />
          <span>Autenticação JWT • Integrado em modo seguro ao ERP Nereus</span>
        </div>
      </div>
    </div>
  );
}
