import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, Navigate, useNavigate, useParams } from 'react-router-dom';
import { ChevronLeft, Flag, MessageCircle, Search, Send, Trash2 } from 'lucide-react';
import { api } from '../services/api';
import { useLiveEvent } from '../services/liveHub';
import { useAuth } from '../context/AuthContext';
import { useReport } from '../components/ui/Report';
import Avatar from '../components/ui/Avatar';
import UserLink from '../components/ui/UserLink';
import { clock, fullDate, timeAgo } from '../utils/time';

interface DirectMessage {
  id: number;
  senderId: number;
  recipientId: number;
  content: string;
  createdAt: string;
  readAt: string | null;
}

interface Partner {
  id: number;
  username: string;
  avatarUrl?: string | null;
}

interface Conversation {
  partner: Partner;
  lastMessage: DirectMessage;
  unread: number;
}

/**
 * Özel mesajlar: solda konuşmalar, sağda seçili konuşma (/mesajlar/:kullanici). Mesajlar canlı gelir;
 * karşı taraf okuyunca "görüldü" yazar.
 */
export default function Mesajlar() {
  const { user } = useAuth();
  const { username } = useParams();
  const navigate = useNavigate();
  const [conversations, setConversations] = useState<Conversation[] | null>(null);

  const loadConversations = useCallback(() => {
    api<Conversation[]>('/api/mesajlar').then(setConversations).catch(() => setConversations([]));
  }, []);

  useEffect(() => {
    loadConversations();
  }, [loadConversations]);

  useLiveEvent('OzelMesaj', loadConversations, loadConversations);
  useLiveEvent('OzelMesajOkundu', loadConversations);
  useLiveEvent('OzelMesajSilindi', loadConversations);

  if (!user) return <Navigate to="/auth" state={{ from: '/mesajlar' }} replace />;

  return (
    <div className="h-full flex overflow-hidden">
      <aside className={`${username ? 'hidden md:flex' : 'flex'} w-full md:w-80 shrink-0 flex-col border-r border-levha-cizgi bg-levha-koyu`} aria-label="Konuşmalar">
        <div className="h-14 flex items-center px-4 border-b border-levha-cizgi shrink-0">
          <h1 className="text-base font-semibold text-tebesir">Mesajlar</h1>
        </div>
        <NewConversation onPick={(u) => navigate(`/mesajlar/${encodeURIComponent(u)}`)} me={user.username} />
        <nav className="flex-1 overflow-y-auto p-2">
          {conversations === null ? (
            <p className="px-3 py-4 text-sm text-tebesir-silik" role="status">Yükleniyor…</p>
          ) : conversations.length === 0 ? (
            <p className="px-3 py-6 text-sm text-tebesir-silik">Henüz mesajın yok. Yukarıdan birini bul ya da bir profildeki “Mesaj gönder” ile başla.</p>
          ) : (
            <ul className="space-y-0.5">
              {conversations.map((c) => {
                const active = c.partner.username.toLocaleLowerCase('tr') === username?.toLocaleLowerCase('tr');
                const mine = c.lastMessage.senderId === user.id;
                return (
                  <li key={c.partner.id}>
                    <Link
                      to={`/mesajlar/${encodeURIComponent(c.partner.username)}`}
                      aria-current={active ? 'page' : undefined}
                      className={`flex items-center gap-3 px-2 py-2 rounded-md transition-colors ${active ? 'bg-levha-yuzey' : 'hover:bg-levha-yuzey/60'}`}
                    >
                      <Avatar name={c.partner.username} size="sm" photo={c.partner.avatarUrl} />
                      <span className="min-w-0 flex-1">
                        <span className="flex items-baseline gap-2">
                          <span className={`truncate text-sm ${c.unread > 0 ? 'font-semibold text-tebesir' : 'text-tebesir'}`}>{c.partner.username}</span>
                          <time className="ml-auto shrink-0 text-xs text-tebesir-silik" dateTime={c.lastMessage.createdAt}>{timeAgo(c.lastMessage.createdAt)}</time>
                        </span>
                        <span className={`block truncate text-xs ${c.unread > 0 ? 'text-tebesir-soluk' : 'text-tebesir-silik'}`}>
                          {mine && 'Sen: '}{c.lastMessage.content}
                        </span>
                      </span>
                      {c.unread > 0 && (
                        <span className="min-w-5 h-5 px-1.5 rounded-full bg-isaret text-levha-koyu text-xs font-semibold leading-5 text-center" aria-label={`${c.unread} okunmamış`}>
                          {c.unread > 9 ? '9+' : c.unread}
                        </span>
                      )}
                    </Link>
                  </li>
                );
              })}
            </ul>
          )}
        </nav>
      </aside>

      <section className={`${username ? 'flex' : 'hidden md:flex'} flex-1 min-w-0 flex-col`}>
        {username ? (
          <Thread key={username.toLocaleLowerCase('tr')} username={username} meId={user.id} onChanged={loadConversations} />
        ) : (
          <div className="flex-1 flex flex-col items-center justify-center text-center px-6">
            <MessageCircle className="w-6 h-6 mb-3 text-tebesir-silik" strokeWidth={1.5} aria-hidden="true" />
            <p className="text-base font-medium text-tebesir">Bir konuşma seç</p>
            <p className="mt-1 text-sm text-tebesir-soluk">Mesajlar yalnızca sen ve karşındaki kişi tarafından görülür.</p>
          </div>
        )}
      </section>
    </div>
  );
}

