import { useEffect, useState } from 'react';
import { Check } from 'lucide-react';
import { api } from '../../services/api';
import type { Filament } from '../../types';

/** Sunucudaki tahminle aynı: duvarlar hacmin ~%25'i, içerisi doluluk oranı kadar */
function estimateGrams(volumeCm3: number, density: number, infill: number) {
  const shell = 0.25;
  return Math.round(volumeCm3 * density * (shell + (1 - shell) * (Math.min(100, Math.max(0, infill)) / 100)) * 10) / 10;
}

interface StlInfo {
  volumeCm3: number;
  sizeX: number;
  sizeY: number;
  sizeZ: number;
}

const money = (n: number) => n.toLocaleString('tr-TR', { style: 'currency', currency: 'TRY' });

interface PrintOptionsProps {
  material: string;
  /** Yüklenen dosya (STL ise ölçülür); projeden gelen dosyada boş */
  file: File | null;
  quantity: number;
  filamentId: number | null;
  infill: number;
  onFilament: (id: number | null) => void;
  onInfill: (v: number) => void;
}

/**
 * 3B baskı seçenekleri: stoktaki renkler (seçilen malzemeden), doluluk ve STL'den tahmini gram/fiyat.
 * Dosya bir kez ölçülür; renk, doluluk ve adet değişince tahmin burada yeniden hesaplanır.
 */
export default function PrintOptions({ material, file, quantity, filamentId, infill, onFilament, onInfill }: PrintOptionsProps) {
  const [filaments, setFilaments] = useState<Filament[]>([]);
  const [stl, setStl] = useState<StlInfo | null>(null);
  const [measuring, setMeasuring] = useState(false);
  const [stlError, setStlError] = useState('');

  useEffect(() => {
    api<Filament[]>('/api/filamentler').then(setFilaments).catch(() => setFilaments([]));
  }, []);

  const isStl = !!file && file.name.toLowerCase().endsWith('.stl');
  useEffect(() => {
    if (!file || !isStl) return;
    let cancelled = false;
    const form = new FormData();
    form.append('file', file);
    setMeasuring(true);
    setStlError('');
    api<StlInfo>('/api/market/stl-analiz', { method: 'POST', body: form })
      .then((r) => !cancelled && setStl(r))
      .catch((err) => !cancelled && setStlError(err instanceof Error ? err.message : 'STL ölçülemedi.'))
      .finally(() => !cancelled && setMeasuring(false));
    return () => {
      cancelled = true;
    };
  }, [file, isStl]);

  const options = filaments.filter((f) => f.material === material);
  const chosen = options.find((f) => f.id === filamentId) ?? null;
  const grams = stl && chosen ? estimateGrams(stl.volumeCm3, chosen.density, infill) : null;
  const shownStl = isStl ? stl : null;

  return (
    <div className="space-y-4 rounded-md border border-levha-cizgi p-3">
      <fieldset>
        <legend className="alan-etiketi">Renk <span className="ml-1 font-normal text-tebesir-silik">(stoktaki {material})</span></legend>
        {options.length === 0 ? (
          <p className="text-xs text-tebesir-silik">Bu malzemeden stokta renk görünmüyor; rengini nota yazabilirsin.</p>
        ) : (
          <div className="flex flex-wrap gap-2">
            {options.map((f) => {
              const on = f.id === filamentId;
              return (
                <button
                  key={f.id}
                  type="button"
                  onClick={() => onFilament(on ? null : f.id)}
                  aria-pressed={on}
                  className={`inline-flex items-center gap-2 h-8 pl-1.5 pr-2.5 rounded border text-sm transition-colors ${on ? 'border-isaret text-tebesir' : 'border-levha-cizgi text-tebesir-soluk hover:border-tebesir-silik'}`}
                >
                  <span className="w-5 h-5 rounded-sm border border-levha-cizgi flex items-center justify-center" style={{ backgroundColor: f.colorHex }} aria-hidden="true">
                    {on && <Check className="w-3.5 h-3.5 mix-blend-difference text-white" />}
                  </span>
                  {f.colorName}
                </button>
              );
            })}
          </div>
        )}
      </fieldset>

      <div>
        <label htmlFor="m-doluluk" className="alan-etiketi">Doluluk: %{infill}</label>
        <input id="m-doluluk" type="range" min={10} max={100} step={5} value={infill} onChange={(e) => onInfill(Number(e.target.value))} className="w-full accent-[var(--isaret,#d4ff3d)]" />
        <p className="text-xs text-tebesir-silik">Çoğu parça için %20 yeterli; dayanım gerekiyorsa artır.</p>
      </div>

      {isStl && (
        <div className="text-sm" aria-live="polite">
          {measuring ? (
            <p className="text-tebesir-silik">Model ölçülüyor…</p>
          ) : stlError ? (
            <p className="text-hata">{stlError}</p>
          ) : shownStl && (
            <dl className="grid grid-cols-2 gap-x-4 gap-y-1">
              <dt className="text-tebesir-silik">Ölçüler</dt>
              <dd className="veri">{shownStl.sizeX} × {shownStl.sizeY} × {shownStl.sizeZ} mm</dd>
              <dt className="text-tebesir-silik">Hacim</dt>
              <dd className="veri">{shownStl.volumeCm3.toLocaleString('tr-TR')} cm³</dd>
              {grams !== null && chosen && (
                <>
                  <dt className="text-tebesir-silik">Tahmini filament</dt>
                  <dd className="veri">{(grams * quantity).toLocaleString('tr-TR')} g</dd>
                  <dt className="text-tebesir">Tahmini fiyat</dt>
                  <dd className="veri text-isaret">{money(Math.round(grams * chosen.pricePerGram * quantity * 100) / 100)}</dd>
                </>
              )}
            </dl>
          )}
          {shownStl && !chosen && options.length > 0 && <p className="mt-1 text-xs text-tebesir-silik">Tahmini fiyat için bir renk seç.</p>}
          <p className="mt-1 text-xs text-tebesir-silik">Tahmin kabadır; kesin fiyatı atölye ekibi verir.</p>
        </div>
      )}
    </div>
  );
}
