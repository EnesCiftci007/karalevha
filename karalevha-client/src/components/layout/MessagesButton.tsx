import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { MessageCircle } from 'lucide-react';
import { api } from '../../services/api';
import { useLiveEvent } from '../../services/liveHub';
import { useAuth } from '../../context/AuthContext';

/** Üst menüdeki özel mesaj simgesi: okunmamış mesaj sayısı canlı güncellenir */
export default function MessagesButton() {
  const { user } = useAuth();
  const [unread, setUnread] = useState(0);

  const refresh = useCallback(() => {
    api<{ count: number }>('/api/mesajlar/okunmamis').then((d) => setUnread(d.count)).catch(() => {});
  }, []);

  useEffect(() => {
    refresh();
    document.addEventListener('visibilitychange', refresh);
    return () => document.removeEventListener('visibilitychange', refresh);
  }, [refresh]);

  useLiveEvent<{ from: { id: number } }>('OzelMesaj', (e) => {
    if (e.from.id !== user?.id) refresh();
  }, refresh);
  useLiveEvent('OzelMesajOkundu', refresh);
  useLiveEvent('OzelMesajSilindi', refresh);

  return (
    <Link
      to="/mesajlar"
      aria-label={unread > 0 ? `Mesajlar, ${unread} okunmamış` : 'Mesajlar'}
      title="Mesajlar"
      className="relative p-2 rounded-md text-tebesir-silik hover:text-tebesir hover:bg-levha-yuzey transition-colors"
    >
      <MessageCircle className="w-[18px] h-[18px]" />
      {unread > 0 && (
        <span className="absolute top-1 right-1 min-w-4 h-4 px-1 rounded-full bg-isaret text-levha-koyu text-xs font-semibold leading-4 text-center" aria-hidden="true">
          {unread > 9 ? '9+' : unread}
        </span>
      )}
    </Link>
  );
}
