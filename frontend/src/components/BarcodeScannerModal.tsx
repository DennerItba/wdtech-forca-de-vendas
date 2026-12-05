import { useEffect, useRef, useState } from 'react';
import { Html5Qrcode } from 'html5-qrcode';
import { Camera, X } from 'lucide-react';
import { Button, Input } from '@/components/ui/primitives';

interface Props {
  open: boolean;
  onClose: () => void;
  onDetected: (code: string) => void;
}

export function BarcodeScannerModal({ open, onClose, onDetected }: Props) {
  const [error, setError] = useState<string | null>(null);
  const [manualCode, setManualCode] = useState('');
  const scannerRef = useRef<Html5Qrcode | null>(null);

  useEffect(() => {
    if (!open) return;
    let active = true;
    const regionId = 'wdtech-barcode-reader';

    const start = async () => {
      try {
        setError(null);
        const scanner = new Html5Qrcode(regionId);
        scannerRef.current = scanner;
        await scanner.start(
          { facingMode: 'environment' },
          { fps: 10, qrbox: { width: 260, height: 140 } },
          (decodedText) => {
            if (!active) return;
            onDetected(decodedText.trim());
            onClose();
          },
          () => {}
        );
      } catch (err) {
        if (active) {
          setError(
            err instanceof Error
              ? `Câmera indisponível (${err.message}). Use a digitação manual abaixo.`
              : 'Câmera indisponível neste dispositivo. Digite o EAN-13 manualmente.'
          );
        }
      }
    };

    const timer = setTimeout(start, 100);
    return () => {
      active = false;
      clearTimeout(timer);
      const s = scannerRef.current;
      scannerRef.current = null;
      if (s && s.isScanning) {
        s.stop().catch(() => {});
      }
    };
  }, [open, onClose, onDetected]);

  if (!open) return null;

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 p-4 backdrop-blur-sm">
      <div className="w-full max-w-md rounded-2xl border border-sky-500/30 bg-[var(--bg-surface)] p-5 shadow-2xl animate-fade-in">
        <div className="mb-4 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <Camera className="h-5 w-5 text-sky-400" />
            <h3 className="text-base font-bold">Leitor de Código de Barras</h3>
          </div>
          <Button variant="ghost" size="icon" onClick={onClose} aria-label="Fechar">
            <X className="h-4 w-4" />
          </Button>
        </div>

        <div
          id="wdtech-barcode-reader"
          className="mb-3 min-h-[200px] overflow-hidden rounded-xl border border-[var(--border-subtle)] bg-black/50"
        />

        {error && (
          <p className="mb-3 rounded-xl border border-amber-500/30 bg-amber-500/10 p-2.5 text-xs text-amber-300">
            {error}
          </p>
        )}

        <form
          className="flex gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            if (manualCode.trim()) {
              onDetected(manualCode.trim());
              setManualCode('');
              onClose();
            }
          }}
        >
          <Input
            placeholder="Ou digite o EAN-13 / código..."
            value={manualCode}
            onChange={(e) => setManualCode(e.target.value)}
          />
          <Button type="submit">Buscar</Button>
        </form>
      </div>
    </div>
  );
}
