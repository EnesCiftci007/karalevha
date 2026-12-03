import { useEffect, useRef, useState } from 'react';
import { File as FileIcon, Plus, UploadCloud, X } from 'lucide-react';
import { api } from '../../services/api';
import type { Filament, MarketOrder } from '../../types';
import Modal from '../ui/Modal';
import Field from '../ui/Field';
import DeliveryFields, { DEFAULT_DELIVERY, SHIPPING_FEE, appendDelivery, type DeliveryValue } from './DeliveryFields';

const MATERIALS = ['PLA', 'PETG', 'ABS', 'TPU (esnek)'];
const EXTENSIONS = ['.stl', '.3mf', '.obj', '.step', '.stp', '.zip'];
const MAX_ITEMS = 10;
const MAX_SIZE = 50 * 1024 * 1024;

interface Item {
  file: File;
  material: string;
  quantity: number;
  filamentId: number | null;
  infill: number;
  volumeCm3: number | null;
  measuring: boolean;
}

const money = (n: number) => n.toLocaleString('tr-TR', { style: 'currency', currency: 'TRY' });
const grams = (volume: number, density: number, infill: number) => Math.round(volume * density * (0.25 + 0.75 * (infill / 100)) * 10) / 10;

/**
 * 3B baskı sepeti: birden fazla dosya, her birine malzeme, renk, doluluk ve adet. Tek seferde gönderilir; her
 * dosya ayrı sipariş olur. STL'ler ölçülür ve tahmini fiyat gösterilir; kesin fiyatı atölye ekibi verir.
 */
