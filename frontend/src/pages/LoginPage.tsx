import { useState } from 'react';
import { Lock, Server, ShieldCheck, User, Zap } from 'lucide-react';
import { Button, Input } from '@/components/ui/primitives';
import { api, getServerBaseUrl, saveSession, setServerBaseUrl } from '@/lib/api';
import type { UserProfile } from '@/types/api';

interface LoginPageProps {
  onLoginSuccess: (user: UserProfile) => void;
}

export function LoginPage({ onLoginSuccess }: LoginPageProps) {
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
    <div className="relative flex min-h-screen items-center justify-center overflow-hidden bg-[#040D1E] p-4 text-white">
      <div className="pointer-events-none absolute -left-32 -top-32 h-96 w-96 rounded-full bg-[#007BFF]/25 blur-[120px]" />
      <div className="pointer-events-none absolute -bottom-32 -right-32 h-96 w-96 rounded-full bg-[#00E5FF]/20 blur-[120px]" />

      <div className="relative z-10 w-full max-w-md rounded-3xl border border-sky-400/20 bg-[#081833]/90 p-7 shadow-2xl backdrop-blur-xl animate-fade-in">
        <div className="mb-6 flex flex-col items-center text-center">
          <div className="mb-3 flex h-14 w-14 items-center justify-center rounded-2xl bg-gradient-to-br from-[#0066FF] to-[#00E5FF] shadow-lg shadow-sky-500/40">
            <Zap className="h-7 w-7 text-white" />
          </div>
          <span className="text-xs font-bold uppercase tracking-[0.25em] text-sky-400">WDTECH</span>
          <h1 className="mt-1 text-2xl font-extrabold tracking-tight">WDTECH Força de Vendas</h1>
          <p className="mt-1 text-xs text-sky-200/75">A tecnologia em suas mãos.</p>
        </div>

        <form onSubmit={handleSubmit} className="space-y-4">
          <div>
            <label className="mb-1.5 block text-xs font-semibold text-sky-100/80">Usuário</label>
            <div className="relative">
              <User className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-sky-400/70" />
              <Input
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                placeholder="admin, gerente ou vendedor"
                className="pl-9 bg-[#0E244A]/80 border-sky-400/25 text-white"
                required
              />
            </div>
          </div>

          <div>
            <label className="mb-1.5 block text-xs font-semibold text-sky-100/80">Senha</label>
            <div className="relative">
              <Lock className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-sky-400/70" />
              <Input
                type="password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="••••••••"
                className="pl-9 bg-[#0E244A]/80 border-sky-400/25 text-white"
                required
              />
            </div>
          </div>

          {error && (
            <p className="rounded-xl border border-rose-500/40 bg-rose-500/15 p-2.5 text-xs text-rose-200">
              {error}
            </p>
          )}

          <Button type="submit" size="lg" className="w-full" disabled={loading}>
            {loading ? 'Autenticando...' : 'Entrar no Sistema'}
          </Button>

          <div className="pt-1 text-center">
            <button
              type="button"
              onClick={() => setShowServerCfg((v) => !v)}
              className="inline-flex items-center gap-1.5 text-xs text-sky-300/80 hover:text-sky-200 cursor-pointer"
            >
              <Server className="h-3.5 w-3.5" />
              {showServerCfg ? 'Ocultar endereço do servidor' : 'Configurar endereço do servidor (App Mobile)'}
            </button>
          </div>

          {showServerCfg && (
            <div className="rounded-xl border border-sky-400/20 bg-[#06142E]/70 p-3">
              <label className="mb-1 block text-[11px] font-semibold text-sky-200/80">
                URL do Servidor WDTECH (vazio = mesma origem)
              </label>
              <Input
                value={serverUrl}
                onChange={(e) => setServerUrl(e.target.value)}
                placeholder="http://192.168.1.11:5080 ou https://vendas.dominio.com.br"
                className="h-9 bg-[#0E244A]/80 border-sky-400/25 text-xs text-white"
              />
            </div>
          )}
        </form>

        <div className="mt-6 flex items-center justify-center gap-2 rounded-xl border border-sky-400/15 bg-[#06142E]/70 px-3 py-2 text-[11px] text-sky-200/70">
          <ShieldCheck className="h-4 w-4 text-emerald-400 shrink-0" />
          <span>Autenticação JWT • Integrado em modo seguro ao ERP Nereus</span>
        </div>
      </div>
    </div>
  );
}
