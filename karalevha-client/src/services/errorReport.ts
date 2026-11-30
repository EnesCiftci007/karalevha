import { apiFetch } from './api';

/**
 * Beklenmeyen tarayıcı hatalarını API'nin günlüğüne bildirir (/api/istemci-hatasi); canlıda bir sayfa
 * çökünce haberimiz olsun. Dış servise veri gitmez. Adresin yalnızca yolu gönderilir (sorgu dizesinde
 * şifre sıfırlama kodu gibi değerler olabilir); aynı hata bir kez, sayfa başına en fazla 5 hata bildirilir.
 */
type Kind = 'render' | 'window' | 'promise';

const MAX_PER_PAGE = 5;
const sent = new Set<string>();

export function reportError(error: unknown, kind: Kind, extra?: string) {
  try {
    const err = error instanceof Error ? error : new Error(typeof error === 'string' ? error : 'Bilinmeyen hata');
    const key = `${kind}:${err.message}`;
    if (sent.has(key) || sent.size >= MAX_PER_PAGE) return;
    sent.add(key);
    const stack = [err.stack, extra].filter(Boolean).join('\n').slice(0, 8000);
    void apiFetch('/api/istemci-hatasi', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ message: err.message.slice(0, 2000) || err.name, stack, url: window.location.pathname, kind }),
      keepalive: true,
    }).catch(() => {});
  } catch {
    // bildirim hiçbir zaman asıl hatanın önüne geçmesin
  }
}

/** Yakalanmamış hatalar ve reddedilen sözler (Promise). Tarayıcı eklentilerinden gelenler atlanır. */
export function installErrorReporting() {
  window.addEventListener('error', (e) => {
    if (e.filename && !e.filename.startsWith(window.location.origin)) return;
    if (/ResizeObserver loop/.test(e.message)) return; // tarayıcının zararsız uyarısı
    reportError(e.error ?? e.message, 'window');
  });
  window.addEventListener('unhandledrejection', (e) => {
    // Ağ hataları (çevrimdışı vb.) zaten kullanıcıya gösteriliyor; bildirilecek bir kod hatası değil
    if (e.reason instanceof TypeError && /fetch|network/i.test(e.reason.message)) return;
    reportError(e.reason, 'promise');
  });
}