export default function CartModal({ onClose, onCreated }: { onClose: () => void; onCreated: (orders: MarketOrder[]) => void }) {
  const [items, setItems] = useState<Item[]>([]);
  const [filaments, setFilaments] = useState<Filament[]>([]);
  const [delivery, setDelivery] = useState<DeliveryValue>(DEFAULT_DELIVERY);
  const [note, setNote] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    api<Filament[]>('/api/filamentler').then(setFilaments).catch(() => setFilaments([]));
  }, []);

  const patch = (i: number, p: Partial<Item>) => setItems((list) => list.map((x, j) => (j === i ? { ...x, ...p } : x)));

  const add = (files: FileList | null) => {
    if (!files) return;
    setError('');
    const picked = [...files].filter((f) => {
      const ext = f.name.includes('.') ? f.name.slice(f.name.lastIndexOf('.')).toLowerCase() : '';
      if (!EXTENSIONS.includes(ext)) { setError(`${f.name}: ${EXTENSIONS.join(', ')} dosyaları kabul edilir.`); return false; }
      if (f.size > MAX_SIZE) { setError(`${f.name}: dosya en fazla 50 MB olabilir.`); return false; }
      return true;
    });
    setItems((list) => {
      const start = list.length;
      const next = [...list, ...picked.map((file) => ({ file, material: 'PLA', quantity: 1, filamentId: null, infill: 20, volumeCm3: null, measuring: file.name.toLowerCase().endsWith('.stl') }))].slice(0, MAX_ITEMS);
      // STL'leri ölç (bir kez)
      next.slice(start).forEach((item) => {
        if (!item.measuring) return;
        const form = new FormData();
        form.append('file', item.file);
        api<{ volumeCm3: number }>('/api/market/stl-analiz', { method: 'POST', body: form })
          .then((r) => setItems((cur) => cur.map((x) => (x.file === item.file ? { ...x, volumeCm3: r.volumeCm3, measuring: false } : x))))
          .catch(() => setItems((cur) => cur.map((x) => (x.file === item.file ? { ...x, measuring: false } : x))));
      });
      return next;
    });
  };

  const estimateOf = (item: Item) => {
    const f = filaments.find((x) => x.id === item.filamentId);
    if (!f || item.volumeCm3 == null) return null;
    return Math.round(grams(item.volumeCm3, f.density, item.infill) * f.pricePerGram * item.quantity * 100) / 100;
  };
  const estimates = items.map(estimateOf);
  const known = estimates.filter((e): e is number => e != null);
  const total = known.reduce((a, b) => a + b, 0) + (delivery.delivery === 'kargo' ? SHIPPING_FEE : 0);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (items.length === 0 || saving) return;
    setSaving(true);
    setError('');
    const form = new FormData();
    items.forEach((it) => {
      form.append('files', it.file);
      form.append('materials', it.material);
      form.append('quantities', String(it.quantity));
      form.append('filamentIds', String(it.filamentId ?? 0));
      form.append('infills', String(it.infill));
    });
    if (note.trim()) form.append('note', note.trim());
    appendDelivery(form, delivery);
    try {
      const d = await api<{ orders: MarketOrder[] }>('/api/market/sepet', { method: 'POST', body: form });
      onCreated(d.orders);
      onClose();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Sepet gönderilemedi.');
      setSaving(false);
    }
  };

  return (
    <Modal title="3B baskı sepeti" onClose={() => !saving && onClose()} wide>
      <form onSubmit={submit} className="p-5 space-y-4">
        <input ref={inputRef} type="file" multiple accept={EXTENSIONS.join(',')} className="hidden" onChange={(e) => { add(e.target.files); e.target.value = ''; }} />
        {items.length === 0 ? (
          <button type="button" onClick={() => inputRef.current?.click()} className="w-full rounded-md border border-dashed border-levha-cizgi hover:border-tebesir-silik px-4 py-7 text-center">
            <UploadCloud className="w-6 h-6 mx-auto mb-2 text-tebesir-silik" strokeWidth={1.5} aria-hidden="true" />
            <span className="block text-sm font-medium text-tebesir">Basılacak dosyaları seç</span>
            <span className="block mt-1 text-xs text-tebesir-silik font-mono">{EXTENSIONS.join(' ')} · en fazla {MAX_ITEMS} dosya</span>
          </button>
        ) : (
          <ul className="space-y-2">
            {items.map((it, i) => {
              const colours = filaments.filter((f) => f.material === it.material);
              const est = estimates[i];
              return (
                <li key={`${it.file.name}-${i}`} className="rounded-md border border-levha-cizgi p-3 space-y-2">
                  <div className="flex items-center gap-2">
                    <FileIcon className="w-4 h-4 shrink-0 text-tebesir-silik" aria-hidden="true" />
                    <span className="min-w-0 flex-1 truncate text-sm font-medium text-tebesir">{it.file.name}</span>
                    <span className="text-xs text-tebesir-silik">
                      {it.measuring ? 'ölçülüyor…' : it.volumeCm3 != null ? `${it.volumeCm3.toLocaleString('tr-TR')} cm³` : ''}
                    </span>
                    <button type="button" onClick={() => setItems((l) => l.filter((_, j) => j !== i))} className="p-1 text-tebesir-silik hover:text-tebesir" aria-label={`${it.file.name} dosyasını çıkar`}><X className="w-4 h-4" /></button>
                  </div>
                  <div className="grid grid-cols-2 sm:grid-cols-4 gap-2">
                    <select aria-label={`${it.file.name} malzeme`} value={it.material} onChange={(e) => patch(i, { material: e.target.value, filamentId: null })} className="girdi h-9">
                      {MATERIALS.map((m) => <option key={m}>{m}</option>)}
                    </select>
                    <select aria-label={`${it.file.name} renk`} value={it.filamentId ?? ''} onChange={(e) => patch(i, { filamentId: e.target.value ? Number(e.target.value) : null })} className="girdi h-9">
                      <option value="">Renk seç</option>
                      {colours.map((f) => <option key={f.id} value={f.id}>{f.colorName}</option>)}
                    </select>
                    <label className="flex items-center gap-1.5 text-xs text-tebesir-silik">
                      Doluluk %
                      <input aria-label={`${it.file.name} doluluk`} type="number" min={10} max={100} step={5} value={it.infill} onChange={(e) => patch(i, { infill: Math.min(100, Math.max(0, Number(e.target.value) || 0)) })} className="girdi h-9 veri w-full" />
                    </label>
                    <label className="flex items-center gap-1.5 text-xs text-tebesir-silik">
                      Adet
                      <input aria-label={`${it.file.name} adet`} type="number" min={1} max={100} value={it.quantity} onChange={(e) => patch(i, { quantity: Math.min(100, Math.max(1, Number(e.target.value) || 1)) })} className="girdi h-9 veri w-full" />
                    </label>
                  </div>
                  {est != null && <p className="text-xs text-tebesir-silik">Tahmini: <span className="veri text-tebesir">{money(est)}</span></p>}
                </li>
              );
            })}
          </ul>
        )}
        {items.length > 0 && items.length < MAX_ITEMS && (
          <button type="button" className="btn-ikincil" onClick={() => inputRef.current?.click()}><Plus className="w-4 h-4" aria-hidden="true" />Dosya ekle</button>
        )}

        <DeliveryFields value={delivery} onChange={setDelivery} idPrefix="sepet" />
        <Field id="sepet-not" label="Not" note="isteğe bağlı">
          <textarea id="sepet-not" rows={2} maxLength={1000} value={note} onChange={(e) => setNote(e.target.value)} className="girdi resize-y" placeholder="Teslim tarihi, özel istek…" />
        </Field>

        {items.length > 0 && (
          <div className="flex items-baseline justify-between rounded-md bg-levha-koyu px-3 py-2">
            <span className="text-sm text-tebesir-soluk">
              Tahmini toplam{known.length < items.length ? ' (renk seçilen ve ölçülen dosyalar)' : ''}{delivery.delivery === 'kargo' ? `, kargo dahil` : ''}
            </span>
            <span className="veri text-isaret">{money(total)}</span>
          </div>
        )}
        <p className="text-xs text-tebesir-silik">Ödeme alınmaz: atölye ekibi her dosyaya fiyat verir, sen onaylarsan üretime alınır.</p>
        {error && <p className="text-sm text-hata" role="alert">{error}</p>}
        <div className="flex justify-end gap-3">
          <button type="button" onClick={onClose} disabled={saving} className="btn-ikincil">Vazgeç</button>
          <button type="submit" disabled={saving || items.length === 0 || items.some((x) => x.measuring)} className="btn-ana">{saving ? 'Gönderiliyor…' : `Sepeti gönder (${items.length})`}</button>
        </div>
      </form>
    </Modal>
  );
}
