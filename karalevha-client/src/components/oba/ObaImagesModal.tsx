import { useRef, useState } from 'react';
import { api, API_URL } from '../../services/api';
import Modal from '../ui/Modal';

type Kind = 'resim' | 'kapak';

/** Kurucu: oba resmi (kare) ve kapak görseli. Seçince hemen yüklenir. */
export default function ObaImagesModal({ obaId, imagePath, bannerPath, onChanged, onClose }: {
  obaId: string;
  imagePath?: string | null;
  bannerPath?: string | null;
  onChanged: (paths: { imagePath: string | null; bannerPath: string | null }) => void;
  onClose: () => void;
}) {
  const [paths, setPaths] = useState({ imagePath: imagePath ?? null, bannerPath: bannerPath ?? null });
  const [busy, setBusy] = useState<Kind | null>(null);
  const [error, setError] = useState('');
  const inputs = { resim: useRef<HTMLInputElement>(null), kapak: useRef<HTMLInputElement>(null) };

  const change = async (kind: Kind, file: File | null) => {
    if (file && file.size > 5 * 1024 * 1024) return setError('Görsel en fazla 5 MB olabilir.');
    setBusy(kind);
    setError('');
    try {
      let next: { imagePath: string | null; bannerPath: string | null };
      if (file) {
        const form = new FormData();
        form.append('image', file);
        next = await api(`/api/obalar/${obaId}/gorsel?tur=${kind}`, { method: 'POST', body: form });
      } else {
        next = await api(`/api/obalar/${obaId}/gorsel?tur=${kind}`, { method: 'DELETE' });
      }
      setPaths(next);
      onChanged(next);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Görsel kaydedilemedi.');
    } finally {
      setBusy(null);
    }
  };

  const row = (kind: Kind, label: string, hint: string) => {
    const current = kind === 'resim' ? paths.imagePath : paths.bannerPath;
    return (
      <div className="space-y-2">
        <p className="alan-etiketi">{label}</p>
        <div className={`overflow-hidden rounded border border-levha-cizgi bg-levha-koyu flex items-center justify-center ${kind === 'resim' ? 'w-20 h-20' : 'w-full h-24'}`}>
          {current ? <img src={`${API_URL}${current}`} alt="" className="w-full h-full object-cover" /> : <span className="text-xs text-tebesir-silik">Yok</span>}
        </div>
        <input ref={inputs[kind]} type="file" accept="image/png,image/jpeg,image/webp" className="sr-only" tabIndex={-1}
          onChange={(e) => { void change(kind, e.target.files?.[0] ?? null); e.target.value = ''; }} />
        <div className="flex flex-wrap items-center gap-2">
          <button type="button" className="btn-ikincil" disabled={busy !== null} onClick={() => inputs[kind].current?.click()}>
            {busy === kind ? 'Yükleniyor…' : current ? 'Değiştir' : 'Yükle'}
          </button>
          {current && <button type="button" className="btn-sade" disabled={busy !== null} onClick={() => void change(kind, null)}>Kaldır</button>}
          <span className="text-xs text-tebesir-silik">{hint}</span>
        </div>
      </div>
    );
  };

  return (
    <Modal title="Oba görselleri" onClose={onClose}>
      <div className="p-5 space-y-5">
        {row('resim', 'Oba resmi', 'Kare; listede ve kenar çubuğunda görünür.')}
        {row('kapak', 'Kapak görseli', 'Geniş; oba listesindeki kartın üstünde görünür.')}
        <p className="text-xs text-tebesir-silik">JPG, PNG ya da WebP, en fazla 5 MB.</p>
        {error && <p className="text-sm text-hata" role="alert">{error}</p>}
        <div className="flex justify-end"><button type="button" className="btn-ana" onClick={onClose}>Tamam</button></div>
      </div>
    </Modal>
  );
}

/** Kurucu: kullanıcı adıyla davet; kişiye davet bağlantısıyla bildirim gider */
export function InviteUserModal({ obaId, onClose }: { obaId: string; onClose: () => void }) {
  const [username, setUsername] = useState('');
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<{ ok: boolean; text: string } | null>(null);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setResult(null);
    try {
      const d = await api<{ message: string }>(`/api/obalar/${obaId}/davet-et`, { method: 'POST', body: JSON.stringify({ username }) });
      setResult({ ok: true, text: d.message });
      setUsername('');
    } catch (err) {
      setResult({ ok: false, text: err instanceof Error ? err.message : 'Davet gönderilemedi.' });
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal title="Kullanıcı adıyla davet et" onClose={onClose}>
      <form onSubmit={submit} className="p-5 space-y-4">
        <p className="text-sm text-tebesir-soluk">Kişiye davet bağlantısıyla bir bildirim gider; bağlantıyla şifre girmeden katılır.</p>
        <label htmlFor="davet-ad" className="alan-etiketi">Kullanıcı adı</label>
        <input id="davet-ad" autoFocus required maxLength={50} value={username} onChange={(e) => setUsername(e.target.value)} className="girdi" placeholder="ör. ayse_yilmaz" />
        {result && <p className={`text-sm ${result.ok ? 'text-basari' : 'text-hata'}`} role={result.ok ? 'status' : 'alert'}>{result.text}</p>}
        <div className="flex justify-end gap-3">
          <button type="button" className="btn-ikincil" onClick={onClose}>Kapat</button>
          <button type="submit" className="btn-ana" disabled={busy || !username.trim()}>{busy ? 'Gönderiliyor…' : 'Davet et'}</button>
        </div>
      </form>
    </Modal>
  );
}
