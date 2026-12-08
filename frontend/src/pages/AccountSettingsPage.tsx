import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import type { UserProfile } from '@/types/api';

export function AccountSettingsPage({ user, onBack, onRelogin }: {
  user: UserProfile;
  onBack: () => void;
  onRelogin: () => void;
}) {
  const [targetId, setTargetId] = useState(user.id);
  const [username, setUsername] = useState(user.username);
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const [failed, setFailed] = useState(false);
  const users = useQuery({
    queryKey: ['app-credential-users', user.id],
    queryFn: api.listAppUsers,
    enabled: user.role === 'Admin',
    retry: false,
  });
  const choices = users.data ?? [user];
  const selectUser = (id: number) => {
    const selected = choices.find(x => x.id === id);
    if (!selected) return;
    setTargetId(id);
    setUsername(selected.username);
    setCurrentPassword('');
    setNewPassword('');
    setConfirm('');
    setMessage('');
  };
  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setMessage('');
    setFailed(false);
    if (newPassword !== confirm) {
      setFailed(true);
      setMessage('As novas senhas não coincidem.');
      return;
    }
    if (newPassword && (newPassword.length < 12 || newPassword.length > 128)) {
      setFailed(true);
      setMessage('Use uma senha de 12 a 128 caracteres.');
      return;
    }
    setBusy(true);
    try {
      const result = await api.changeCredentials({ userId: targetId, username, currentPassword, newPassword: newPassword || undefined });
      if (result.requiresLogin) {
        onRelogin();
        return;
      }
      setMessage('Credenciais atualizadas. O usuário deverá entrar novamente.');
      void users.refetch();
    } catch (error) {
      setFailed(true);
      setMessage(error instanceof Error ? error.message : 'Não foi possível alterar as credenciais.');
    } finally {
      setBusy(false);
      setCurrentPassword('');
      setNewPassword('');
      setConfirm('');
    }
  };

  return (
    <Card className="mx-auto max-w-xl space-y-4 p-5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="text-base font-bold">Usuário e senha WDTECH</h2>
        <Button type="button" variant="secondary" size="sm" onClick={onBack}>Voltar</Button>
      </div>
      <p className="text-xs text-[var(--text-muted)]">Altere o acesso ao aplicativo, sem modificar o login do PostgreSQL ou do Nereus.</p>
      {user.role === 'Admin' && (
        <div>
          <label className="mb-1 block text-xs font-semibold" htmlFor="account-target">Conta ativa</label>
          <select id="account-target" disabled={busy} value={targetId} onChange={e => selectUser(Number(e.target.value))}
            className="w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] p-2 text-sm">
            {choices.map(x => <option key={x.id} value={x.id}>{x.nome} — {x.username} ({x.role})</option>)}
          </select>
          {users.isError && <p className="text-xs text-amber-400">Não foi possível listar outras contas. Sua conta permanece disponível.</p>}
        </div>
      )}
      <form className="space-y-3" onSubmit={submit} autoComplete="off">
        <label className="block text-xs font-semibold">Nome de usuário
          <Input value={username} onChange={e => setUsername(e.target.value)} required minLength={3} maxLength={64} disabled={busy} autoComplete="off" />
        </label>
        <label className="block text-xs font-semibold">Sua senha atual
          <Input type="password" value={currentPassword} onChange={e => setCurrentPassword(e.target.value)} required disabled={busy} autoComplete="current-password" />
        </label>
        <label className="block text-xs font-semibold">Nova senha (opcional ao alterar apenas o usuário)
          <Input type="password" value={newPassword} onChange={e => setNewPassword(e.target.value)} disabled={busy} maxLength={128} autoComplete="new-password" />
        </label>
        <label className="block text-xs font-semibold">Confirme a nova senha
          <Input type="password" value={confirm} onChange={e => setConfirm(e.target.value)} disabled={busy} maxLength={128} autoComplete="new-password" />
        </label>
        <p className="text-xs text-[var(--text-muted)]">Use uma senha exclusiva com pelo menos 12 caracteres. As sessões anteriores da conta alterada serão encerradas.</p>
        {message && <p role="status" className={`text-sm ${failed ? 'text-rose-400' : 'text-emerald-400'}`}>{message}</p>}
        <Button type="submit" className="w-full" disabled={busy}>{busy ? 'Salvando...' : 'Salvar alterações'}</Button>
      </form>
    </Card>
  );
}
