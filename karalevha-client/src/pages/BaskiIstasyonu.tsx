import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Check, Inbox, Plus, UploadCloud, X } from 'lucide-react';
import { API_URL, api } from '../services/api';
import { useAuth } from '../context/AuthContext';
import type { Filament, PrintOrder, PrintTariff } from '../types';
import EmptyState from '../components/ui/EmptyState';
import PageHeader from '../components/ui/PageHeader';
import Skeleton from '../components/ui/Skeleton';
import ModelPreview from '../components/ModelPreview';
import FilamentStock from '../components/market/FilamentStock';
import CheckoutModal, { type CartItem } from '../components/baski/CheckoutModal';
import PrintOrderCard from '../components/baski/PrintOrderCard';
import LegacyOrders from '../components/baski/LegacyOrders';
import { isClosed, money, priceOf } from '../components/baski/printParts';

type Tab = 'istasyon' | 'siparislerim' | 'yonetim' | 'filament';

const MAX_SIZE = 50 * 1024 * 1024; // sunucuyla aynı
const MATERIAL_ORDER = ['PLA', 'PETG', 'ABS', 'TPU (esnek)'];

const fmt = (n: number) => n.toLocaleString('tr-TR', { maximumFractionDigits: 1 });

/**
 * 3B Baskı İstasyonu (eski KaraLevha v2.6'daki istasyon): STL parçalarını yükle, her birini 3B olarak gör,
 * malzeme, renk ve doluluk seç; fiyat anında hesaplanır. Sipariş penceresinde iletişim ve teslimat bilgisi
 * verilir. Yöneticiler üretim kuyruğunu ve filament stoğunu buradan yönetir.
 */
