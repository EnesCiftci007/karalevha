import React, { useState } from 'react';
import { api } from '../../services/api';
import { useAuth } from '../../context/AuthContext';
import type { Filament, PrintOrder, PrintTariff } from '../../types';
import Field from '../ui/Field';
import Modal from '../ui/Modal';
import { CONTACTS, money } from './printParts';

export interface CartItem {
  key: string;
  file: File;
  url: string;
  material: string;
  filamentId: number | null;
  infill: number;
  volumeCm3: number | null;
  size: { x: number; y: number; z: number } | null;
  status: 'olculuyor' | 'hazir' | 'hata';
  error?: string;
  price: number | null;
}

/**
 * Sipariş penceresi: parçaların özeti, iletişim bilgileri (ad, telefon, e-posta zorunlu), iletişim tercihi,
 * teslimat (elden / kargo + ücret), adres, not ve toplam. Fiyatı sunucu yeniden hesaplar ve sabitler.
 */
export default function CheckoutModal({
  items,
  filaments,
  tariff,
  onClose,
  onDone,
}: {
  items: CartItem[];
  filaments: Filament[];
  tariff: PrintTariff;
  onClose: () => void;
  onDone: (order: PrintOrder) => void;
}) {
  const { user } = useAuth();
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [email, setEmail] = useState(user?.email ?? '');
  const [contact, setContact] = useState<'whatsapp' | 'sms' | 'eposta'>('whatsapp');
  const [delivery, setDelivery] = useState<'elden' | 'kargo'>('elden');
  const [address, setAddress] = useState('');
  const [note, setNote] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const subtotal = items.reduce((sum, i) => sum + (i.price ?? 0), 0);
  const total = subtotal + (delivery === 'kargo' ? tariff.shippingFee : 0);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (saving) return;
    setSaving(true);
    setError('');
    const form = new FormData();
    items.forEach((i) => {
      form.append('files', i.file);
      form.append('filamentIds', String(i.filamentId ?? 0));
      form.append('infills', String(i.infill));
    });
    form.append('name', name.trim());
    form.append('phone', phone.trim());
    form.append('email', email.trim());
    form.append('contact', contact);
    form.append('delivery', delivery);
    if (delivery === 'kargo') form.append('address', address.trim());
    if (note.trim()) form.append('note', note.trim());
    try {
      onDone(await api<PrintOrder>('/api/baski/siparis', { method: 'POST', body: form }));
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Sipariş gönderilemedi.');
      setSaving(false);
    }
  };

  return (
    <Modal title="Sipariş bilgileri" onClose={() => !saving && onClose()}>
      <form onSubmit={submit} className="p-5 space-y-4">
        <p className="text-sm text-tebesir-soluk">
          Atölye ekibi bu bilgilerle seninle iletişime geçer; anlaşmadan önce ücret alınmaz.
        </p>
        <div className="rounded-md border border-levha-cizgi bg-levha-koyu px-3 py-2">
          <p className="etiket mb-1.5">Basılacak parçalar</p>
          <ol className="space-y-1">
            {items.map((i, n) => {
              const f = filaments.find((x) => x.id === i.filamentId);
              return (
                <li key={i.key} className="flex items-center gap-2 text-sm">
                  <span className="min-w-0 flex-1 truncate text-tebesir">{n + 1}. {i.file.name}</span>
                  <span className="shrink-0 inline-flex items-center gap-1.5 text-xs text-tebesir-soluk">
                    <span className="w-2.5 h-2.5 rounded-full border border-levha-cizgi" style={{ backgroundColor: f?.colorHex }} aria-hidden="true" />
                    {i.material} · {f?.colorName ?? '—'} · %{i.infill}
                  </span>
                  <span className="shrink-0 veri text-tebesir">{i.price != null ? money(i.price) : '—'}</span>
                </li>
              );
            })}
          </ol>
        </div>

        <Field id="b-ad" label="Ad soyad">
          <input id="b-ad" className="girdi" required minLength={2} maxLength={100} autoComplete="name" autoFocus value={name} onChange={(e) => setName(e.target.value)} />
        </Field>
        <div className="grid sm:grid-cols-2 gap-3">
          <Field id="b-tel" label="Telefon">
            <input id="b-tel" type="tel" inputMode="tel" className="girdi" required maxLength={20} autoComplete="tel" value={phone} onChange={(e) => setPhone(e.target.value)} placeholder="05xx xxx xx xx" />
          </Field>
          <Field id="b-eposta" label="E-posta">
            <input id="b-eposta" type="email" className="girdi" required maxLength={254} autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} />
          </Field>
        </div>
        <div className="grid sm:grid-cols-2 gap-3">
          <Field id="b-iletisim" label="Sana nasıl ulaşalım">
            <select id="b-iletisim" className="girdi" value={contact} onChange={(e) => setContact(e.target.value as typeof contact)}>
              {CONTACTS.map((c) => <option key={c.id} value={c.id}>{c.label}</option>)}
            </select>
          </Field>
          <Field id="b-teslimat" label="Teslimat">
            <select id="b-teslimat" className="girdi" value={delivery} onChange={(e) => setDelivery(e.target.value as typeof delivery)}>
              <option value="elden">Atölyeden elden (ücretsiz)</option>
              <option value="kargo">Kargo (+{money(tariff.shippingFee)})</option>
            </select>
          </Field>
        </div>
        {delivery === 'kargo' && (
          <Field id="b-adres" label="Kargo adresi">
            <textarea id="b-adres" className="girdi resize-y" rows={3} required minLength={10} maxLength={500} autoComplete="street-address" value={address} onChange={(e) => setAddress(e.target.value)} />
          </Field>
        )}
        <Field id="b-not" label="Not" note="isteğe bağlı">
          <textarea id="b-not" className="girdi resize-y" rows={2} maxLength={1000} value={note} onChange={(e) => setNote(e.target.value)} placeholder="Teslim tarihi, aranabileceğin saatler…" />
        </Field>

        <div className="flex items-baseline justify-between rounded-md bg-levha-koyu px-3 py-2">
          <span className="text-sm text-tebesir-soluk">Toplam{delivery === 'kargo' ? ' (kargo dahil)' : ''}</span>
          <span className="veri text-lg text-isaret">{money(total)}</span>
        </div>
        <p className="text-xs text-tebesir-silik">Telefon, e-posta ve adresini yalnızca sen ve atölye ekibi görür.</p>
        {error && <p className="text-sm text-hata" role="alert">{error}</p>}
        <div className="flex justify-end gap-3">
          <button type="button" onClick={onClose} disabled={saving} className="btn-ikincil">Vazgeç</button>
          <button type="submit" disabled={saving} className="btn-ana">{saving ? 'Gönderiliyor…' : 'Siparişi gönder'}</button>
        </div>
      </form>
    </Modal>
  );
}
