import { useState } from 'react';
import { Activity, Database, ShieldCheck } from 'lucide-react';
import { Badge, Card } from '@/components/ui/primitives';
import { AdminConfigPage } from '@/pages/AdminConfigPage';
import { IntegracoesMonitorPage } from '@/pages/IntegracoesMonitorPage';

type AdminSubTab = 'monitor' | 'config';

export function AdminAreaPage({ onAccount }: { onAccount: () => void }) {
  const [subTab, setSubTab] = useState<AdminSubTab>('config');

  return (
    <div className="space-y-4 animate-fade-in">
      <Card className="flex flex-wrap items-center justify-between gap-3 border-[#7928FF]/25 bg-[#030817] p-4 text-[#E8EDF5]">
        <div className="flex items-center gap-3">
          <div className="flex h-10 w-10 items-center justify-center rounded-xl bg-[#7928FF]/20 border border-[#7928FF]/35">
            <ShieldCheck className="h-5 w-5 text-[#00C8FF]" />
          </div>
          <div>
            <p className="text-[11px] font-bold uppercase tracking-[0.18em] text-[#00C8FF]">
              Área Administrativa Restrita
            </p>
            <h2 className="text-base font-bold">Configurações do Sistema, ANSG e Monitor Nereus</h2>
          </div>
        </div>
        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={() => setSubTab('config')}
            className={`inline-flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-semibold transition-all cursor-pointer ${
              subTab === 'config'
                ? 'bg-gradient-to-r from-[#005BFF] to-[#00C8FF] text-white'
                : 'bg-white/10 text-[#E8EDF5]/80 hover:bg-white/15'
            }`}
          >
            <Database className="h-3.5 w-3.5" />
            Configurações ANSG
          </button>
          <button
            type="button"
            onClick={() => setSubTab('monitor')}
            className={`inline-flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-semibold transition-all cursor-pointer ${
              subTab === 'monitor'
                ? 'bg-gradient-to-r from-[#005BFF] to-[#00C8FF] text-white'
                : 'bg-white/10 text-[#E8EDF5]/80 hover:bg-white/15'
            }`}
          >
            <Activity className="h-3.5 w-3.5" />
            Monitor Nereus
          </button>
          <button type="button" onClick={onAccount} className="rounded-xl bg-white/10 px-3.5 py-2 text-xs font-semibold text-[#E8EDF5]/80 hover:bg-white/15">Usuário e senha</button>
          <Badge tone="blue">Acesso Restrito</Badge>
        </div>
      </Card>

      {subTab === 'config' ? <AdminConfigPage /> : <IntegracoesMonitorPage />}
    </div>
  );
}
