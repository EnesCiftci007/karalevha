import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Bookmark, BookmarkCheck, Check, Quote, X } from 'lucide-react';
import { api, API_URL } from '../../services/api';
import { Post, PostPoll } from '../../types';
import { timeAgo } from '../../utils/time';
import Avatar from '../ui/Avatar';
import Modal from '../ui/Modal';

/** Gönderideki resimler: 1 tane büyük, 2-4 tane ızgara; tıklayınca büyük görünür */
export function PostImages({ images, alt }: { images: string[]; alt: string }) {
  const [open, setOpen] = useState<string | null>(null);
  if (images.length === 0) return null;
  const grid = images.length === 1 ? 'grid-cols-1' : 'grid-cols-2';
  return (
    <>
      <div className={`mt-2 grid ${grid} gap-1.5 overflow-hidden rounded-lg border border-levha-cizgi`}>
        {images.map((src, i) => (
          <button
            key={src}
            type="button"
            onClick={() => setOpen(src)}
            className={`block bg-levha-koyu ${images.length === 3 && i === 0 ? 'row-span-2' : ''}`}
            aria-label={`${i + 1}. resmi büyüt`}
          >
            <img
              src={`${API_URL}${src}`}
              alt=""
              loading="lazy"
              className={`w-full ${images.length === 1 ? 'max-h-[28rem] object-contain' : 'h-full max-h-64 aspect-square object-cover'}`}
            />
          </button>
        ))}
      </div>
      {open && (
        <Modal title={alt} onClose={() => setOpen(null)} wide>
          <img src={`${API_URL}${open}`} alt="" className="w-full max-h-[75vh] object-contain bg-levha-koyu" />
        </Modal>
      )}
    </>
  );
}

/** Alıntılanan gönderinin küçük kartı (alıntı yoksa ya da asıl gönderi silindiyse hiçbir şey) */
export function QuotedPost({ quoted }: { quoted: NonNullable<Post['quoted']> | null | undefined }) {
  if (!quoted) return null;
  return (
    <Link to={`/akis#gonderi-${quoted.id}`} className="mt-2 block rounded-lg border border-levha-cizgi px-3 py-2 hover:border-tebesir-silik transition-colors">
      <span className="flex items-center gap-2 text-sm">
        <Avatar name={quoted.user.username} size="sm" photo={quoted.user.avatarUrl} />
        <span className="font-medium text-tebesir">{quoted.user.username}</span>
        <span className="text-tebesir-silik">· {timeAgo(quoted.createdAt)}</span>
      </span>
      {quoted.content && <span className="mt-1 block text-sm text-tebesir-soluk whitespace-pre-wrap break-words line-clamp-4">{quoted.content}</span>}
      {quoted.images.length > 0 && <span className="mt-1 block text-xs text-tebesir-silik">{quoted.images.length} resim</span>}
    </Link>
  );
}

