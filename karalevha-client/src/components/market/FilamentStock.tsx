import { useCallback, useEffect, useState } from 'react';
import { Plus, Trash2 } from 'lucide-react';
import { api } from '../../services/api';
import type { Filament } from '../../types';
import Field from '../ui/Field';
import ConfirmDialog from '../ui/ConfirmDialog';

const MATERIALS = ['PLA', 'PETG', 'ABS', 'TPU (esnek)'];

/** Yöneticiler için filament stoğu: ekle, stokta/bitti işaretle, gram fiyatını değiştir, sil */
export default function FilamentStock() {
  const [items, setItems] = useState<Filament[] | null>(null);
  const [error, setError] = useState('');
  const [material, setMaterial] = useState(MATERIALS[0]);
  const [colorName, setColorName] = useState('');
  const [colorHex, setColorHex] = useState('#ffffff');
  const [price, setPrice] = useState('0.50');
  const [adding, setAdding] = useState(false);
  const [toDelete, setToDelete] = useState<Filament | null>(null);

  const load = useCallback(() => {
    api<Filament[]>('/api/filamentler?hepsi=true').then(setItems).catch((err) => setError(err instanceof Error ? err.message : 'Yüklenemedi.'));
  }, []);
  useEffect(() => {
    load();
  }, [load]);

  const save = async (f: Filament, patch: Partial<Filament>) => {
    const next = { ...f, ...patch };
    setItems((prev) => prev && prev.map((x) => (x.id === f.id ? next : x)));
    try {
      await api(`/api/filamentler/${f.id}`, { method: 'PUT', body: JSON.stringify(next) });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Kaydedilemedi.');
      load();
    }
  };

  const add = async (e: React.FormEvent) => {
    e.preventDefault();
    setAdding(true);
    setError('');
    try {
      await api('/api/filamentler', {
        method: 'POST',
        body: JSON.stringify({ material, colorName, colorHex, pricePerGram: Number(price.replace(',', '.')) || 0 }),
      });
      setColorName('');
      load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Eklenemedi.');
    } finally {
      setAdding(false);
    }
  };

  return (
    <div className="space-y-5">
      <form onSubmit={add} className="kart p-4 grid sm:grid-cols-[8rem_1fr_6rem_7rem_auto] gap-3 items-end">
        <Field id="f-malzeme" label="Malzeme">
          <select id="f-malzeme" value={material} onChange={(e) => setMaterial(e.target.value)} className="girdi">
            {MATERIALS.map((m) => <option key={m}>{m}</option>)}
          </select>
        </Field>
        <Field id="f-renk" label="Renk adı">
          <input id="f-renk" required maxLength={40} value={colorName} onChange={(e) => setColorName(e.target.value)} placeholder="Ör. Kırmızı" className="girdi" />
        </Field>
        <Field id="f-hex" label="Renk">
          <input id="f-hex" type="color" value={colorHex} onChange={(e) => setColorHex(e.target.value)} className="girdi h-10 p-1" />
        </Field>
        <Field id="f-fiyat" label="TL / gram">
          <input id="f-fiyat" inputMode="decimal" value={price} onChange={(e) => setPrice(e.target.value)} className="girdi veri" />
        </Field>
        <button type="submit" disabled={adding || !colorName.trim()} className="btn-ana h-10"><Plus className="w-4 h-4" aria-hidden="true" />Ekle</button>
      </form>
      {error && <p className="text-sm text-hata" role="alert">{error}</p>}

      {items === null ? (
        <p className="text-sm text-tebesir-silik" role="status">Yükleniyor…</p>
      ) : items.length === 0 ? (
        <p className="text-sm text-tebesir-silik">Henüz filament eklenmedi. Eklediğin renkler 3B baskı siparişinde seçilebilir.</p>
      ) : (
        <div className="overflow-x-auto rounded-lg border border-levha-cizgi">
          <table className="w-full text-sm">
            <thead className="bg-levha-yuzey text-left">
              <tr>
                <th scope="col" className="px-3 h-9 font-semibold text-tebesir">Malzeme</th>
                <th scope="col" className="px-3 h-9 font-semibold text-tebesir">Renk</th>
                <th scope="col" className="px-3 h-9 font-semibold text-tebesir">TL / gram</th>
                <th scope="col" className="px-3 h-9 font-semibold text-tebesir">Stokta</th>
                <th className="w-10"><span className="sr-only">Sil</span></th>
              </tr>
            </thead>
            <tbody>
              {items.map((f) => (
                <tr key={f.id} className={`border-t border-levha-cizgi ${f.inStock ? '' : 'opacity-60'}`}>
                  <td className="px-3 py-2 text-tebesir">{f.material}</td>
                  <td className="px-3 py-2">
                    <span className="inline-flex items-center gap-2 text-tebesir">
                      <span className="w-4 h-4 rounded-sm border border-levha-cizgi" style={{ backgroundColor: f.colorHex }} aria-hidden="true" />
                      {f.colorName}
                    </span>
                  </td>
                  <td className="px-3 py-2">
                    <input
                      aria-label={`${f.material} ${f.colorName} gram fiyatı`}
                      defaultValue={String(f.pricePerGram)}
                      inputMode="decimal"
                      onBlur={(e) => {
                        const v = Number(e.target.value.replace(',', '.'));
                        if (!Number.isNaN(v) && v !== f.pricePerGram) void save(f, { pricePerGram: v });
                      }}
                      className="girdi h-8 w-24 veri"
                    />
                  </td>
                  <td className="px-3 py-2">
                    <input type="checkbox" aria-label={`${f.material} ${f.colorName} stokta`} checked={f.inStock} onChange={(e) => void save(f, { inStock: e.target.checked })} />
                  </td>
                  <td className="text-center">
                    <button type="button" className="btn-sade h-7 px-1.5 text-tebesir-silik hover:text-hata" aria-label={`${f.material} ${f.colorName} sil`} onClick={() => setToDelete(f)}>
                      <Trash2 className="w-4 h-4" />
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {toDelete && (
        <ConfirmDialog
          title="Filamenti sil"
          confirmLabel="Sil"
          onClose={() => setToDelete(null)}
          onConfirm={async () => {
            await api(`/api/filamentler/${toDelete.id}`, { method: 'DELETE' });
            setToDelete(null);
            load();
          }}
        >
          {toDelete.material} · {toDelete.colorName} stok listesinden silinecek. Bu renkle verilmiş siparişlerde renk adı kalır.
        </ConfirmDialog>
      )}
    </div>
  );
}