export default function BaskiIstasyonu() {
  const { user } = useAuth();
  const [params, setParams] = useSearchParams();
  const [tariff, setTariff] = useState<PrintTariff | null>(null);
  const [filaments, setFilaments] = useState<Filament[] | null>(null);
  const [items, setItems] = useState<CartItem[]>([]);
  const [activeKey, setActiveKey] = useState<string | null>(null);
  const [dragging, setDragging] = useState(false);
  const [notice, setNotice] = useState('');
  const [checkout, setCheckout] = useState(false);
  const [placed, setPlaced] = useState<PrintOrder | null>(null);
  const [mine, setMine] = useState<PrintOrder[] | null>(null);
  const [queue, setQueue] = useState<PrintOrder[] | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);

  // Eski Market bağlantıları (?sekme=gelen) üretim kuyruğuna gider
  const asked = params.get('sekme');
  const tab: Tab =
    asked === 'siparislerim' && user ? 'siparislerim'
    : (asked === 'yonetim' || asked === 'gelen') && user?.isAdmin ? 'yonetim'
    : asked === 'filament' && user?.isAdmin ? 'filament'
    : 'istasyon';
  const setTab = (t: Tab) => setParams((p) => { const n = new URLSearchParams(p); n.set('sekme', t); return n; }, { replace: true });

  useEffect(() => {
    api<PrintTariff>('/api/baski/tarife').then(setTariff).catch(() => setTariff({ plaPerCm3: 1, otherPerCm3: 1.5, shippingFee: 200, maxItems: 10 }));
    api<Filament[]>('/api/filamentler').then(setFilaments).catch(() => setFilaments([]));
  }, []);

  const loadMine = useCallback(() => {
    if (!user) return;
    api<PrintOrder[]>('/api/baski/siparislerim').then(setMine).catch(() => setMine([]));
  }, [user]);
  const loadQueue = useCallback(() => {
    if (!user?.isAdmin) return;
    api<PrintOrder[]>('/api/baski/siparisler').then(setQueue).catch(() => setQueue([]));
  }, [user?.isAdmin]);
  useEffect(loadMine, [loadMine]);
  useEffect(loadQueue, [loadQueue]);

  // Önizleme adresleri sayfadan çıkınca bırakılır
  const urlsRef = useRef<string[]>([]);
  useEffect(() => () => urlsRef.current.forEach((u) => URL.revokeObjectURL(u)), []);

  /** Stokta rengi olan malzemeler (PLA önce) */
  const materials = MATERIAL_ORDER.filter((m) => filaments?.some((f) => f.material === m && f.inStock));
  const firstFilament = (material: string) => filaments?.find((f) => f.material === material && f.inStock)?.id ?? null;

  const addFile = useCallback(
    async (file: File) => {
      setNotice('');
      if (!file.name.toLowerCase().endsWith('.stl')) return setNotice(`${file.name}: yalnızca .stl dosyası yüklenebilir.`);
      if (file.size > MAX_SIZE) return setNotice(`${file.name}: dosya en fazla 50 MB olabilir.`);
      const key = `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
      const url = URL.createObjectURL(file);
      urlsRef.current.push(url);
      const material = materials[0] ?? 'PLA';
      setItems((list) => [...list, { key, file, url, material, filamentId: firstFilament(material), infill: 20, volumeCm3: null, size: null, status: 'olculuyor', price: null }]);
      setActiveKey(key);
      const form = new FormData();
      form.append('file', file);
      try {
        const r = await api<{ volumeCm3: number; sizeX: number; sizeY: number; sizeZ: number }>('/api/baski/analiz', { method: 'POST', body: form });
        setItems((list) => list.map((i) => (i.key === key ? { ...i, status: 'hazir', volumeCm3: r.volumeCm3, size: { x: r.sizeX, y: r.sizeY, z: r.sizeZ } } : i)));
      } catch (err) {
        setItems((list) => list.map((i) => (i.key === key ? { ...i, status: 'hata', error: err instanceof Error ? err.message : 'Ölçülemedi.' } : i)));
      }
    },
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [filaments],
  );

  const addFiles = async (files: FileList | File[] | null) => {
    if (!files) return;
    const room = (tariff?.maxItems ?? 10) - items.length;
    const list = Array.from(files);
    if (list.length > room) setNotice(`Bir siparişte en fazla ${tariff?.maxItems ?? 10} parça olabilir; fazlası eklenmedi.`);
    await Promise.all(list.slice(0, Math.max(0, room)).map((f) => addFile(f)));
  };

  // ?kaynak=model:5 ya da dosya:7 — projedeki "Ürettir": projedeki STL sepete hazır gelir
  useEffect(() => {
    const raw = params.get('kaynak');
    if (!raw || !user || filaments === null || tariff === null) return;
    setParams((p) => { const n = new URLSearchParams(p); n.delete('kaynak'); return n; }, { replace: true });
    const [type, idText] = raw.split(':');
    if ((type !== 'model' && type !== 'dosya') || !Number(idText)) return;
    api<{ fileName: string; fileUrl: string }>(`/api/market/kaynak?tur=${type}&id=${Number(idText)}`)
      .then(async (info) => {
        if (!info.fileName.toLowerCase().endsWith('.stl')) {
          setNotice(`${info.fileName}: Baskı İstasyonu yalnızca STL dosyası kabul eder.`);
          return;
        }
        const res = await fetch(`${API_URL}${info.fileUrl}`);
        if (!res.ok) throw new Error('Projedeki dosya indirilemedi.');
        await addFile(new File([await res.blob()], info.fileName));
      })
      .catch((err) => setNotice(err instanceof Error ? err.message : 'Projedeki dosya bulunamadı.'));
  }, [params, user, filaments, tariff, setParams, addFile]);

  const patch = (key: string, p: Partial<CartItem>) => setItems((list) => list.map((i) => (i.key === key ? { ...i, ...p } : i)));
  const remove = (key: string) => {
    setItems((list) => {
      const next = list.filter((i) => i.key !== key);
      if (activeKey === key) setActiveKey(next[0]?.key ?? null);
      return next;
    });
  };

  const priced = items.map((i) => ({ ...i, price: tariff && i.volumeCm3 != null ? priceOf(i.volumeCm3, i.material, i.infill, tariff) : null }));
  const active = priced.find((i) => i.key === activeKey) ?? null;
  const activeIndex = priced.findIndex((i) => i.key === activeKey);
  const total = priced.reduce((s, i) => s + (i.price ?? 0), 0);
  const stockProblem = priced.some((i) => i.filamentId == null || !filaments?.some((f) => f.id === i.filamentId && f.inStock));
  const measuring = priced.some((i) => i.status === 'olculuyor');
  const broken = priced.some((i) => i.status === 'hata');
  const canOrder = !!user && priced.length > 0 && !stockProblem && !measuring && !broken;
  const activeColour = filaments?.find((f) => f.id === active?.filamentId)?.colorHex ?? '#9aa0a6';

  const onDrop = (e: React.DragEvent) => {
    e.preventDefault();
    setDragging(false);
    if (!user) return;
    void addFiles(e.dataTransfer.files);
  };

  const openCount = (mine ?? []).filter((o) => !isClosed(o.status)).length;
  const queueCount = (queue ?? []).filter((o) => !isClosed(o.status)).length;
  const tabs: { id: Tab; label: string; count?: number }[] = [
    { id: 'istasyon', label: 'İstasyon' },
    ...(user ? [{ id: 'siparislerim' as Tab, label: 'Siparişlerim', count: openCount }] : []),
    ...(user?.isAdmin ? [{ id: 'yonetim' as Tab, label: 'Üretim kuyruğu', count: queueCount }, { id: 'filament' as Tab, label: 'Filamentler' }] : []),
  ];

  const replace = (list: PrintOrder[] | null, o: PrintOrder) => (list ?? []).map((x) => (x.id === o.id ? o : x));

  return (
    <div>
      <PageHeader title="3B Baskı İstasyonu" description="STL dosyanı yükle; malzeme, renk ve doluluğu seç, fiyatı hemen gör. Atölye ekibi seninle iletişime geçer." />

      <div className="flex items-center gap-1 mb-6 border-b border-levha-cizgi" role="tablist">
        {tabs.map((t) => (
          <button
            key={t.id}
            type="button"
            role="tab"
            aria-selected={tab === t.id}
            onClick={() => setTab(t.id)}
            className={`-mb-px inline-flex items-center gap-2 px-3 py-2 text-sm font-medium border-b-2 transition-colors ${tab === t.id ? 'border-isaret text-tebesir' : 'border-transparent text-tebesir-silik hover:text-tebesir'}`}
          >
            {t.label}
            {!!t.count && <span className="veri text-isaret">{t.count}</span>}
          </button>
        ))}
      </div>

      {tab === 'istasyon' && placed && (
        <div className="kart max-w-lg mx-auto p-8 text-center">
          <span className="mx-auto mb-4 grid place-items-center w-12 h-12 rounded-full bg-isaret text-levha-koyu"><Check className="w-6 h-6" strokeWidth={3} aria-hidden="true" /></span>
          <h2 className="font-display font-semibold text-xl text-tebesir">Siparişin alındı (#{placed.id})</h2>
          <p className="mt-2 text-sm text-tebesir-soluk">
            {placed.items.length} parça, toplam <span className="veri text-tebesir">{money(placed.total)}</span>. Atölye ekibi seçtiğin yoldan seninle iletişime geçecek.
          </p>
          <div className="mt-6 flex flex-wrap justify-center gap-3">
            <button type="button" className="btn-ana" onClick={() => setPlaced(null)}>Yeni sipariş</button>
            <button type="button" className="btn-ikincil" onClick={() => { setPlaced(null); setTab('siparislerim'); }}>Siparişlerime git</button>
          </div>
        </div>
      )}

      {tab === 'istasyon' && !placed && (
        <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_20rem]">
          <input ref={inputRef} type="file" accept=".stl" multiple className="hidden" onChange={(e) => { void addFiles(e.target.files); e.target.value = ''; }} />

          {/* Sol: önizleme ve parça şeridi */}
          <section className="kart overflow-hidden flex flex-col" aria-label="Parçalar" onDragOver={(e) => { e.preventDefault(); if (user) setDragging(true); }} onDragLeave={() => setDragging(false)} onDrop={onDrop}>
            <div className="relative h-[22rem] sm:h-[30rem] bg-levha-koyu">
              {active ? (
                <>
                  <ModelPreview key={active.key} url={active.url} format="stl" color={activeColour} />
                  {dragging && <div className="absolute inset-0 grid place-items-center bg-levha-koyu/80 border-2 border-dashed border-isaret text-sm text-tebesir">Bırak, sepete eklensin</div>}
                </>
              ) : (
                <div className={`absolute inset-4 sm:inset-10 grid place-items-center rounded-lg border-2 border-dashed transition-colors ${dragging ? 'border-isaret bg-isaret/5' : 'border-levha-cizgi'}`}>
                  <div className="text-center px-4">
                    <UploadCloud className="w-8 h-8 mx-auto mb-3 text-tebesir-silik" strokeWidth={1.5} aria-hidden="true" />
                    {user ? (
                      <>
                        <button type="button" className="btn-ana" onClick={() => inputRef.current?.click()}>STL dosyası seç</button>
                        <p className="mt-3 text-sm text-tebesir-silik">ya da dosyayı buraya sürükle · en fazla 50 MB</p>
                      </>
                    ) : (
                      <>
                        <Link to="/auth" state={{ from: '/market' }} className="btn-ana">Sipariş için giriş yap</Link>
                        <p className="mt-3 text-sm text-tebesir-silik">Parçalarını yükleyip fiyatını görmek için giriş yapman gerekiyor.</p>
                      </>
                    )}
                  </div>
                </div>
              )}
            </div>
            {priced.length > 0 && (
              <ol className="flex items-stretch gap-3 overflow-x-auto p-3 border-t border-levha-cizgi" aria-label="Sepetteki parçalar">
                {priced.map((i, n) => {
                  const colour = filaments?.find((f) => f.id === i.filamentId)?.colorHex;
                  const on = i.key === activeKey;
                  return (
                    <li key={i.key} className={`relative shrink-0 w-28 rounded-md border ${on ? 'border-isaret bg-levha-yuzey' : 'border-levha-cizgi hover:border-tebesir-silik'}`}>
                      <button type="button" onClick={() => setActiveKey(i.key)} aria-pressed={on} className="w-full h-full px-2 pt-2 pb-3 text-center">
                        <span className={`block font-display font-bold text-lg ${on ? 'text-isaret' : 'text-tebesir-soluk'}`}>{n + 1}</span>
                        <span className="block text-xs text-tebesir-soluk truncate">{i.file.name}</span>
                        <span className="block text-[11px] text-tebesir-silik">{i.status === 'olculuyor' ? 'ölçülüyor…' : i.status === 'hata' ? 'okunamadı' : i.price != null ? money(i.price) : ''}</span>
                        <span className="absolute left-1/2 -translate-x-1/2 bottom-1.5 w-6 h-1 rounded-full" style={{ backgroundColor: colour ?? 'transparent' }} aria-hidden="true" />
                      </button>
                      <button type="button" onClick={() => remove(i.key)} className="absolute top-1 right-1 p-0.5 rounded text-tebesir-silik hover:text-hata" aria-label={`${i.file.name} parçasını çıkar`}>
                        <X className="w-3.5 h-3.5" />
                      </button>
                    </li>
                  );
                })}
                {priced.length < (tariff?.maxItems ?? 10) && (
                  <li className="shrink-0">
                    <button type="button" onClick={() => inputRef.current?.click()} className="w-28 h-full min-h-[4.5rem] grid place-items-center rounded-md border-2 border-dashed border-levha-cizgi text-tebesir-silik hover:text-tebesir hover:border-tebesir-silik" aria-label="Parça ekle">
                      <Plus className="w-6 h-6" />
                    </button>
                  </li>
                )}
              </ol>
            )}
          </section>

          {/* Sağ: parça ayarları ve toplam */}
          <aside className="flex flex-col gap-4">
            <div className="kart p-4">
              {filaments === null || tariff === null ? (
                <Skeleton className="h-40" />
              ) : !active ? (
                <p className="py-8 text-center text-sm text-tebesir-silik">Bir parça yükleyince malzemesini, rengini ve doluluğunu burada seçersin.</p>
              ) : (
                <div className="space-y-4">
                  <div>
                    <h2 className="font-display font-semibold text-tebesir">Parça {activeIndex + 1}</h2>
                    <p className="text-xs text-tebesir-silik truncate" title={active.file.name}>{active.file.name}</p>
                  </div>
                  {active.status === 'hata' && <p className="text-sm text-hata" role="alert">{active.error} Bu parçayı çıkar ya da başka bir dosya yükle.</p>}
                  <div>
                    <label htmlFor="b-malzeme" className="etiket block mb-1">Malzeme</label>
                    <select id="b-malzeme" className="girdi" value={active.material} onChange={(e) => patch(active.key, { material: e.target.value, filamentId: firstFilament(e.target.value) })}>
                      {(materials.includes(active.material) ? materials : [active.material, ...materials]).map((m) => <option key={m}>{m}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="b-doluluk" className="etiket block mb-1">Doluluk: %{active.infill}</label>
                    <input id="b-doluluk" type="range" min={10} max={100} step={10} value={active.infill} onChange={(e) => patch(active.key, { infill: Number(e.target.value) })} className="w-full accent-isaret" />
                  </div>
                  <div>
                    <p className="etiket mb-1.5">Renk ({active.material})</p>
                    {(() => {
                      const colours = filaments.filter((f) => f.material === active.material && f.inStock);
                      if (colours.length === 0) return <p className="text-sm text-hata">Atölyede şu an stokta {active.material} yok.</p>;
                      return (
                        <div className="flex flex-wrap gap-2" role="radiogroup" aria-label="Renk">
                          {colours.map((f) => (
                            <button
                              key={f.id}
                              type="button"
                              role="radio"
                              aria-checked={active.filamentId === f.id}
                              aria-label={f.colorName}
                              title={f.colorName}
                              onClick={() => patch(active.key, { filamentId: f.id })}
                              className={`w-8 h-8 rounded-full border-2 ${active.filamentId === f.id ? 'border-isaret ring-2 ring-isaret/40' : 'border-levha-cizgi'}`}
                              style={{ backgroundColor: f.colorHex }}
                            />
                          ))}
                        </div>
                      );
                    })()}
                  </div>
                  <dl className="rounded-md bg-levha-koyu px-3 py-2 text-sm grid grid-cols-[auto_1fr] gap-x-3 gap-y-1">
                    <dt className="text-tebesir-silik">Hacim</dt>
                    <dd className="veri text-right">{active.volumeCm3 != null ? `${fmt(active.volumeCm3)} cm³` : active.status === 'olculuyor' ? 'ölçülüyor…' : '—'}</dd>
                    <dt className="text-tebesir-silik">Ölçüler</dt>
                    <dd className="veri text-right">{active.size ? `${fmt(active.size.x)} × ${fmt(active.size.y)} × ${fmt(active.size.z)} mm` : '—'}</dd>
                    <dt className="text-tebesir-silik">Parça fiyatı</dt>
                    <dd className="veri text-right text-tebesir">{active.price != null ? money(active.price) : '—'}</dd>
                  </dl>
                </div>
              )}
            </div>

            <div className="kart p-4">
              <div className="flex items-baseline justify-between">
                <span className="text-sm text-tebesir-soluk">Tahmini toplam</span>
                <span className="veri text-2xl text-isaret">{priced.length > 0 ? money(total) : '—'}</span>
              </div>
              <p className="mt-1 text-xs text-tebesir-silik">Kargo seçersen {money(tariff?.shippingFee ?? 200)} eklenir. Ödeme siteden alınmaz.</p>
              <button type="button" className="btn-ana w-full justify-center mt-4" disabled={!canOrder} onClick={() => setCheckout(true)}>
                {priced.length > 0 && stockProblem ? 'Stokta olmayan renk var' : 'Sipariş ver'}
              </button>
              {notice && <p className="mt-3 text-sm text-hata" role="alert">{notice}</p>}
            </div>
          </aside>
        </div>
      )}

      {tab === 'siparislerim' && user && (
        <div className="max-w-4xl space-y-4">
          {mine === null ? (
            <Skeleton className="h-40" />
          ) : mine.length === 0 ? (
            <EmptyState icon={Inbox} title="Henüz baskı siparişin yok" description="İstasyon sekmesinden parçalarını yükleyip sipariş verebilirsin." action={<button type="button" className="btn-ikincil" onClick={() => setTab('istasyon')}>İstasyona git</button>} />
          ) : (
            mine.map((o) => <PrintOrderCard key={o.id} order={o} onChange={(next) => setMine((l) => replace(l, next))} />)
          )}
          <LegacyOrders />
        </div>
      )}

      {tab === 'yonetim' && user?.isAdmin && (
        <div className="max-w-5xl">
          {queue === null ? (
            <Skeleton className="h-40" />
          ) : (
            <>
              <h2 className="font-display font-semibold text-base text-tebesir mb-3">Üretim kuyruğu</h2>
              {queue.filter((o) => !isClosed(o.status)).length === 0 ? (
                <p className="text-sm text-tebesir-silik">Açık sipariş yok.</p>
              ) : (
                <div className="space-y-4">
                  {queue.filter((o) => !isClosed(o.status)).map((o) => <PrintOrderCard key={o.id} order={o} staff onChange={(next) => setQueue((l) => replace(l, next))} />)}
                </div>
              )}
              <h2 className="font-display font-semibold text-base text-tebesir mt-10 mb-3">Arşiv</h2>
              {queue.filter((o) => isClosed(o.status)).length === 0 ? (
                <p className="text-sm text-tebesir-silik">Teslim edilen ya da iptal edilen sipariş yok.</p>
              ) : (
                <div className="space-y-4">
                  {queue.filter((o) => isClosed(o.status)).map((o) => <PrintOrderCard key={o.id} order={o} staff onChange={(next) => setQueue((l) => replace(l, next))} />)}
                </div>
              )}
              <LegacyOrders staff />
            </>
          )}
        </div>
      )}

      {tab === 'filament' && user?.isAdmin && <FilamentStock />}

      {checkout && tariff && filaments && (
        <CheckoutModal
          items={priced}
          filaments={filaments}
          tariff={tariff}
          onClose={() => setCheckout(false)}
          onDone={(order) => {
            setCheckout(false);
            setPlaced(order);
            setItems([]);
            setActiveKey(null);
            setMine((l) => [order, ...(l ?? [])]);
            if (user?.isAdmin) setQueue((l) => [order, ...(l ?? [])]);
          }}
        />
      )}
    </div>
  );
}
