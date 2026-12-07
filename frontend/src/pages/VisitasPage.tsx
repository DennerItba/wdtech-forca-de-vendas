import { useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Calendar,
  CheckCircle2,
  Clock,
  LogIn,
  LogOut,
  MapPin,
  Navigation,
  Plus,
  RefreshCw,
  ShieldCheck,
} from 'lucide-react';
import { Badge, Button, Card, Input } from '@/components/ui/primitives';
import { api } from '@/lib/api';
import type { Cliente, VisitaComercial } from '@/types/api';

interface VisitasPageProps {
  isOnline: boolean;
  onStartOrderForClient?: (clienteId: number, clienteNome: string) => void;
}

function requestCurrentPosition(): Promise<{ lat: number; lng: number } | null> {
  return new Promise((resolve) => {
    if (!navigator.geolocation) {
      resolve(null);
      return;
    }
    navigator.geolocation.getCurrentPosition(
      (pos) => resolve({ lat: pos.coords.latitude, lng: pos.coords.longitude }),
      () => resolve(null),
      { enableHighAccuracy: true, timeout: 8000, maximumAge: 60000 }
    );
  });
}

export function VisitasPage({ isOnline, onStartOrderForClient }: VisitasPageProps) {
  const qc = useQueryClient();
  const [statusFilter, setStatusFilter] = useState<string>('');
  const [showNew, setShowNew] = useState(false);
  const [clientQuery, setClientQuery] = useState('');
  const [selectedClient, setSelectedClient] = useState<Cliente | null>(null);
  const [agendadaPara, setAgendadaPara] = useState('');
  const [observacoes, setObservacoes] = useState('');
  const [useGps, setUseGps] = useState(true);
  const [busyId, setBusyId] = useState<number | null>(null);
  const [feedback, setFeedback] = useState<string | null>(null);

  const visitasQuery = useQuery({
    queryKey: ['visitas-comerciais', statusFilter],
    queryFn: () => api.listarVisitas(undefined, statusFilter || undefined),
    enabled: isOnline,
  });

  const clientesSearch = useQuery({
    queryKey: ['visitas-clientes-search', clientQuery],
    queryFn: () => api.searchClientes({ q: clientQuery, page: 1, pageSize: 8 }),
    enabled: isOnline && showNew && clientQuery.trim().length >= 2,
  });

  const handleCreate = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedClient) return;
    try {
      await api.criarVisita({
        idCli: selectedClient.idCli,
        clienteNome: selectedClient.razao,
        agendadaParaUtc: agendadaPara ? new Date(agendadaPara).toISOString() : null,
        observacoes: observacoes || undefined,
      });
      setShowNew(false);
      setSelectedClient(null);
      setClientQuery('');
      setAgendadaPara('');
      setObservacoes('');
      setFeedback('Visita comercial registrada com sucesso.');
      qc.invalidateQueries({ queryKey: ['visitas-comerciais'] });
    } catch (err) {
      setFeedback(err instanceof Error ? err.message : 'Erro ao registrar visita.');
    }
  };

  const handleCheckIn = async (v: VisitaComercial) => {
    setBusyId(v.id);
    try {
      const coords = useGps ? await requestCurrentPosition() : null;
      await api.checkInVisita(v.id, {
        latitude: coords?.lat ?? null,
        longitude: coords?.lng ?? null,
        observacoes: v.observacoes ?? undefined,
      });
      setFeedback(
        coords
          ? `Check-in registrado em ${v.clienteNome} com localização comercial.`
          : `Check-in registrado em ${v.clienteNome}.`
      );
      qc.invalidateQueries({ queryKey: ['visitas-comerciais'] });
    } finally {
      setBusyId(null);
    }
  };

  const handleCheckOut = async (v: VisitaComercial) => {
    setBusyId(v.id);
    try {
      const coords = useGps ? await requestCurrentPosition() : null;
      await api.checkOutVisita(v.id, {
        latitude: coords?.lat ?? null,
        longitude: coords?.lng ?? null,
        observacoes: v.observacoes ?? undefined,
      });
      setFeedback(`Check-out concluído em ${v.clienteNome}.`);
      qc.invalidateQueries({ queryKey: ['visitas-comerciais'] });
    } finally {
      setBusyId(null);
    }
  };

  const statusMeta = (st: string) => {
    if (st === 'concluida') return { label: 'Concluída', tone: 'emerald' as const };
    if (st === 'em_atendimento') return { label: 'Em atendimento', tone: 'blue' as const };
    if (st === 'cancelada') return { label: 'Cancelada', tone: 'rose' as const };
    return { label: 'Agendada', tone: 'amber' as const };
  };

  return (
    <div className="space-y-4 animate-fade-in">
      <Card className="flex flex-wrap items-center justify-between gap-3 p-4">
        <div className="flex items-center gap-2.5">
          <MapPin className="h-5 w-5 text-[#00C8FF]" />
          <div>
            <h2 className="text-base font-extrabold">Visitas Comerciais</h2>
            <p className="text-xs text-[var(--text-muted)]">
              Agenda de visitas, check-in/check-out no atendimento e histórico comercial da carteira.
            </p>
          </div>
        </div>
        <div className="flex items-center gap-2">
          <Button size="sm" variant="primary" onClick={() => setShowNew((v) => !v)} disabled={!isOnline}>
            <Plus className="h-3.5 w-3.5" />
            Nova Visita
          </Button>
          <Button size="sm" variant="secondary" onClick={() => visitasQuery.refetch()} disabled={!isOnline}>
            <RefreshCw className="h-3.5 w-3.5" />
          </Button>
        </div>
      </Card>

      {/* Aviso de Privacidade / LGPD */}
      <Card className="flex flex-wrap items-center justify-between gap-2 border-[#00C8FF]/30 bg-[#00C8FF]/5 px-4 py-2.5 text-xs">
        <span className="flex items-center gap-2 text-[var(--text-muted)]">
          <ShieldCheck className="h-4 w-4 shrink-0 text-[#00C8FF]" />
          Localização registrada apenas no momento do check-in e check-out comercial, conforme LGPD (sem rastreamento contínuo).
        </span>
        <label className="flex items-center gap-1.5 font-semibold cursor-pointer">
          <input
            type="checkbox"
            checked={useGps}
            onChange={(e) => setUseGps(e.target.checked)}
            className="accent-[#00C8FF]"
          />
          Capturar GPS no check-in/out
        </label>
      </Card>

      {feedback && (
        <div className="rounded-xl border border-[#00C8FF]/40 bg-[#00C8FF]/10 px-4 py-2.5 text-xs font-semibold text-[#00C8FF]">
          {feedback}
        </div>
      )}

      {showNew && (
        <Card className="p-4">
          <form onSubmit={handleCreate} className="space-y-3">
            <h3 className="text-sm font-bold">Agendar ou Iniciar Visita</h3>
            <div>
              <label className="mb-1 block text-xs font-semibold">Cliente</label>
              {selectedClient ? (
                <div className="flex items-center justify-between rounded-xl border border-[#00C8FF]/40 bg-[var(--bg-elevated)]/60 px-3 py-2 text-xs">
                  <span className="font-bold">
                    #{selectedClient.idCli} • {selectedClient.razao}
                  </span>
                  <Button type="button" size="sm" variant="ghost" onClick={() => setSelectedClient(null)}>
                    Trocar
                  </Button>
                </div>
              ) : (
                <>
                  <Input
                    value={clientQuery}
                    onChange={(e) => setClientQuery(e.target.value)}
                    placeholder="Digite o nome, fantasia ou código do cliente..."
                    className="text-xs"
                  />
                  {clientesSearch.data && clientesSearch.data.items.length > 0 && (
                    <div className="mt-1.5 max-h-40 overflow-y-auto rounded-xl border border-[var(--border-subtle)] bg-[var(--bg-elevated)]">
                      {clientesSearch.data.items.map((c) => (
                        <button
                          key={c.idCli}
                          type="button"
                          onClick={() => setSelectedClient(c)}
                          className="flex w-full items-center justify-between px-3 py-2 text-left text-xs hover:bg-[#00C8FF]/10 cursor-pointer"
                        >
                          <span className="font-semibold truncate">{c.razao}</span>
                          <span className="text-[10px] text-[var(--text-muted)]">{c.cidade || `#${c.idCli}`}</span>
                        </button>
                      ))}
                    </div>
                  )}
                </>
              )}
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div>
                <label className="mb-1 block text-xs font-semibold">Data/Hora Prevista (opcional)</label>
                <Input
                  type="datetime-local"
                  value={agendadaPara}
                  onChange={(e) => setAgendadaPara(e.target.value)}
                  className="text-xs"
                />
              </div>
              <div>
                <label className="mb-1 block text-xs font-semibold">Observações Comerciais</label>
                <Input
                  value={observacoes}
                  onChange={(e) => setObservacoes(e.target.value)}
                  placeholder="Objetivo da visita, reposição, negociação..."
                  className="text-xs"
                />
              </div>
            </div>

            <div className="flex justify-end gap-2">
              <Button type="button" size="sm" variant="secondary" onClick={() => setShowNew(false)}>
                Cancelar
              </Button>
              <Button type="submit" size="sm" variant="primary" disabled={!selectedClient}>
                Salvar Visita
              </Button>
            </div>
          </form>
        </Card>
      )}

      {/* Filtros de status */}
      <div className="flex flex-wrap gap-1.5">
        {(
          [
            { key: '', label: 'Todas' },
            { key: 'agendada', label: 'Agendadas' },
            { key: 'em_atendimento', label: 'Em atendimento' },
            { key: 'concluida', label: 'Concluídas' },
          ] as const
        ).map((f) => (
          <Button
            key={f.key || 'all'}
            size="sm"
            variant={statusFilter === f.key ? 'primary' : 'secondary'}
            onClick={() => setStatusFilter(f.key)}
          >
            {f.label}
          </Button>
        ))}
      </div>

      {/* Lista de Visitas */}
      {!isOnline ? (
        <Card className="p-8 text-center text-xs text-[var(--text-muted)]">
          Conecte-se ao servidor para sincronizar sua agenda de visitas comerciais.
        </Card>
      ) : !visitasQuery.data || visitasQuery.data.length === 0 ? (
        <Card className="p-8 text-center text-xs text-[var(--text-muted)]">
          Nenhuma visita registrada ainda. Clique em <strong>Nova Visita</strong> para iniciar seu roteiro.
        </Card>
      ) : (
        <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
          {visitasQuery.data.map((v) => {
            const meta = statusMeta(v.status);
            return (
              <Card key={v.id} className="flex flex-col justify-between p-4">
                <div>
                  <div className="flex items-start justify-between gap-2">
                    <div>
                      <p className="text-sm font-bold">{v.clienteNome}</p>
                      <p className="text-[11px] text-[var(--text-muted)]">Cliente #{v.idCli}</p>
                    </div>
                    <Badge tone={meta.tone}>{meta.label}</Badge>
                  </div>

                  <div className="mt-2.5 space-y-1 text-xs text-[var(--text-muted)]">
                    {v.agendadaParaUtc && (
                      <p className="flex items-center gap-1.5">
                        <Calendar className="h-3.5 w-3.5 text-[#00C8FF]" />
                        Prevista: {new Date(v.agendadaParaUtc).toLocaleString('pt-BR')}
                      </p>
                    )}
                    {v.checkinAtUtc && (
                      <p className="flex items-center gap-1.5 text-sky-400">
                        <Clock className="h-3.5 w-3.5" />
                        Check-in: {new Date(v.checkinAtUtc).toLocaleString('pt-BR')}
                        {v.checkinLat != null && v.checkinLng != null && (
                          <a
                            href={`https://www.google.com/maps?q=${v.checkinLat},${v.checkinLng}`}
                            target="_blank"
                            rel="noreferrer"
                            className="inline-flex items-center gap-0.5 underline"
                          >
                            <Navigation className="h-3 w-3" /> Mapa
                          </a>
                        )}
                      </p>
                    )}
                    {v.checkoutAtUtc && (
                      <p className="flex items-center gap-1.5 text-emerald-400">
                        <CheckCircle2 className="h-3.5 w-3.5" />
                        Check-out: {new Date(v.checkoutAtUtc).toLocaleString('pt-BR')}
                      </p>
                    )}
                    {v.observacoes && <p className="pt-1 italic text-[var(--text-primary)]">{v.observacoes}</p>}
                  </div>
                </div>

                <div className="mt-3 flex flex-wrap items-center justify-end gap-2 border-t border-[var(--border-subtle)] pt-3">
                  {v.status === 'agendada' && (
                    <Button size="sm" variant="primary" disabled={busyId === v.id} onClick={() => handleCheckIn(v)}>
                      <LogIn className="h-3.5 w-3.5" />
                      Check-in
                    </Button>
                  )}
                  {v.status === 'em_atendimento' && (
                    <>
                      {onStartOrderForClient && (
                        <Button
                          size="sm"
                          variant="secondary"
                          onClick={() => onStartOrderForClient(v.idCli, v.clienteNome)}
                        >
                          Novo Pedido
                        </Button>
                      )}
                      <Button size="sm" variant="primary" disabled={busyId === v.id} onClick={() => handleCheckOut(v)}>
                        <LogOut className="h-3.5 w-3.5" />
                        Check-out
                      </Button>
                    </>
                  )}
                </div>
              </Card>
            );
          })}
        </div>
      )}
    </div>
  );
}
