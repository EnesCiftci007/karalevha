import { useState } from 'react';
import { API_URL } from '../../services/api';

const SIZES = {
  sm: 'w-8 h-8 text-sm',
  md: 'w-10 h-10 text-base',
  lg: 'w-16 h-16 text-2xl',
} as const;

/**
 * Kullanıcının profil fotoğrafı; yoksa (ya da yüklenemezse) baş harfiyle sade avatar. Dış servise istek atmaz:
 * fotoğraf sitenin kendi deposundan (/uploads/avatars/...) gelir.
 */
export default function Avatar({ name, size = 'md', photo }: { name: string; size?: keyof typeof SIZES; photo?: string | null }) {
  const [failed, setFailed] = useState<string | null>(null);
  const showPhoto = !!photo && failed !== photo;
  return (
    <span
      className={`${SIZES[size]} shrink-0 rounded-full bg-levha-yuzey border border-levha-cizgi flex items-center justify-center font-display font-bold text-tebesir overflow-hidden`}
      aria-hidden="true"
    >
      {showPhoto ? (
        <img src={`${API_URL}${photo}`} alt="" loading="lazy" className="w-full h-full object-cover" onError={() => setFailed(photo)} />
      ) : (
        (name.trim().charAt(0) || '?').toLocaleUpperCase('tr')
      )}
    </span>
  );
}
