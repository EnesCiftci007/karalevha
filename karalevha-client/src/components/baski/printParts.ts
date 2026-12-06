import { apiFetch } from '../../services/api';
import type { PrintStatus, PrintTariff } from '../../types';

export const money = (n: number) => n.toLocaleString('tr-TR', { style: 'currency', currency: 'TRY' });

/** Sunucudaki formülün aynısı (kesin fiyatı sunucu yazar): hacim × malzeme katsayısı × doluluk / 20 */
export function priceOf(volumeCm3: number, material: string, infill: number, t: PrintTariff): number {
  return Math.round(volumeCm3 * (material === 'PLA' ? t.plaPerCm3 : t.otherPerCm3) * (infill / 20) * 100) / 100;
}

export const STATUSES: { id: PrintStatus; label: string }[] = [
  { id: 'alindi', label: 'Sipariş Alındı' },
  { id: 'hazirlaniyor', label: 'Hazırlanıyor' },
  { id: 'kargoda', label: 'Kargoya Verildi' },
  { id: 'teslim', label: 'Teslim Edildi' },
  { id: 'iptal', label: 'İptal Edildi' },
];

export const CONTACTS: { id: 'whatsapp' | 'sms' | 'eposta'; label: string }[] = [
  { id: 'whatsapp', label: 'WhatsApp' },
  { id: 'sms', label: 'SMS' },
  { id: 'eposta', label: 'E-posta' },
];

export const isClosed = (s: PrintStatus) => s === 'teslim' || s === 'iptal';

export function statusTone(s: PrintStatus): 'notr' | 'isaret' | 'basari' | 'hata' {
  return s === 'teslim' ? 'basari' : s === 'iptal' ? 'hata' : s === 'alindi' ? 'isaret' : 'notr';
}

/** Parça dosyası herkese açık değil: oturumla indirilir */
export async function downloadPart(itemId: number, fileName: string) {
  const res = await apiFetch(`/api/baski/parca/${itemId}/dosya`);
  if (!res.ok) throw new Error('Dosya indirilemedi.');
  const url = URL.createObjectURL(await res.blob());
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
