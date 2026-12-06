import { useState } from 'react';
import { Download } from 'lucide-react';
import { api } from '../../services/api';
import type { PrintOrder, PrintStatus } from '../../types';
import { formatSize } from '../../services/files';
import { fullDate, timeAgo } from '../../utils/time';
import Badge from '../ui/Badge';
import UserLink from '../ui/UserLink';
import { CONTACTS, STATUSES, downloadPart, isClosed, money, statusTone } from './printParts';

/**
 * Bir baskı siparişi: başlık (numara, tarih, durum), iletişim ve teslimat, not, parçalar ve tutar.
 * Yönetici durumu seçerek ilerletir; sahibi hazırlanmaya başlamamış siparişi iptal edebilir.
 */
export default function PrintOrderCard({ order, staff = false, onChange }: { order: PrintOrder; staff?: boolean; onChange: (o: PrintOrder) => void }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const closed = isClosed(order.status);

  const run = async (call: () => Promise<PrintOrder>) => {
    setBusy(true);
    setError('');
    try {
      onChange(await call());
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Olmadı, tekrar dene.');
    } finally {
      setBusy(false);
    }
  };

  const setStatus = (status: PrintStatus) =>
    run(() => api<PrintOrder>(`/api/baski/siparis/${order.id}/durum`, { method: 'PUT', body: JSON.stringify({ status }) }));
  const cancel = () => run(() => api<PrintOrder>(`/api/baski/siparis/${order.id}/iptal`, { method: 'POST' }));

  return (
    <article className={`kart p-4 ${closed && staff ? 'opacity-70' : ''}`} aria-label={`Sipariş #${order.id}`}>
      <header className="flex flex-wrap items-center gap-x-3 gap-y-2 pb-3 border-b border-levha-cizgi">
        <h3 className="font-display font-semibold text-tebesir">Sipariş #{order.id}</h3>
        <time className="text-xs text-tebesir-silik" dateTime={order.createdAt} title={fullDate(order.createdAt)}>{timeAgo(order.createdAt)}</time>
        {staff && <span className="text-xs text-tebesir-silik"><UserLink username={order.username} /></span>}
        <span className="ml-auto flex items-center gap-2">
          <Badge tone={statusTone(order.status)}>{order.statusLabel}</Badge>
          {staff && (
            <select
              aria-label={`Sipariş #${order.id} durumu`}
              className="girdi h-8 w-auto text-sm"
              value={order.status}
              disabled={busy}
              onChange={(e) => setStatus(e.target.value as PrintStatus)}
            >
              {STATUSES.map((s) => <option key={s.id} value={s.id}>{s.label}</option>)}
            </select>
          )}
          {!staff && order.status === 'alindi' && (
            <button type="button" className="btn-sade h-8" disabled={busy} onClick={cancel}>İptal et</button>
          )}
        </span>
      </header>

      <div className="grid sm:grid-cols-3 gap-4 py-3 text-sm">
        <div>
          <p className="etiket mb-1">İletişim</p>
          <p className="text-tebesir">{order.name}</p>
          <p className="veri">{order.phone}</p>
          <p className="text-tebesir-soluk break-all">{order.email}</p>
          <p className="text-tebesir-silik">Tercih: {CONTACTS.find((c) => c.id === order.contactPreference)?.label ?? order.contactPreference}</p>
        </div>
        <div>
          <p className="etiket mb-1">Teslimat</p>
          <p className="text-tebesir">{order.delivery === 'kargo' ? 'Kargo' : 'Atölyeden elden'}</p>
          {order.address && <p className="text-tebesir-soluk whitespace-pre-wrap break-words">{order.address}</p>}
        </div>
        <div className="sm:text-right">
          <p className="etiket mb-1">Tutar</p>
          <p className="veri text-lg text-isaret">{money(order.total)}</p>
          {order.shippingFee > 0 && <p className="text-xs text-tebesir-silik">{money(order.subtotal)} + kargo {money(order.shippingFee)}</p>}
        </div>
      </div>

      {order.note && (
        <p className="mb-3 rounded-md border-l-2 border-isaret bg-levha-koyu px-3 py-2 text-sm text-tebesir-soluk whitespace-pre-wrap break-words">{order.note}</p>
      )}

      <ul className="rounded-md border border-levha-cizgi divide-y divide-levha-cizgi" aria-label="Parçalar">
        {order.items.map((i) => (
          <li key={i.id} className="flex flex-wrap items-center gap-x-4 gap-y-1 px-3 py-2 text-sm">
            <span className="min-w-0 flex-1 truncate text-tebesir">{i.fileName}</span>
            <span className="inline-flex items-center gap-1.5 text-tebesir-soluk">
              <span className="w-2.5 h-2.5 rounded-full border border-levha-cizgi" style={{ backgroundColor: i.colorHex }} aria-hidden="true" />
              {i.material} · {i.colorName} · %{i.infill}
            </span>
            <span className="veri">{i.volumeCm3.toLocaleString('tr-TR')} cm³</span>
            <span className="veri text-tebesir">{money(i.price)}</span>
            <button
              type="button"
              className="btn-sade h-8 px-2"
              title={`${i.fileName} (${formatSize(i.fileSize)})`}
              aria-label={`${i.fileName} indir`}
              onClick={() => downloadPart(i.id, i.fileName).catch((err) => setError(err instanceof Error ? err.message : 'İndirilemedi.'))}
            >
              <Download className="w-4 h-4" aria-hidden="true" />
            </button>
          </li>
        ))}
      </ul>
      {error && <p className="mt-2 text-sm text-hata" role="alert">{error}</p>}
    </article>
  );
}
