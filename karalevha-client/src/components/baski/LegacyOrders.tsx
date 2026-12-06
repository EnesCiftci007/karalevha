import { useEffect, useState } from 'react';
import { Download } from 'lucide-react';
import { api, apiFetch } from '../../services/api';
import type { MarketOrder, MarketStatus } from '../../types';
import { fullDate, timeAgo } from '../../utils/time';
import { money } from './printParts';

const LEGACY_STATUSES: { id: MarketStatus; label: string }[] = [
  { id: 'alindi', label: 'Alındı' },
  { id: 'fiyatlandi', label: 'Fiyat verildi' },
  { id: 'onaylandi', label: 'Onaylandı' },
  { id: 'uretimde', label: 'Üretimde' },
  { id: 'hazir', label: 'Teslime hazır' },
  { id: 'teslim', label: 'Teslim edildi' },
  { id: 'iptal', label: 'İptal' },
];

async function download(o: MarketOrder) {
  const res = await apiFetch(`/api/market/siparis/${o.id}/dosya`);
  if (!res.ok) throw new Error('Dosya indirilemedi.');
  const url = URL.createObjectURL(await res.blob());
  const a = document.createElement('a');
  a.href = url;
  a.download = o.fileName;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/**
 * Baskı İstasyonu'ndan önceki Market siparişleri: kayıtlar silinmedi, burada görünür. Kişi kendi eski
 * siparişlerini görür; yönetici açık kalanların durumunu ilerletebilir. Hiç yoksa hiçbir şey çizilmez.
 */
export default function LegacyOrders({ staff = false }: { staff?: boolean }) {
  const [orders, setOrders] = useState<MarketOrder[]>([]);
  const [error, setError] = useState('');

  useEffect(() => {
    api<MarketOrder[]>(staff ? '/api/market/siparisler' : '/api/market/siparislerim').then(setOrders).catch(() => setOrders([]));
  }, [staff]);

  const shown = staff ? orders.filter((o) => o.status !== 'teslim' && o.status !== 'iptal') : orders;
  if (shown.length === 0) return null;

  const setStatus = async (o: MarketOrder, status: MarketStatus) => {
    setError('');
    try {
      const saved = await api<MarketOrder>(`/api/market/siparis/${o.id}`, {
        method: 'PUT',
        body: JSON.stringify({ status, price: o.price ?? null, staffNote: o.staffNote ?? null }),
      });
      setOrders((prev) => prev.map((x) => (x.id === saved.id ? saved : x)));
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Kaydedilemedi.');
    }
  };

  return (
    <section className="mt-10" aria-labelledby="eski-siparisler">
      <h2 id="eski-siparisler" className="font-display font-semibold text-base text-tebesir mb-1">Önceki Market siparişleri</h2>
      <p className="text-sm text-tebesir-silik mb-3">{staff ? 'Eski Market\'ten açık kalan siparişler.' : 'Baskı İstasyonu\'ndan önce verdiğin siparişler.'}</p>
      {error && <p className="mb-2 text-sm text-hata" role="alert">{error}</p>}
      <ul className="kart divide-y divide-levha-cizgi">
        {shown.map((o) => (
          <li key={o.id} className="flex flex-wrap items-center gap-x-4 gap-y-1 px-4 py-2.5 text-sm">
            <span className="min-w-0 flex-1 truncate text-tebesir">#{o.id} · {o.fileName}</span>
            <span className="text-tebesir-soluk">{o.serviceName} · {o.material} × {o.quantity}</span>
            {staff && <span className="text-tebesir-silik">{o.username}</span>}
            <time className="text-xs text-tebesir-silik" dateTime={o.createdAt} title={fullDate(o.createdAt)}>{timeAgo(o.createdAt)}</time>
            {(o.price ?? o.estimatedPrice) != null && <span className="veri">{money((o.price ?? o.estimatedPrice)!)}</span>}
            {staff ? (
              <select aria-label={`Eski sipariş #${o.id} durumu`} className="girdi h-8 w-auto text-sm" value={o.status} onChange={(e) => setStatus(o, e.target.value as MarketStatus)}>
                {LEGACY_STATUSES.map((s) => <option key={s.id} value={s.id}>{s.label}</option>)}
              </select>
            ) : (
              <span className="text-tebesir-soluk">{o.statusLabel}</span>
            )}
            <button type="button" className="btn-sade h-8 px-2" aria-label={`${o.fileName} indir`} onClick={() => download(o).catch((err) => setError(err instanceof Error ? err.message : 'İndirilemedi.'))}>
              <Download className="w-4 h-4" aria-hidden="true" />
            </button>
          </li>
        ))}
      </ul>
    </section>
  );
}
