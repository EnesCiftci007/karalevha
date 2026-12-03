import Field from '../ui/Field';

export interface DeliveryValue {
  delivery: 'elden' | 'kargo';
  contact: 'site' | 'whatsapp' | 'telefon' | 'eposta';
  phone: string;
  address: string;
}

export const DEFAULT_DELIVERY: DeliveryValue = { delivery: 'elden', contact: 'site', phone: '', address: '' };

/** Sunucudaki Market:ShippingFee varsayılanı; kesin tutarı sipariş yanıtı söyler */
export const SHIPPING_FEE = 200;

export const DELIVERY_LABEL: Record<string, string> = { elden: 'Atölyeden elden teslim', kargo: 'Kargo' };
export const CONTACT_LABEL: Record<string, string> = { site: 'Site üzerinden', whatsapp: 'WhatsApp', telefon: 'Telefon', eposta: 'E-posta' };

/** Formdaki alanları sunucunun beklediği adlarla ekler */
export function appendDelivery(form: FormData, v: DeliveryValue) {
  form.append('delivery', v.delivery);
  form.append('contact', v.contact);
  if (v.phone.trim()) form.append('phone', v.phone.trim());
  if (v.delivery === 'kargo' && v.address.trim()) form.append('address', v.address.trim());
}

/** Teslimat (elden / kargo) ve iletişim tercihi; telefon ve adres yalnızca gerektiğinde istenir */
export default function DeliveryFields({ value, onChange, idPrefix = 'teslim' }: { value: DeliveryValue; onChange: (v: DeliveryValue) => void; idPrefix?: string }) {
  const set = (patch: Partial<DeliveryValue>) => onChange({ ...value, ...patch });
  const needsPhone = value.contact === 'whatsapp' || value.contact === 'telefon';
  return (
    <div className="space-y-3 rounded-md border border-levha-cizgi p-3">
      <div className="grid sm:grid-cols-2 gap-3">
        <Field id={`${idPrefix}-yontem`} label="Teslimat">
          <select id={`${idPrefix}-yontem`} value={value.delivery} onChange={(e) => set({ delivery: e.target.value as DeliveryValue['delivery'] })} className="girdi">
            <option value="elden">Atölyeden elden</option>
            <option value="kargo">Kargo (+{SHIPPING_FEE} TL)</option>
          </select>
        </Field>
        <Field id={`${idPrefix}-iletisim`} label="Sana nasıl ulaşalım">
          <select id={`${idPrefix}-iletisim`} value={value.contact} onChange={(e) => set({ contact: e.target.value as DeliveryValue['contact'] })} className="girdi">
            {Object.entries(CONTACT_LABEL).map(([k, label]) => <option key={k} value={k}>{label}</option>)}
          </select>
        </Field>
      </div>
      {(needsPhone || value.delivery === 'kargo' || value.phone) && (
        <Field id={`${idPrefix}-telefon`} label="Telefon" note={needsPhone ? undefined : 'isteğe bağlı'}>
          <input id={`${idPrefix}-telefon`} type="tel" inputMode="tel" autoComplete="tel" maxLength={20} value={value.phone} onChange={(e) => set({ phone: e.target.value })} className="girdi" placeholder="05xx xxx xx xx" />
        </Field>
      )}
      {value.delivery === 'kargo' && (
        <Field id={`${idPrefix}-adres`} label="Kargo adresi">
          <textarea id={`${idPrefix}-adres`} rows={2} maxLength={500} autoComplete="street-address" value={value.address} onChange={(e) => set({ address: e.target.value })} className="girdi resize-y" />
        </Field>
      )}
      <p className="text-xs text-tebesir-silik">Telefon ve adresini yalnızca sen ve atölye ekibi görür; sipariş için kullanılır.</p>
    </div>
  );
}
