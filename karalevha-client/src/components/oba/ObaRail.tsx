import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Plus } from 'lucide-react';
import { api } from '../../services/api';
import { useAuth } from '../../context/AuthContext';
import type { Oba } from '../../types';
import { lastChannelOf } from '../../utils/lastOba';

/** Obanın adından iki harf: "Robot Kolu Ekibi" → "RK" */
function initialsOf(name: string) {
  const words = name.trim().split(/\s+/).filter(Boolean);
  const letters = words.length > 1 ? words[0][0] + words[1][0] : (words[0] ?? '?').slice(0, 2);
  return letters.toLocaleUpperCase('tr');
}

/** Koyu renkli obada yazı açık, açık renklide koyu olsun */
function isLight(hex: string) {
  const m = /^#?([0-9a-f]{6})$/i.exec(hex);
  if (!m) return true;
  const n = parseInt(m[1], 16);
  const [r, g, b] = [(n >> 16) & 255, (n >> 8) & 255, n & 255];
  return 0.299 * r + 0.587 * g + 0.114 * b > 140;
}

/**
 * Oba ekranının en solundaki ince şerit: kişinin üyesi olduğu obalar. Tıklayınca o obanın en son açık
 * kanalına geçer. Alttaki artı, obaları bulup katılmak için oba listesine götürür.
 */
export default function ObaRail({ activeId }: { activeId: number }) {
  const { user } = useAuth();
  const [obalar, setObalar] = useState<Oba[] | null>(null);

  // Oba değişince yeniden yüklenir: yeni katılınan oba şeritte görünsün
  useEffect(() => {
    if (!user) return;
    let cancelled = false;
    api<Oba[]>('/api/obalar')
      .then((list) => !cancelled && setObalar(list.filter((o) => o.isMember)))
      .catch(() => !cancelled && setObalar([]));
    return () => {
      cancelled = true;
    };
  }, [user, activeId]);

  const mine = user ? (obalar ?? []) : [];

  return (
    <nav aria-label="Obalarım" className="hidden md:flex w-[4.5rem] shrink-0 flex-col items-center gap-2 py-3 bg-levha border-r border-levha-cizgi overflow-y-auto">
      <ul className="flex flex-col items-center gap-2">
        {mine.map((o) => {
          const active = o.id === activeId;
          const channel = lastChannelOf(user?.id, o.id);
          return (
            <li key={o.id} className="relative">
              <span
                className={`absolute -left-3 top-1/2 -translate-y-1/2 w-1 rounded-r bg-tebesir transition-all ${active ? 'h-8' : 'h-0'}`}
                aria-hidden="true"
              />
              <Link
                to={`/e-oba/${o.id}${channel ? `?kanal=${channel}` : ''}`}
                title={o.name}
                aria-label={o.name}
                aria-current={active ? 'page' : undefined}
                className={`grid place-items-center w-11 h-11 font-display font-bold text-sm transition-all ${isLight(o.color) ? 'text-levha-koyu' : 'text-white'} ${
                  active ? 'rounded-xl' : 'rounded-[1.4rem] hover:rounded-xl opacity-80 hover:opacity-100'
                }`}
                style={{ backgroundColor: o.color }}
              >
                {initialsOf(o.name)}
              </Link>
            </li>
          );
        })}
      </ul>
      {mine.length > 0 && <span className="w-8 h-px bg-levha-cizgi" aria-hidden="true" />}
      <Link
        to="/e-oba"
        title="Oba bul ya da katıl"
        aria-label="Oba bul ya da katıl"
        className="grid place-items-center w-11 h-11 rounded-[1.4rem] hover:rounded-xl border border-dashed border-levha-cizgi text-tebesir-soluk hover:text-isaret hover:border-isaret transition-all"
      >
        <Plus className="w-5 h-5" aria-hidden="true" />
      </Link>
    </nav>
  );
}
