import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Crown, X } from 'lucide-react';
import { api } from '../../services/api';
import Avatar from '../ui/Avatar';

interface Member {
  id: number;
  username: string;
  isOwner: boolean;
  /** Misafire null (çevrimiçi bilgisi yalnızca giriş yapanlara) */
  online: boolean | null;
  joinedAt: string;
}

const REFRESH_MS = 60_000;

/**
 * Oba ekranının sağındaki üye listesi: çevrimiçi olanlar üstte, çevrimdışılar soluk. Gizli kanaldayken
 * yalnızca o kanalı görebilenler listelenir. Dakikada bir yenilenir.
 */
export default function MembersPanel({ obaId, onlyIds, onClose }: { obaId: number; onlyIds?: number[] | null; onClose: () => void }) {
  const [members, setMembers] = useState<Member[] | null>(null);
  const [error, setError] = useState('');

  const load = useCallback(() => {
    api<Member[]>(`/api/obachannels/${obaId}/uyeler`)
      .then((list) => {
        setMembers(list);
        setError('');
      })
      .catch((err) => setError(err instanceof Error ? err.message : 'Üyeler yüklenemedi.'));
  }, [obaId]);

  useEffect(() => {
    load();
    const timer = window.setInterval(load, REFRESH_MS);
    document.addEventListener('visibilitychange', load);
    return () => {
      window.clearInterval(timer);
      document.removeEventListener('visibilitychange', load);
    };
  }, [load]);

  const shown = (members ?? []).filter((m) => !onlyIds || onlyIds.includes(m.id));
  const knowsPresence = shown.some((m) => m.online !== null);
  const groups = knowsPresence
    ? [
        { title: 'Çevrimiçi', list: shown.filter((m) => m.online) },
        { title: 'Çevrimdışı', list: shown.filter((m) => !m.online) },
      ]
    : [{ title: 'Üyeler', list: shown }];

  return (
    <aside
      aria-label="Üyeler"
      className="absolute inset-y-0 right-0 z-20 w-64 shrink-0 flex flex-col bg-levha-yuzey xl:bg-levha-koyu/60 border-l border-levha-cizgi xl:static"
    >
      <div className="h-14 flex items-center justify-between px-4 border-b border-levha-cizgi shrink-0">
        <h3 className="text-sm font-semibold text-tebesir">
          {onlyIds ? 'Bu kanaldakiler' : 'Üyeler'} {members && <span className="veri">{shown.length}</span>}
        </h3>
        <button type="button" onClick={onClose} className="p-1.5 rounded-md text-tebesir-silik hover:text-tebesir" aria-label="Üye listesini kapat">
          <X className="w-4 h-4" />
        </button>
      </div>
      <div className="flex-1 overflow-y-auto p-2 space-y-4">
        {error && <p className="px-2 text-sm text-hata" role="alert">{error}</p>}
        {members === null && !error && <p className="px-2 py-6 text-center text-sm text-tebesir-silik" role="status">Yükleniyor…</p>}
        {groups.map(
          (g) =>
            g.list.length > 0 && (
              <section key={g.title}>
                <h4 className="px-2 mb-1 text-xs font-semibold text-tebesir-silik">
                  {g.title} — {g.list.length}
                </h4>
                <ul>
                  {g.list.map((m) => (
                    <li key={m.id}>
                      <Link
                        to={`/u/${m.username}`}
                        className={`flex items-center gap-2.5 px-2 py-1.5 rounded-md hover:bg-levha-yuzey transition-colors ${knowsPresence && !m.online ? 'opacity-50 hover:opacity-100' : ''}`}
                      >
                        <span className="relative">
                          <Avatar name={m.username} size="sm" />
                          {m.online !== null && (
                            <span
                              className={`absolute -bottom-0.5 -right-0.5 w-3 h-3 rounded-full border-2 border-levha-yuzey ${m.online ? 'bg-basari' : 'bg-tebesir-silik'}`}
                              aria-label={m.online ? 'çevrimiçi' : 'çevrimdışı'}
                            />
                          )}
                        </span>
                        <span className="min-w-0 flex-1 truncate text-sm text-tebesir">{m.username}</span>
                        {m.isOwner && <Crown className="w-3.5 h-3.5 shrink-0 text-isaret" aria-label="Kurucu" />}
                      </Link>
                    </li>
                  ))}
                </ul>
              </section>
            ),
        )}
      </div>
    </aside>
  );
}
