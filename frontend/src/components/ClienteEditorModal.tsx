import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  AlertTriangle,
  CheckCircle2,
  MapPin,
  Save,
  ShieldCheck,
  UserPlus,
  UserRoundPen,
  X,
} from 'lucide-react';
import { Badge, Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import type { ClienteCadastro, UpsertClientePayload } from '@/types/api';

interface ClienteEditorModalProps {
  /** null = Novo Cliente; number = Editar Cliente existente */
  idPes: number | null;
  onClose: () => void;
  onSaved?: (cliente: ClienteCadastro, message: string) => void;
}

const SITUACOES_PESSOA = [
  { id: 4, label: 'ATIVO' },
  { id: 5, label: 'BLOQUEADO' },
  { id: 6, label: 'INATIVO' },
  { id: 7, label: 'INCOMPLETO' },
];

const CLASSIFICACAO_LABEL: Record<string, string> = {
  CLI: 'Cliente (CLI)',
  FOR: 'Fornecedor (FOR)',
  FUN: 'Funcionário (FUN)',
  TRA: 'Transportadora (TRA)',
  CRT: 'Cartão (CRT)',
  CRC: 'Convênio (CRC)',
};

export function ClienteEditorModal({ idPes, onClose, onSaved }: ClienteEditorModalProps) {
  const qc = useQueryClient();
  const isEdit = idPes !== null && idPes > 0;

  const [tipoFj, setTipoFj] = useState<'F' | 'J'>('J');
  const [razao, setRazao] = useState('');
  const [fantasia, setFantasia] = useState('');
  const [cpf, setCpf] = useState('');
  const [cnpj, setCnpj] = useState('');
  const [inscricaoEstadual, setInscricaoEstadual] = useState('');
  const [telefone, setTelefone] = useState('');
  const [whatsApp, setWhatsApp] = useState('');
  const [email, setEmail] = useState('');
  const [endereco, setEndereco] = useState('');
  const [numero, setNumero] = useState('');
  const [bairro, setBairro] = useState('');
  const [cep, setCep] = useState('');
  const [uf, setUf] = useState('MG');
  const [municipioBusca, setMunicipioBusca] = useState('');
  const [idMunicipio, setIdMunicipio] = useState<number | null>(null);
  const [municipioNome, setMunicipioNome] = useState('');
  const [idTipoSituacao, setIdTipoSituacao] = useState<number>(4);
  const [observacoes, setObservacoes] = useState('');
  const [adicionarCli, setAdicionarCli] = useState<boolean>(!isEdit);

  const [saving, setSaving] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const cadastroQuery = useQuery({
    queryKey: ['cliente-cadastro', idPes],
    queryFn: () => api.getClienteCadastro(idPes!),
    enabled: isEdit,
    retry: false,
  });

  const municipiosQuery = useQuery({
    queryKey: ['municipios', municipioBusca, uf],
    queryFn: () => api.searchMunicipios(municipioBusca || undefined, uf || undefined),
    enabled: municipioBusca.trim().length >= 2 || Boolean(uf),
    staleTime: 60_000,
  });

  useEffect(() => {
    const c = cadastroQuery.data;
    if (!c) return;
    setTipoFj(c.tipoFj === 'F' ? 'F' : 'J');
    setRazao(c.razao || '');
    setFantasia(c.fantasia || '');
    setCpf(c.cpf || '');
    setCnpj(c.cnpj || '');
    setInscricaoEstadual(c.inscricaoEstadual || '');
    setTelefone(c.telefone || '');
    setWhatsApp(c.whatsApp || '');
    setEmail(c.email || '');
    setEndereco(c.endereco || '');
    setNumero(c.numero || '');
    setBairro(c.bairro || '');
    setCep(c.cep || '');
    setIdMunicipio(c.idMunicipio ?? null);
    setMunicipioNome(c.municipio || '');
    setUf(c.uf || 'MG');
    setIdTipoSituacao(c.idTipoSituacao || 4);
    setObservacoes(c.observacoes || '');
    setAdicionarCli(!c.possuiCli);
  }, [cadastroQuery.data]);

  const cadastroAtual = cadastroQuery.data;
  const semCli = isEdit && cadastroAtual && !cadastroAtual.possuiCli;

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    setErrorMsg(null);

    const payload: UpsertClientePayload = {
      razao: razao.trim(),
      fantasia: fantasia.trim() || null,
      tipoFj,
      cpf: tipoFj === 'F' ? cpf.trim() : null,
      cnpj: tipoFj === 'J' ? cnpj.trim() : null,
      inscricaoEstadual: inscricaoEstadual.trim() || null,
      telefone: telefone.trim() || null,
      whatsApp: whatsApp.trim() || null,
      email: email.trim() || null,
      endereco: endereco.trim() || null,
      numero: numero.trim() || null,
      bairro: bairro.trim() || null,
      cep: cep.trim() || null,
      idMunicipio,
      municipio: municipioNome.trim() || null,
      uf: uf.trim().toUpperCase() || null,
      adicionarCli: isEdit ? adicionarCli : true,
      idTipoSituacao,
      observacoes: observacoes.trim() || null,
    };

    try {
      const res = isEdit
        ? await api.atualizarCliente(idPes!, payload)
        : await api.criarCliente(payload);

      await Promise.all([
        qc.invalidateQueries({ queryKey: ['clientes'] }),
        qc.invalidateQueries({ queryKey: ['clientes-cidades'] }),
        qc.invalidateQueries({ queryKey: ['dashboard'] }),
        qc.invalidateQueries({ queryKey: ['cliente-cadastro', res.cliente.idPes] }),
      ]);

      onSaved?.(res.cliente, res.message);
      onClose();
    } catch (err) {
      setErrorMsg(err instanceof Error ? err.message : 'Não foi possível salvar o cadastro no Nereus.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 p-3 backdrop-blur-sm">
      <Card className="flex max-h-[92vh] w-full max-w-3xl flex-col overflow-hidden border-[#00C8FF]/30">
        {/* Header */}
        <div className="flex items-center justify-between border-b border-[var(--border-subtle)] bg-gradient-to-r from-[#030817] via-[#0B1B3D] to-[#12163D] px-5 py-3.5 text-[#E8EDF5]">
          <div className="flex items-center gap-2.5">
            {isEdit ? (
              <UserRoundPen className="h-5 w-5 text-[#00C8FF]" />
            ) : (
              <UserPlus className="h-5 w-5 text-[#00C8FF]" />
            )}
            <div>
              <h2 className="text-sm font-extrabold">
                {isEdit ? `Editar Cliente #${idPes}` : 'Novo Cliente (Nereus)'}
              </h2>
              <p className="text-[11px] text-sky-200/80">
                {isEdit
                  ? 'Manutenção integrada ao ANSG com preservação das classificações existentes e auditoria.'
                  : 'Cadastro integrado via rotina nativa Nereus (PRV_FN_PES.AdicionaPessoa).'}
              </p>
            </div>
          </div>
          <Button variant="ghost" size="sm" onClick={onClose}>
            <X className="h-4 w-4" />
          </Button>
        </div>

        {/* Body */}
        <form onSubmit={handleSubmit} className="flex-1 space-y-4 overflow-y-auto p-5">
          {isEdit && cadastroQuery.isLoading && (
            <p className="py-6 text-center text-xs text-[var(--text-muted)]">
              Carregando cadastro completo do Nereus...
            </p>
          )}

          {isEdit && cadastroQuery.isError && (
            <div className="rounded-xl border border-rose-500/35 bg-rose-500/15 p-3 text-xs text-rose-300">
              {cadastroQuery.error instanceof Error
                ? cadastroQuery.error.message
                : 'Não foi possível carregar o cadastro do cliente.'}
            </div>
          )}

          {/* Alerta de Classificação CLI ausente */}
          {semCli && (
            <div className="rounded-2xl border border-amber-500/40 bg-amber-500/10 p-3.5 text-xs text-amber-200 space-y-2">
              <div className="flex items-start gap-2">
                <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0 text-amber-400" />
                <div>
                  <p className="font-bold">
                    Este cadastro não está classificado como cliente. Deseja atualizar o cadastro?
                  </p>
                  <p className="mt-0.5 text-[11px] text-amber-200/85">
                    Ao marcar a opção abaixo, a classificação <strong>CLI (Cliente)</strong> será adicionada preservando todas as classificações anteriores ({cadastroAtual.classificacoes.join(', ') || 'nenhuma'}).
                  </p>
                </div>
              </div>
              <label className="flex items-center gap-2 pt-1 font-semibold cursor-pointer">
                <input
                  type="checkbox"
                  checked={adicionarCli}
                  onChange={(e) => setAdicionarCli(e.target.checked)}
                  className="h-4 w-4 accent-[#00C8FF]"
                />
                <span>Adicionar classificação CLI (Cliente) a este cadastro</span>
              </label>
            </div>
          )}

          {/* Classificações atuais e Situação */}
          {isEdit && cadastroAtual && (
            <div className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/40 px-3.5 py-2.5 text-xs">
              <div className="flex flex-wrap items-center gap-1.5">
                <span className="font-semibold text-[var(--text-muted)]">Classificações atuais:</span>
                {cadastroAtual.classificacoes.length === 0 ? (
                  <Badge tone="amber">Nenhuma</Badge>
                ) : (
                  cadastroAtual.classificacoes.map((t) => (
                    <Badge key={t} tone={t === 'CLI' ? 'emerald' : 'blue'}>
                      {CLASSIFICACAO_LABEL[t] ?? t}
                    </Badge>
                  ))
                )}
              </div>
              <Badge tone={cadastroAtual.possuiCli ? 'emerald' : 'amber'}>
                <ShieldCheck className="h-3 w-3" />
                {cadastroAtual.possuiCli ? 'Habilitado para vendas (CLI)' : 'Sem classificação CLI'}
              </Badge>
            </div>
          )}

          {/* Identificação */}
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-4">
            {isEdit && (
              <div>
                <label className="mb-1 block text-xs font-semibold">Código</label>
                <Input value={`#${idPes}`} disabled />
              </div>
            )}
            <div>
              <label className="mb-1 block text-xs font-semibold">Tipo de Pessoa</label>
              <select
                value={tipoFj}
                onChange={(e) => setTipoFj(e.target.value === 'F' ? 'F' : 'J')}
                className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2.5 text-xs text-[var(--text-primary)]"
              >
                <option value="J">Pessoa Jurídica (CNPJ)</option>
                <option value="F">Pessoa Física (CPF)</option>
              </select>
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold">Situação Cadastral</label>
              <select
                value={idTipoSituacao}
                onChange={(e) => setIdTipoSituacao(Number(e.target.value) || 4)}
                className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2.5 text-xs text-[var(--text-primary)]"
              >
                {SITUACOES_PESSOA.map((s) => (
                  <option key={s.id} value={s.id}>
                    {s.label}
                  </option>
                ))}
              </select>
            </div>
            <div className={isEdit ? '' : 'sm:col-span-2'}>
              <label className="mb-1 block text-xs font-semibold">
                {tipoFj === 'F' ? 'CPF' : 'CNPJ'}
              </label>
              <Input
                value={tipoFj === 'F' ? cpf : cnpj}
                onChange={(e) => (tipoFj === 'F' ? setCpf(e.target.value) : setCnpj(e.target.value))}
                placeholder={tipoFj === 'F' ? '000.000.000-00' : '00.000.000/0000-00'}
              />
            </div>
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div>
              <label className="mb-1 block text-xs font-semibold">Razão Social / Nome *</label>
              <Input value={razao} onChange={(e) => setRazao(e.target.value)} required />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold">Nome Fantasia</label>
              <Input value={fantasia} onChange={(e) => setFantasia(e.target.value)} />
            </div>
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-4">
            <div>
              <label className="mb-1 block text-xs font-semibold">
                {tipoFj === 'F' ? 'RG' : 'Inscrição Estadual'}
              </label>
              <Input value={inscricaoEstadual} onChange={(e) => setInscricaoEstadual(e.target.value)} />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold">Telefone</label>
              <Input value={telefone} onChange={(e) => setTelefone(e.target.value)} placeholder="(00) 0000-0000" />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold">WhatsApp / Celular</label>
              <Input value={whatsApp} onChange={(e) => setWhatsApp(e.target.value)} placeholder="(00) 90000-0000" />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold">E-mail</label>
              <Input type="email" value={email} onChange={(e) => setEmail(e.target.value)} />
            </div>
          </div>

          {/* Endereço completo */}
          <div className="rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]/30 p-3 space-y-3">
            <p className="flex items-center gap-1.5 text-xs font-bold text-[#00C8FF]">
              <MapPin className="h-3.5 w-3.5" /> Endereço
            </p>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-4">
              <div className="sm:col-span-2">
                <label className="mb-1 block text-xs font-semibold">Logradouro / Rua</label>
                <Input value={endereco} onChange={(e) => setEndereco(e.target.value)} />
              </div>
              <div>
                <label className="mb-1 block text-xs font-semibold">Número</label>
                <Input value={numero} onChange={(e) => setNumero(e.target.value)} />
              </div>
              <div>
                <label className="mb-1 block text-xs font-semibold">Bairro</label>
                <Input value={bairro} onChange={(e) => setBairro(e.target.value)} />
              </div>
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-4">
              <div>
                <label className="mb-1 block text-xs font-semibold">CEP</label>
                <Input value={cep} onChange={(e) => setCep(e.target.value)} placeholder="00000-000" />
              </div>
              <div>
                <label className="mb-1 block text-xs font-semibold">UF</label>
                <Input
                  value={uf}
                  maxLength={2}
                  onChange={(e) => setUf(e.target.value.toUpperCase())}
                  placeholder="MG"
                />
              </div>
              <div className="sm:col-span-2">
                <label className="mb-1 block text-xs font-semibold">
                  Município {municipioNome ? `(Atual: ${municipioNome})` : ''}
                </label>
                <div className="grid grid-cols-2 gap-2">
                  <Input
                    value={municipioBusca}
                    onChange={(e) => setMunicipioBusca(e.target.value)}
                    placeholder="Filtrar cidade..."
                  />
                  <select
                    value={idMunicipio ?? ''}
                    onChange={(e) => {
                      const id = Number(e.target.value) || null;
                      setIdMunicipio(id);
                      const found = (municipiosQuery.data ?? []).find((m) => m.idMunicipio === id);
                      if (found) {
                        setMunicipioNome(found.municipio);
                        setUf(found.uf);
                      }
                    }}
                    className="h-9 w-full rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-surface)] px-2 text-xs text-[var(--text-primary)]"
                  >
                    <option value="">{municipioNome || 'Selecione o município...'}</option>
                    {(municipiosQuery.data ?? []).map((m) => (
                      <option key={m.idMunicipio} value={m.idMunicipio}>
                        {m.municipio} - {m.uf}
                      </option>
                    ))}
                  </select>
                </div>
              </div>
            </div>
          </div>

          <div>
            <label className="mb-1 block text-xs font-semibold">Observações comerciais</label>
            <Input value={observacoes} onChange={(e) => setObservacoes(e.target.value)} />
          </div>

          {errorMsg && (
            <p className="rounded-xl border border-rose-500/35 bg-rose-500/15 p-2.5 text-xs text-rose-300">
              {errorMsg}
            </p>
          )}

          <div className="flex flex-wrap items-center justify-end gap-2 border-t border-[var(--border-subtle)] pt-3">
            <Button type="button" variant="ghost" onClick={onClose} disabled={saving}>
              Cancelar
            </Button>
            <Button type="submit" disabled={saving || (isEdit && cadastroQuery.isLoading)}>
              {saving ? (
                'Salvando no Nereus...'
              ) : (
                <>
                  {semCli && adicionarCli ? <CheckCircle2 className="h-4 w-4" /> : <Save className="h-4 w-4" />}
                  {isEdit ? 'Salvar Alterações' : 'Cadastrar Cliente'}
                </>
              )}
            </Button>
          </div>
        </form>
      </Card>
    </div>
  );
}
