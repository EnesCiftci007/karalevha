import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../../services/api';
import Avatar from './Avatar';
import Badge from './Badge';

interface Summary {
  id: number;
  username: string;
  avatarUrl: string | null;
  badge: string | null;
  bio: string | null;
  joinedAt: string;
  postCount: number;
  projectCount: number;
  likesReceived: number;
  followerCount: number;
}

// Aynı kişinin kartı sayfada tekrar tekrar istenmesin (sekme boyunca)
const cache = new Map<string, Promise<Summary | null>>();
const load = (username: string) => {
  const key = username.toLocaleLowerCase('tr');
  if (!cache.has(key)) cache.set(key, api<Summary>(`/api/users/${encodeURIComponent(username)}/ozet`).catch(() => null));
  return cache.get(key)!;
};

/**
 * Kullanıcı adını profil sayfasına bağlar. Fareyle üzerinde durunca (ya da klavyeyle odaklanınca) küçük bir
 * profil kartı açılır: fotoğraf, rozet, tanıtım ve birkaç sayı. Dokunmatik ekranda bağlantı doğrudan açılır.
 */
export default function UserLink({ username, className = '' }: { username: string; className?: string }) {
  const [open, setOpen] = useState(false);
  const [summary, setSummary] = useState<Summary | null>(null);
  const timer = useRef<number | undefined>(undefined);

  useEffect(() => () => window.clearTimeout(timer.current), []);

  if (!username || username === 'Bilinmeyen') return <span className={className}>{username || 'Bilinmeyen'}</span>;

  const show = () => {
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => {
      setOpen(true);
      void load(username).then((s) => setSummary(s));
    }, 450);
  };
  const hide = () => {
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => setOpen(false), 150);
  };

  return (
    <span className="relative inline-block min-w-0" onMouseEnter={show} onMouseLeave={hide} onFocus={show} onBlur={hide}>
      <Link to={`/u/${encodeURIComponent(username)}`} className={`hover:underline underline-offset-4 ${className}`}>
        {username}
      </Link>
      {open && summary && (
        <span
          role="tooltip"
          className="absolute left-0 top-full z-50 mt-1.5 block w-64 rounded-lg border border-levha-cizgi bg-levha-yuzey p-3 shadow-2xl text-left font-normal"
          onMouseEnter={show}
          onMouseLeave={hide}
        >
          <span className="flex items-center gap-3">
            <Avatar name={summary.username} photo={summary.avatarUrl} />
            <span className="min-w-0">
              <span className="block truncate text-sm font-semibold text-tebesir">{summary.username}</span>
              {summary.badge && <Badge>{summary.badge}</Badge>}
            </span>
          </span>
          {summary.bio && <span className="mt-2 block text-xs text-tebesir-soluk line-clamp-3 whitespace-pre-wrap break-words">{summary.bio}</span>}
          <span className="mt-2 flex flex-wrap gap-x-3 gap-y-1 text-xs text-tebesir-silik">
            <span><span className="veri text-tebesir">{summary.postCount}</span> gönderi</span>
            <span><span className="veri text-tebesir">{summary.projectCount}</span> proje</span>
            <span><span className="veri text-tebesir">{summary.likesReceived}</span> beğeni</span>
            <span><span className="veri text-tebesir">{summary.followerCount}</span> takipçi</span>
          </span>
        </span>
      )}
    </span>
  );
}
