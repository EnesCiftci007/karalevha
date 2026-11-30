import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { api } from '../services/api';
import { Logo, Wordmark } from '../components/brand/Brand';
import Field from '../components/ui/Field';

/**
 * Şifremi unuttum. Bağlantısız açılırsa (/sifremi-unuttum) e-posta adresi istenir ve sıfırlama bağlantısı
 * gönderilir; e-postadaki bağlantıyla açılırsa (/sifre-sifirla?email=...&token=...) yeni şifre belirlenir.
 */
export default function SifreSifirla() {
  const [params] = useSearchParams();
  const token = params.get('token');
  const linkEmail = params.get('email');
  const [email, setEmail] = useState(params.get('email') ?? '');
  const [password, setPassword] = useState('');
  const [repeat, setRepeat] = useState('');
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<{ ok: boolean; message: string } | null>(null);
  const [done, setDone] = useState(false);

  const mismatch = repeat.length > 0 && repeat !== password;

  const requestLink = async (e: React.FormEvent) => {
    e.preventDefault();
    if (busy || !email.trim()) return;
    setBusy(true);
    setResult(null);
    try {
      const d = await api<{ message: string }>('/api/auth/sifremi-unuttum', { method: 'POST', body: JSON.stringify({ email: email.trim() }) });
      setResult({ ok: true, message: d.message });
      setDone(true);
    } catch (err) {
      setResult({ ok: false, message: err instanceof Error ? err.message : 'Gönderilemedi.' });
    } finally {
      setBusy(false);
    }
  };

  const reset = async (e: React.FormEvent) => {
    e.preventDefault();
    if (busy) return;
    if (password.length < 6) return setResult({ ok: false, message: 'Şifre en az 6 karakter olmalı.' });
    if (password !== repeat) return setResult({ ok: false, message: 'Şifreler aynı değil.' });
    setBusy(true);
    setResult(null);
    try {
      const d = await api<{ message: string }>('/api/auth/sifre-sifirla', {
        method: 'POST',
        body: JSON.stringify({ email: linkEmail, token, newPassword: password }),
      });
      setResult({ ok: true, message: d.message });
      setDone(true);
    } catch (err) {
      setResult({ ok: false, message: err instanceof Error ? err.message : 'Şifre değiştirilemedi.' });
    } finally {
      setBusy(false);
    }
  };

  const withLink = Boolean(token && linkEmail);

  return (
    <div className="min-h-screen bg-levha flex items-center justify-center px-4">
      <div className="w-full max-w-sm kart p-6">
        <Link to="/" className="inline-flex items-center gap-2.5 mb-6" aria-label="KaraLevha ana sayfa">
          <Logo className="w-7 h-7 text-isaret" />
          <Wordmark className="text-base" />
        </Link>
        <h1 className="font-display font-bold text-lg text-tebesir">{withLink ? 'Yeni şifre belirle' : 'Şifremi unuttum'}</h1>

        {!done && (withLink ? (
          <form onSubmit={reset} className="mt-4 space-y-4">
            <p className="text-sm text-tebesir-soluk">{linkEmail} hesabı için yeni şifreni yaz.</p>
            <Field id="yeni-sifre" label="Yeni şifre (en az 6 karakter)">
              <input id="yeni-sifre" type="password" required minLength={6} maxLength={128} autoComplete="new-password" value={password} onChange={(e) => setPassword(e.target.value)} className="girdi" />
            </Field>
            <Field id="yeni-sifre-tekrar" label="Yeni şifre (tekrar)" error={mismatch ? 'Şifreler aynı değil.' : undefined}>
              <input id="yeni-sifre-tekrar" type="password" required autoComplete="new-password" value={repeat} onChange={(e) => setRepeat(e.target.value)} aria-invalid={mismatch} className="girdi" />
            </Field>
            <button type="submit" disabled={busy} className="btn-ana w-full">{busy ? 'Kaydediliyor…' : 'Şifremi değiştir'}</button>
          </form>
        ) : (
          <form onSubmit={requestLink} className="mt-4 space-y-4">
            <p className="text-sm text-tebesir-soluk">Hesabının e-posta adresini yaz; şifreni sıfırlaman için bir bağlantı gönderelim.</p>
            <Field id="sifirla-eposta" label="E-posta">
              <input id="sifirla-eposta" type="email" required autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} className="girdi" />
            </Field>
            <button type="submit" disabled={busy || !email.trim()} className="btn-ana w-full">{busy ? 'Gönderiliyor…' : 'Bağlantı gönder'}</button>
          </form>
        ))}

        {result && (
          <p role={result.ok ? 'status' : 'alert'} className={`mt-4 text-sm ${result.ok ? 'text-basari' : 'text-hata'}`}>{result.message}</p>
        )}
        {withLink && result && !result.ok && (
          <Link to="/sifremi-unuttum" className="mt-2 inline-block text-sm underline underline-offset-4 text-tebesir hover:text-isaret">Yeni bağlantı iste</Link>
        )}
        <Link to="/auth" className={`${done ? 'btn-ana' : 'btn-ikincil'} w-full mt-6`}>Giriş ekranına dön</Link>
      </div>
    </div>
  );
}