/** Kişi arayıp yeni konuşma başlatma */
function NewConversation({ onPick, me }: { onPick: (username: string) => void; me: string }) {
  const [q, setQ] = useState('');
  const [results, setResults] = useState<string[]>([]);

  useEffect(() => {
    const term = q.trim();
    if (term.length < 2) return;
    const timer = window.setTimeout(() => {
      api<{ users: { username: string }[] }>(`/api/search?q=${encodeURIComponent(term)}`)
        .then((d) => setResults(d.users.map((u) => u.username).filter((u) => u !== me)))
        .catch(() => setResults([]));
    }, 250);
    return () => window.clearTimeout(timer);
  }, [q, me]);

  const shown = q.trim().length >= 2 ? results : [];

  return (
    <div className="p-2 border-b border-levha-cizgi">
      <div className="relative">
        <Search className="absolute left-3 top-1/2 -translate-y-1/2 w-4 h-4 text-tebesir-silik" aria-hidden="true" />
        <input
          aria-label="Mesaj yazmak için kişi ara"
          value={q}
          onChange={(e) => setQ(e.target.value)}
          placeholder="Kişi ara"
          className="girdi pl-9 h-9"
        />
      </div>
      {shown.length > 0 && (
        <ul className="mt-1 space-y-0.5">
          {shown.map((u) => (
            <li key={u}>
              <button
                type="button"
                onClick={() => {
                  setQ('');
                  onPick(u);
                }}
                className="w-full flex items-center gap-2 px-2 py-1.5 rounded-md text-left text-sm text-tebesir hover:bg-levha-yuzey"
              >
                <Avatar name={u} size="sm" />{u}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function Thread({ username, meId, onChanged }: { username: string; meId: number; onChanged: () => void }) {
  const report = useReport();
  const [partner, setPartner] = useState<Partner | null>(null);
  const [items, setItems] = useState<DirectMessage[]>([]);
  const [hasOlder, setHasOlder] = useState(false);
  const [error, setError] = useState('');
  const [text, setText] = useState('');
  const [sending, setSending] = useState(false);
  const [sendError, setSendError] = useState('');
  const boxRef = useRef<HTMLDivElement>(null);
  const stickToBottom = useRef(true);

  const load = useCallback(async () => {
    try {
      const d = await api<{ partner: Partner; hasOlder: boolean; items: DirectMessage[] }>(`/api/mesajlar/${encodeURIComponent(username)}`);
      setPartner(d.partner);
      setItems(d.items);
      setHasOlder(d.hasOlder);
      setError('');
      stickToBottom.current = true;
      onChanged(); // okunmamış sayıları
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Konuşma yüklenemedi.');
    }
  }, [username, onChanged]);

  useEffect(() => {
    void load();
  }, [load]);

  const loadOlder = async () => {
    if (!items.length) return;
    const box = boxRef.current;
    const before = box ? box.scrollHeight - box.scrollTop : 0;
    const d = await api<{ hasOlder: boolean; items: DirectMessage[] }>(`/api/mesajlar/${encodeURIComponent(username)}?before=${items[0].id}`);
    stickToBottom.current = false;
    setItems((prev) => [...d.items.filter((m) => !prev.some((p) => p.id === m.id)), ...prev]);
    setHasOlder(d.hasOlder);
    requestAnimationFrame(() => {
      if (box) box.scrollTop = box.scrollHeight - before;
    });
  };

  // Yeni mesaj gelince en alta in
  useEffect(() => {
    if (stickToBottom.current && boxRef.current) boxRef.current.scrollTop = boxRef.current.scrollHeight;
  }, [items]);

  useLiveEvent<{ message: DirectMessage; from: Partner }>('OzelMesaj', (e) => {
    if (!partner) return;
    const m = e.message;
    const inThread = (m.senderId === partner.id && m.recipientId === meId) || (m.senderId === meId && m.recipientId === partner.id);
    if (!inThread) return;
    stickToBottom.current = true;
    setItems((prev) => (prev.some((p) => p.id === m.id) ? prev : [...prev, m]));
    // Karşıdan geldiyse ve bu konuşma açıksa okundu say
    if (m.senderId === partner.id) void load();
  }, () => void load());
  useLiveEvent<{ by: number; at: string }>('OzelMesajOkundu', (e) => {
    if (partner && e.by === partner.id) setItems((prev) => prev.map((m) => (m.senderId === meId && !m.readAt ? { ...m, readAt: e.at } : m)));
  });
  useLiveEvent<{ id: number }>('OzelMesajSilindi', (e) => setItems((prev) => prev.filter((m) => m.id !== e.id)));

  const send = async (e: React.FormEvent) => {
    e.preventDefault();
    const content = text.trim();
    if (!content || sending) return;
    setSending(true);
    setSendError('');
    try {
      const m = await api<DirectMessage>(`/api/mesajlar/${encodeURIComponent(username)}`, { method: 'POST', body: JSON.stringify({ content }) });
      stickToBottom.current = true;
      setItems((prev) => (prev.some((p) => p.id === m.id) ? prev : [...prev, m]));
      setText('');
      onChanged();
    } catch (err) {
      setSendError(err instanceof Error ? err.message : 'Gönderilemedi.');
    } finally {
      setSending(false);
    }
  };

  const remove = async (m: DirectMessage) => {
    setItems((prev) => prev.filter((x) => x.id !== m.id));
    await api(`/api/mesajlar/mesaj/${m.id}`, { method: 'DELETE' }).catch(() => void load());
    onChanged();
  };

  const lastMineRead = [...items].reverse().find((m) => m.senderId === meId);

  return (
    <>
      <header className="h-14 flex items-center gap-2 px-3 sm:px-4 border-b border-levha-cizgi shrink-0">
        <Link to="/mesajlar" className="md:hidden p-1.5 rounded-md text-tebesir-silik hover:text-tebesir" aria-label="Konuşmalara dön">
          <ChevronLeft className="w-4 h-4" />
        </Link>
        {partner && (
          <>
            <Avatar name={partner.username} size="sm" photo={partner.avatarUrl} />
            <h2 className="text-base font-semibold text-tebesir truncate"><UserLink username={partner.username} /></h2>
          </>
        )}
      </header>

      <div ref={boxRef} className="flex-1 overflow-y-auto px-3 sm:px-4 py-4">
        {error && <p className="text-sm text-hata" role="alert">{error}</p>}
        {hasOlder && (
          <div className="mb-3 flex justify-center">
            <button type="button" className="btn-ikincil" onClick={() => void loadOlder()}>Daha eski mesajlar</button>
          </div>
        )}
        {!error && partner && items.length === 0 && (
          <p className="h-full flex items-center justify-center text-sm text-tebesir-silik">{partner.username} ile ilk mesajı sen yaz.</p>
        )}
        <ol className="space-y-1.5">
          {items.map((m) => {
            const mine = m.senderId === meId;
            return (
              <li key={m.id} className={`group flex items-end gap-1.5 ${mine ? 'justify-end' : 'justify-start'}`}>
                {mine && (
                  <button type="button" onClick={() => void remove(m)} className="p-1 text-tebesir-silik hover:text-hata opacity-100 sm:opacity-0 sm:group-hover:opacity-100 focus:opacity-100" aria-label="Mesajımı sil">
                    <Trash2 className="w-3.5 h-3.5" />
                  </button>
                )}
                <div className={`max-w-[75%] rounded-lg px-3 py-2 ${mine ? 'bg-isaret/15 border border-isaret/30' : 'bg-levha-yuzey border border-levha-cizgi'}`}>
                  <p className="text-sm text-tebesir whitespace-pre-wrap break-words">{m.content}</p>
                  <time className="block mt-0.5 text-right text-xs text-tebesir-silik" dateTime={m.createdAt} title={fullDate(m.createdAt)}>
                    {clock(m.createdAt)}
                    {mine && m.id === lastMineRead?.id && m.readAt && ' · görüldü'}
                  </time>
                </div>
                {!mine && partner && (
                  <button type="button" onClick={() => report('dm', m.id, `${partner.username} adlı kişinin özel mesajı`)} className="p-1 text-tebesir-silik hover:text-hata opacity-100 sm:opacity-0 sm:group-hover:opacity-100 focus:opacity-100" aria-label="Mesajı bildir">
                    <Flag className="w-3.5 h-3.5" />
                  </button>
                )}
              </li>
            );
          })}
        </ol>
      </div>

      <form onSubmit={send} className="px-3 sm:px-4 pb-3 sm:pb-4 shrink-0">
        {sendError && <p className="mb-2 text-sm text-hata" role="alert">{sendError}</p>}
        <div className="flex items-end gap-2 rounded-lg border border-levha-cizgi bg-levha-koyu focus-within:border-tebesir-silik p-1.5">
          <label htmlFor="dm-yaz" className="sr-only">Mesaj</label>
          <textarea
            id="dm-yaz"
            value={text}
            onChange={(e) => setText(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && !e.shiftKey) {
                e.preventDefault();
                void send(e);
              }
            }}
            rows={1}
            maxLength={2000}
            placeholder={partner ? `${partner.username} kişisine yaz` : 'Mesaj yaz'}
            className="flex-1 min-w-0 resize-none bg-transparent px-2 py-1.5 text-base text-tebesir placeholder:text-tebesir-silik focus:outline-none max-h-40"
          />
          <button type="submit" disabled={sending || !text.trim() || !partner} className="btn-ana h-9 px-3" aria-label="Gönder">
            <Send className="w-4 h-4" />
          </button>
        </div>
      </form>
    </>
  );
}
