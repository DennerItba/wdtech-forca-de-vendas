import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Activity,
  CheckCircle2,
  Database,
  Monitor,
  Save,
  Shield,
  ShieldAlert,
  Wifi,
} from 'lucide-react';
import { Badge, Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import type { ErpDiagnostics } from '@/types/api';

export function AdminConfigPage() {
  const qc = useQueryClient();
  const [host, setHost] = useState('localhost');
  const [port, setPort] = useState(5432);
  const [database, setDatabase] = useState('ansg');
  const [username, setUsername] = useState('postgres');
  const [password, setPassword] = useState('');
  const [empresaId, setEmpresaId] = useState(1);
  const [estacaoId, setEstacaoId] = useState<number | null>(null);
  const [pdvSelecionadoId, setPdvSelecionadoId] = useState<number | null>(null);
  const [saving, setSaving] = useState(false);
  const [testing, setTesting] = useState(false);
  const [diag, setDiag] = useState<ErpDiagnostics | null>(null);
  const [msg, setMsg] = useState<{ tone: 'info' | 'error'; text: string } | null>(null);

  const cfgQuery = useQuery({
    queryKey: ['admin-erp-config'],
    queryFn: api.getAdminConfig,
    retry: false,
  });

  const estacoesQuery = useQuery({
    queryKey: ['admin-estacoes', empresaId],
    queryFn: () => api.getAdminEstacoes(empresaId),
    enabled: empresaId > 0,
    retry: false,
  });

  const pdvPagamentosQuery = useQuery({
    queryKey: ['admin-estacao-pagamentos', estacaoId],
    queryFn: () => api.getAdminEstacaoPagamentos(estacaoId!),
    enabled: estacaoId !== null && estacaoId > 0,
    retry: false,
  });

  const auditQuery = useQuery({
    queryKey: ['admin-audit'],
    queryFn: api.getAuditLogs,
    retry: false,
  });

  useEffect(() => {
    if (cfgQuery.data) {
      setHost(cfgQuery.data.host);
      setPort(cfgQuery.data.port);
      setDatabase(cfgQuery.data.database);
      setUsername(cfgQuery.data.username);
      setEmpresaId(cfgQuery.data.empresaId);
      setEstacaoId(cfgQuery.data.estacaoId ?? null);
      setPdvSelecionadoId(cfgQuery.data.pdvSelecionadoId ?? null);
    }
  }, [cfgQuery.data]);

  const selectedEstacao = (estacoesQuery.data ?? []).find((e) => e.idPdv === estacaoId) ?? null;

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setMsg(null);
    try {
      await api.saveAdminConfig({
        host,
        port,
        database,
        username,
        password: password || undefined,
        empresaId,
        estacaoId,
        pdvSelecionadoId,
      });
      setPassword('');
      setMsg({
        tone: 'info',
        text: 'Configuração do PostgreSQL ANSG, estação de origem e PDV salvos com criptografia AES-256-GCM no servidor local.',
      });
      cfgQuery.refetch();
      auditQuery.refetch();
      qc.invalidateQueries({ queryKey: ['contexto-comercial'] });
      qc.invalidateQueries({ queryKey: ['pagamentos'] });
    } catch (err) {
      setMsg({
        tone: 'error',
        text: err instanceof Error ? err.message : 'Erro ao salvar configuração do ANSG.',
      });
    } finally {
      setSaving(false);
    }
  };

  const handleTest = async () => {
    setTesting(true);
    setMsg(null);
    try {
      const res = await api.testAdminConnection({
        host,
        port,
        database,
        username,
        password: password || undefined,
        empresaId,
      });
      setDiag(res);
    } catch (err) {
      setMsg({
        tone: 'error',
        text: err instanceof Error ? err.message : 'Erro ao testar conexão com o PostgreSQL ANSG.',
      });
    } finally {
      setTesting(false);
    }
  };

  return (
    <div className="space-y-5 animate-fade-in">
      <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
        {/* Formulário PostgreSQL ANSG */}
        <Card className="p-5">
          <div className="mb-4 flex items-center justify-between">
            <div className="flex items-center gap-2">
              <Database className="h-5 w-5 text-sky-400" />
              <div>
                <h2 className="text-base font-bold">Conexão PostgreSQL ANSG (Nereus)</h2>
                <p className="text-xs text-[var(--text-muted)]">
                  Credenciais permanecem cifradas exclusivamente no servidor local.
                </p>
              </div>
            </div>
            <Badge tone={cfgQuery.data?.erpWriteEnabled ? 'emerald' : 'amber'}>
              {cfgQuery.data?.erpWriteEnabled ? 'Integração Nereus Ativa' : 'Envio Pausado'}
            </Badge>
          </div>

          <form onSubmit={handleSave} className="space-y-3">
            <div className="grid grid-cols-3 gap-3">
              <div className="col-span-2">
                <label className="mb-1 block text-xs font-semibold">IP ou Servidor</label>
                <Input value={host} onChange={(e) => setHost(e.target.value)} required />
              </div>
              <div>
                <label className="mb-1 block text-xs font-semibold">Porta</label>
                <Input
                  type="number"
                  value={port}
                  onChange={(e) => setPort(Number(e.target.value) || 5432)}
                  required
                />
              </div>
            </div>

            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="mb-1 block text-xs font-semibold">Banco de Dados</label>
                <Input value={database} onChange={(e) => setDatabase(e.target.value)} required />
              </div>
              <div>
                <label className="mb-1 block text-xs font-semibold">Empresa (id_emp)</label>
                <Input
                  type="number"
                  min={1}
                  value={empresaId}
                  onChange={(e) => setEmpresaId(Number(e.target.value) || 1)}
                  required
                />
              </div>
            </div>

            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="mb-1 block text-xs font-semibold">Usuário</label>
                <Input value={username} onChange={(e) => setUsername(e.target.value)} required />
              </div>
              <div>
                <label className="mb-1 block text-xs font-semibold">
                  Senha {cfgQuery.data?.hasPassword ? '(mantida se vazio)' : ''}
                </label>
                <Input
                  type="password"
                  placeholder="••••••••"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                />
              </div>
            </div>

            {/* Seleção de Estação e PDV Nereus (C_MB_TB_PDV / public.tb_pdv) vinculados à Empresa */}
            <div className="rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-3 space-y-2.5">
              <div>
                <label className="mb-1 flex items-center gap-1.5 text-xs font-semibold">
                  <Monitor className="h-3.5 w-3.5 text-[#00C8FF]" />
                  Estação / PDV de Origem (ID_PDV / ID_PDV_ORIGEM — Empresa #{empresaId})
                </label>
                <select
                  value={estacaoId ?? ''}
                  onChange={(e) => setEstacaoId(Number(e.target.value) || null)}
                  className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2.5 text-xs text-[var(--text-primary)]"
                >
                  <option value="">Selecione a estação vinculada a esta empresa...</option>
                  {(estacoesQuery.data ?? []).map((est) => (
                    <option key={est.idPdv} value={est.idPdv}>
                      #{est.idPdv} • Estação {est.nro} ({est.tipo}) — {est.nomePc}
                      {est.ip ? ` [${est.ip}]` : ''} {est.ativo ? '• ATIVA' : '• INATIVA'}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label className="mb-1 flex items-center gap-1.5 text-xs font-semibold">
                  <Monitor className="h-3.5 w-3.5 text-sky-400" />
                  PDV Selecionado / Destino (ID_PDV_SELECIONADO — opcional)
                </label>
                <select
                  value={pdvSelecionadoId ?? ''}
                  onChange={(e) => setPdvSelecionadoId(Number(e.target.value) || null)}
                  className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2.5 text-xs text-[var(--text-primary)]"
                >
                  <option value="">Padrão Balcão (Nulo — liberado para qualquer caixa/PDV)</option>
                  {(estacoesQuery.data ?? []).map((est) => (
                    <option key={est.idPdv} value={est.idPdv}>
                      #{est.idPdv} • PDV {est.nro} ({est.tipo}) — {est.nomePc}
                    </option>
                  ))}
                </select>
              </div>

              {selectedEstacao && (
                <div className="space-y-1.5 pt-1 text-[11px]">
                  <div className="flex flex-wrap gap-1.5">
                    <Badge tone={selectedEstacao.ativo ? 'emerald' : 'amber'}>
                      {selectedEstacao.tipo} #{selectedEstacao.nro} ({selectedEstacao.ativo ? 'Ativa' : 'Inativa'})
                    </Badge>
                    <Badge tone="slate">
                      Proc. Pgto Pedido: {selectedEstacao.procPgtoPed ? 'SIM' : 'NÃO'}
                    </Badge>
                    <Badge tone="slate">
                      Preço Especial: {selectedEstacao.prevalecePrcEspecial ? 'SIM' : 'NÃO'}
                    </Badge>
                    <Badge tone="slate">
                      Multiempresa: {selectedEstacao.qtdeMultiempresa ? 'SIM' : 'NÃO'}
                    </Badge>
                  </div>
                  {pdvPagamentosQuery.isError && (
                    <div className="rounded-lg border border-rose-500/35 bg-rose-500/10 p-2 text-rose-300">
                      Falha ao consultar formas de pagamento do PDV em public.tb_pdv_pgto. Nenhuma forma foi liberada por fallback.
                    </div>
                  )}
                  {pdvPagamentosQuery.data && (
                    <div className="rounded-lg border border-[var(--border-subtle)] bg-[var(--bg-surface)]/70 p-2">
                      <p className="mb-1 font-semibold text-[var(--text-secondary)]">
                        Formas de pagamento habilitadas para este PDV (C_MB_FN_PGTO): {pdvPagamentosQuery.data.length}
                      </p>
                      {pdvPagamentosQuery.data.length === 0 ? (
                        <p className="text-amber-300">
                          Nenhuma forma de pagamento vinculada a este PDV em public.tb_pdv_pgto.
                        </p>
                      ) : (
                        <div className="flex flex-wrap gap-1">
                          {pdvPagamentosQuery.data.slice(0, 10).map((pg) => (
                            <Badge key={pg.idPgto} tone="blue">
                              {pg.descricao}
                            </Badge>
                          ))}
                          {pdvPagamentosQuery.data.length > 10 && (
                            <Badge tone="slate">+{pdvPagamentosQuery.data.length - 10} mais</Badge>
                          )}
                        </div>
                      )}
                    </div>
                  )}
                </div>
              )}
            </div>

            {cfgQuery.isError && (
              <p className="rounded-xl border border-rose-500/35 bg-rose-500/15 p-2.5 text-xs text-rose-300">
                {cfgQuery.error instanceof Error
                  ? cfgQuery.error.message
                  : 'Não foi possível carregar a configuração do ANSG.'}
              </p>
            )}

            {msg && (
              <p
                className={`rounded-xl border p-2.5 text-xs ${
                  msg.tone === 'error'
                    ? 'border-rose-500/35 bg-rose-500/15 text-rose-300'
                    : 'border-emerald-500/30 bg-emerald-500/10 text-emerald-300'
                }`}
              >
                {msg.text}
              </p>
            )}

            <div className="flex flex-wrap gap-2 pt-2">
              <Button type="button" variant="secondary" onClick={handleTest} disabled={testing}>
                <Wifi className="h-4 w-4" />
                {testing ? 'Testando...' : 'Testar Conexão & Diagnóstico'}
              </Button>
              <Button type="submit" disabled={saving}>
                <Save className="h-4 w-4" />
                {saving ? 'Salvando...' : 'Salvar Configuração'}
              </Button>
            </div>
          </form>
        </Card>

        {/* Resultado do Diagnóstico */}
        <Card className="p-5">
          <div className="mb-4 flex items-center gap-2">
            <Activity className="h-5 w-5 text-sky-400" />
            <div>
              <h2 className="text-base font-bold">Diagnóstico em Tempo Real</h2>
              <p className="text-xs text-[var(--text-muted)]">
                Validação em transação READ ONLY nas tabelas reais do ANSG.
              </p>
            </div>
          </div>

          {!diag ? (
            <div className="flex flex-col items-center justify-center py-12 text-center text-xs text-[var(--text-muted)]">
              <Database className="mb-2 h-8 w-8 opacity-30" />
              Clique em <strong>Testar Conexão & Diagnóstico</strong> para inspecionar o PostgreSQL ANSG.
            </div>
          ) : (
            <div className="space-y-3 text-xs">
              <div className="flex items-center justify-between rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/50 p-3">
                <span className="flex items-center gap-2 font-bold">
                  {diag.connected ? (
                    <>
                      <CheckCircle2 className="h-4 w-4 text-emerald-400" /> Conectado com Sucesso
                    </>
                  ) : (
                    <>
                      <ShieldAlert className="h-4 w-4 text-rose-400" /> Falha na Conexão
                    </>
                  )}
                </span>
                <Badge tone={diag.connected ? 'emerald' : 'rose'}>{diag.latencyMs} ms</Badge>
              </div>

              {diag.errorMessage && (
                <p className="rounded-xl border border-rose-500/30 bg-rose-500/10 p-2.5 text-rose-300">
                  {diag.errorMessage}
                </p>
              )}

              {diag.connected && (
                <>
                  <p className="truncate text-[11px] text-[var(--text-muted)]">{diag.postgresVersion}</p>
                  <div className="flex flex-wrap items-center gap-2">
                    <Badge tone="blue">Usuário DB: {diag.connectedDatabaseUser || username}</Badge>
                    {diag.usingSuperuser ? (
                      <Badge tone="amber">
                        Alerta: conectado como superusuário — recomenda-se usuário exclusivo de leitura (wdtech_ro)
                      </Badge>
                    ) : (
                      <Badge tone="emerald">Usuário de leitura dedicado (não-superusuário)</Badge>
                    )}
                  </div>
                  <div className="grid grid-cols-2 gap-2.5 sm:grid-cols-3">
                    {[
                      ['Empresas Ativas', diag.empresasAtivas],
                      ['Clientes (fn_pes)', diag.clientesTotal],
                      ['Vendedores Ativos', diag.vendedoresAtivos],
                      ['Produtos Empresa', diag.produtosEmpresa],
                      ['Formas Pagamento', diag.formasPagamentoAtivas],
                      ['Histórico Pedidos', diag.pedidosHistorico],
                    ].map(([label, val]) => (
                      <div
                        key={String(label)}
                        className="rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 p-2.5"
                      >
                        <p className="text-[11px] text-[var(--text-muted)]">{label}</p>
                        <p className="mt-1 text-base font-extrabold text-sky-400">
                          {Number(val).toLocaleString('pt-BR')}
                        </p>
                      </div>
                    ))}
                  </div>
                </>
              )}
            </div>
          )}
        </Card>
      </div>

      {/* Trilha de Auditoria */}
      <Card className="p-5">
        <div className="mb-3 flex items-center gap-2">
          <Shield className="h-4 w-4 text-sky-400" />
          <h3 className="text-sm font-bold">Auditoria de Segurança e Operações</h3>
        </div>
        <div className="max-h-72 space-y-2 overflow-y-auto text-xs">
          {(auditQuery.data ?? []).map((log) => (
            <div
              key={log.id}
              className="flex flex-col justify-between gap-1 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/30 p-2.5 sm:flex-row sm:items-center"
            >
              <div>
                <Badge tone="blue" className="mr-2">
                  {log.action}
                </Badge>
                <span className="font-semibold">{log.username}</span>
                <span className="text-[var(--text-muted)]"> ({log.role}) — {log.details}</span>
              </div>
              <span className="shrink-0 text-[11px] text-[var(--text-muted)]">
                {new Date(log.timestampUtc).toLocaleString('pt-BR')}
              </span>
            </div>
          ))}
        </div>
      </Card>
    </div>
  );
}
