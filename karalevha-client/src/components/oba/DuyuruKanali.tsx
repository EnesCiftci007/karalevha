import { useCallback, useEffect, useState } from 'react';
import type * as signalR from '@microsoft/signalr';
import { Megaphone, Pencil, Pin, Plus, Trash2 } from 'lucide-react';
import { api } from '../../services/api';
import { fullDate, timeAgo } from '../../utils/time';
import Modal from '../ui/Modal';
import Field from '../ui/Field';
import ConfirmDialog from '../ui/ConfirmDialog';
import ItemMenu from '../ui/ItemMenu';
import UserLink from '../ui/UserLink';
import { useChannelUpdates } from './useChannelUpdates';

interface Announcement {
  id: number;
  title: string;
  content: string;
  isPinned: boolean;
  createdAt: string;
  updatedAt: string | null;
  author: { id: number; username: string } | null;
}

/** Duyuru kanalı: yönetenler yazar ve sabitler, herkes okur */
export default function DuyuruKanali({ channelId, connection }: { channelId: number; connection: signalR.HubConnection | null }) {
  const [items, setItems] = useState<Announcement[] | null>(null);
  const [canManage, setCanManage] = useState(false);
  const [error, setError] = useState('');
  const [editing, setEditing] = useState<Announcement | 'yeni' | null>(null);
  const [toDelete, setToDelete] = useState<Announcement | null>(null);

  const load = useCallback(async () => {
    try {
      const d = await api<{ canManage: boolean; items: Announcement[] }>(`/api/obapano/${channelId}/duyurular`);
      setItems(d.items);
      setCanManage(d.canManage);
      setError('');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Duyurular yüklenemedi.');
    }
  }, [channelId]);

  useEffect(() => {
    void load();
  }, [load]);
  useChannelUpdates(connection, channelId, load);

  return (
    <div className="flex-1 overflow-y-auto px-3 sm:px-6 py-5">
      <div className="max-w-3xl mx-auto">
        {canManage && (
          <div className="flex justify-end mb-4">
            <button type="button" className="btn-ana" onClick={() => setEditing('yeni')}>
              <Plus className="w-4 h-4" aria-hidden="true" />Duyuru yaz
            </button>
          </div>
        )}
        {error && <p className="mb-3 text-sm text-hata" role="alert">{error}</p>}
        {items === null ? (
          !error && <p className="text-sm text-tebesir-silik" role="status">Yükleniyor…</p>
        ) : items.length === 0 ? (
          <div className="py-16 text-center">
            <Megaphone className="w-6 h-6 mx-auto mb-3 text-tebesir-silik" strokeWidth={1.5} aria-hidden="true" />
            <p className="text-base font-medium text-tebesir">Henüz duyuru yok</p>
            <p className="mt-1 text-sm text-tebesir-soluk">{canManage ? 'Toplantı, teslim tarihi ya da kuralları buradan duyur.' : 'Duyurular yayınlanınca burada görünecek.'}</p>
          </div>
        ) : (
          <ol className="space-y-3">
            {items.map((a) => (
              <li key={a.id} className={`kart p-4 ${a.isPinned ? 'border-isaret/60' : ''}`}>
                <div className="flex items-start gap-2">
                  <div className="min-w-0 flex-1">
                    <h3 className="font-semibold text-tebesir break-words">
                      {a.isPinned && <Pin className="inline w-4 h-4 mr-1.5 -mt-0.5 text-isaret" aria-label="Sabitlenmiş" />}
                      {a.title}
                    </h3>
                    <p className="mt-0.5 text-xs text-tebesir-silik">
                      {a.author ? <UserLink username={a.author.username} /> : 'Silinmiş hesap'} ·{' '}
                      <time dateTime={a.createdAt} title={fullDate(a.createdAt)}>{timeAgo(a.createdAt)}</time>
                      {a.updatedAt && ' · düzenlendi'}
                    </p>
                  </div>
                  {canManage && (
                    <ItemMenu
                      label={`${a.title} seçenekleri`}
                      actions={[
                        { label: 'Düzenle', icon: Pencil, onSelect: () => setEditing(a) },
                        { label: 'Sil', icon: Trash2, danger: true, onSelect: () => setToDelete(a) },
                      ]}
                    />
                  )}
                </div>
                <p className="mt-3 text-sm text-tebesir-soluk whitespace-pre-wrap break-words">{a.content}</p>
              </li>
            ))}
          </ol>
        )}
      </div>

      {editing && (
        <AnnouncementForm
          channelId={channelId}
          item={editing === 'yeni' ? null : editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            void load();
          }}
        />
      )}
      {toDelete && (
        <ConfirmDialog
          title="Duyuruyu sil"
          confirmLabel="Sil"
          onClose={() => setToDelete(null)}
          onConfirm={async () => {
            await api(`/api/obapano/duyuru/${toDelete.id}`, { method: 'DELETE' });
            setToDelete(null);
            await load();
          }}
        >
          “{toDelete.title}” duyurusu silinecek.
        </ConfirmDialog>
      )}
    </div>
  );
}

function AnnouncementForm({ channelId, item, onClose, onSaved }: { channelId: number; item: Announcement | null; onClose: () => void; onSaved: () => void }) {
  const [title, setTitle] = useState(item?.title ?? '');
  const [content, setContent] = useState(item?.content ?? '');
  const [isPinned, setIsPinned] = useState(item?.isPinned ?? false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError('');
    try {
      const body = JSON.stringify({ title, content, isPinned });
      if (item) await api(`/api/obapano/duyuru/${item.id}`, { method: 'PUT', body });
      else await api(`/api/obapano/${channelId}/duyurular`, { method: 'POST', body });
      onSaved();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Kaydedilemedi.');
      setBusy(false);
    }
  };

  return (
    <Modal title={item ? 'Duyuruyu düzenle' : 'Duyuru yaz'} onClose={() => !busy && onClose()}>
      <form onSubmit={submit} className="p-5 space-y-4">
        <Field id="duyuru-baslik" label="Başlık">
          <input id="duyuru-baslik" autoFocus required maxLength={150} value={title} onChange={(e) => setTitle(e.target.value)} className="girdi" />
        </Field>
        <Field id="duyuru-metin" label="Duyuru">
          <textarea id="duyuru-metin" required rows={6} maxLength={5000} value={content} onChange={(e) => setContent(e.target.value)} className="girdi resize-y" />
        </Field>
        <label className="flex items-center gap-2 text-sm text-tebesir-soluk">
          <input type="checkbox" checked={isPinned} onChange={(e) => setIsPinned(e.target.checked)} />
          En üstte sabitle
        </label>
        {!item && <p className="text-xs text-tebesir-silik">Kanalı görebilen herkese bildirim gider.</p>}
        {error && <p className="text-sm text-hata" role="alert">{error}</p>}
        <div className="flex justify-end gap-3">
          <button type="button" onClick={onClose} disabled={busy} className="btn-ikincil">Vazgeç</button>
          <button type="submit" disabled={busy || !title.trim() || !content.trim()} className="btn-ana">{busy ? 'Kaydediliyor…' : item ? 'Kaydet' : 'Yayınla'}</button>
        </div>
      </form>
    </Modal>
  );
}