/** Anket: oy verilmediyse seçenek düğmeleri, verildiyse yüzdeler; oy değiştirilebilir, geri alınabilir */
export function PollView({ postId, poll, signedIn, onChange }: { postId: number; poll: PostPoll; signedIn: boolean; onChange: (post: Post) => void }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const total = poll.votes.reduce((sum, v) => sum + v.count, 0);
  const countOf = (i: number) => poll.votes.find((v) => v.option === i)?.count ?? 0;
  const voted = poll.mine !== null;
  const showResults = voted || !signedIn;

  const vote = async (option: number | null) => {
    setBusy(true);
    setError('');
    try {
      const updated = option === null
        ? await api<Post>(`/api/posts/${postId}/oy`, { method: 'DELETE' })
        : await api<Post>(`/api/posts/${postId}/oy`, { method: 'POST', body: JSON.stringify({ option }) });
      onChange(updated);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Oy verilemedi.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="mt-2 space-y-1.5" role="group" aria-label="Anket">
      {poll.options.map((text, i) => {
        const pct = total > 0 ? Math.round((countOf(i) / total) * 100) : 0;
        const mine = poll.mine === i;
        return showResults ? (
          <button
            key={i}
            type="button"
            disabled={!signedIn || busy || mine}
            onClick={() => void vote(i)}
            className="relative w-full h-9 rounded border border-levha-cizgi overflow-hidden text-left disabled:cursor-default"
            aria-label={`${text}: yüzde ${pct}${mine ? ', senin oyun' : ''}`}
          >
            <span className={`absolute inset-y-0 left-0 ${mine ? 'bg-isaret/25' : 'bg-levha-yuzey'}`} style={{ width: `${pct}%` }} aria-hidden="true" />
            <span className="relative flex items-center justify-between px-3 text-sm">
              <span className="flex items-center gap-1.5 text-tebesir">{mine && <Check className="w-3.5 h-3.5 text-isaret" aria-hidden="true" />}{text}</span>
              <span className="veri">%{pct}</span>
            </span>
          </button>
        ) : (
          <button key={i} type="button" disabled={busy} onClick={() => void vote(i)} className="w-full h-9 px-3 rounded border border-isaret/60 text-sm text-isaret text-left hover:bg-isaret/10 transition-colors">
            {text}
          </button>
        );
      })}
      <p className="text-xs text-tebesir-silik">
        {total} oy
        {voted && <> · <button type="button" className="underline underline-offset-2 hover:text-tebesir" disabled={busy} onClick={() => void vote(null)}>oyumu geri al</button></>}
        {!signedIn && ' · oy vermek için giriş yap'}
      </p>
      {error && <p className="text-xs text-hata" role="alert">{error}</p>}
    </div>
  );
}

/** Kaydet (yer imi): yalnızca kişinin kendisi görür */
export function BookmarkButton({ post, onChange }: { post: Post; onChange: (bookmarked: boolean) => void }) {
  const [busy, setBusy] = useState(false);
  const on = !!post.isBookmarked;
  const toggle = async () => {
    setBusy(true);
    onChange(!on);
    try {
      await api(`/api/posts/${post.id}/kaydet`, { method: on ? 'DELETE' : 'POST' });
    } catch {
      onChange(on);
    } finally {
      setBusy(false);
    }
  };
  const Icon = on ? BookmarkCheck : Bookmark;
  return (
    <button type="button" onClick={() => void toggle()} disabled={busy} aria-pressed={on} title={on ? 'Kaydedildi' : 'Kaydet'}
      className={`btn-sade h-8 px-2 ${on ? 'text-isaret' : ''}`}>
      <Icon className="w-4 h-4" aria-hidden="true" />
      <span className="sr-only">{on ? 'Kaydedildi, kaldır' : 'Kaydet'}</span>
    </button>
  );
}

export function QuoteButton({ count, onClick }: { count?: number; onClick: () => void }) {
  return (
    <button type="button" onClick={onClick} className="btn-sade h-8 px-2" title="Alıntıla">
      <Quote className="w-4 h-4" aria-hidden="true" />
      <span className="sr-only">Alıntıla</span>
      {!!count && <span className="veri">{count}</span>}
    </button>
  );
}

/** Yazma alanında alıntılanacak gönderinin önizlemesi */
export function QuotingPreview({ post, onCancel }: { post: Post; onCancel: () => void }) {
  return (
    <div className="mt-2 flex items-start gap-2 rounded-lg border border-levha-cizgi px-3 py-2">
      <div className="min-w-0 flex-1 text-sm">
        <span className="font-medium text-tebesir">{post.user.username}</span>
        <span className="block text-tebesir-soluk truncate">{post.content || `${post.images?.length ?? 0} resim`}</span>
      </div>
      <button type="button" onClick={onCancel} className="p-1 text-tebesir-silik hover:text-tebesir" aria-label="Alıntıyı kaldır">
        <X className="w-4 h-4" />
      </button>
    </div>
  );
}
