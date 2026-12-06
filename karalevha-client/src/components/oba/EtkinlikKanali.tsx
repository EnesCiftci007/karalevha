import { useCallback, useEffect, useState } from 'react';
import type * as signalR from '@microsoft/signalr';
import { CalendarDays, Pencil, Plus, Trash2 } from 'lucide-react';
import { api } from '../../services/api';
import { useAuth } from '../../context/AuthContext';
import { ClubEvent } from '../../types';
import { AttendButton, DateBlock, EventFormModal, EventMeta } from '../etkinlik/EventParts';
import ConfirmDialog from '../ui/ConfirmDialog';
import ItemMenu from '../ui/ItemMenu';
import Tabs from '../ui/Tabs';
import UserLink from '../ui/UserLink';
import { useChannelUpdates } from './useChannelUpdates';

type View = 'yaklasan' | 'gecmis';

/** Etkinlikleri ay başlıklarıyla gruplar: "Kasım 2026" */
function groupByMonth(events: ClubEvent[]) {
  const groups: { month: string; items: ClubEvent[] }[] = [];
  for (const e of events) {
    const month = new Date(e.startsAt).toLocaleDateString('tr-TR', { month: 'long', year: 'numeric' });
    const last = groups[groups.length - 1];
    if (last?.month === month) last.items.push(e);
    else groups.push({ month, items: [e] });
  }
  return groups;
}

/**
 * Etkinlik kanalı: kanala yazabilenler etkinlik açar, okuyabilenler katılır. Açan kişi ve kanalı yönetenler
 * düzenler ya da siler; saat değişince ya da etkinlik iptal edilince katılımcılara bildirim gider.
 */
export default function EtkinlikKanali({ channelId, connection }: { channelId: number; connection: signalR.HubConnection | null }) {
  const { user } = useAuth();
  const [view, setView] = useState<View>('yaklasan');
  const [events, setEvents] = useState<ClubEvent[] | null>(null);
  const [canWrite, setCanWrite] = useState(false);
  const [canManage, setCanManage] = useState(false);
  const [error, setError] = useState('');
  const [editing, setEditing] = useState<ClubEvent | 'yeni' | null>(null);
  const [toDelete, setToDelete] = useState<ClubEvent | null>(null);
  const [open, setOpen] = useState<number | null>(null);

  const load = useCallback(async () => {
    try {
      const d = await api<{ items: ClubEvent[]; canWrite: boolean; canManage: boolean }>(
        `/api/etkinlik/kanal/${channelId}${view === 'gecmis' ? '?gecmis=true' : ''}`,
      );
      setEvents(d.items);
      setCanWrite(d.canWrite);
      setCanManage(d.canManage);
      setError('');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Etkinlikler yüklenemedi.');
      setEvents([]);
    }
  }, [channelId, view]);

  useEffect(() => {
    setEvents(null);
    void load();
  }, [load]);
  useChannelUpdates(connection, channelId, load);

  const replace = (updated: ClubEvent) => setEvents((prev) => (prev ?? []).map((e) => (e.id === updated.id ? updated : e)));
  const canEdit = (e: ClubEvent) => canManage || (!!user && user.id === e.createdById);

  return (
    <div className="flex-1 overflow-y-auto px-3 sm:px-6 py-5">
      <div className="max-w-3xl mx-auto">
        <div className="flex flex-wrap items-center justify-between gap-3 mb-5">
          <div className="w-60">
            <Tabs label="Görünüm" value={view} onChange={setView} options={[{ value: 'yaklasan', label: 'Yaklaşan' }, { value: 'gecmis', label: 'Geçmiş' }]} />
          </div>
          {canWrite && (
            <button type="button" className="btn-ana" onClick={() => setEditing('yeni')}>
              <Plus className="w-4 h-4" strokeWidth={2.5} aria-hidden="true" />Etkinlik aç
            </button>
          )}
        </div>

        {error && <p className="mb-3 text-sm text-hata" role="alert">{error}</p>}
        {events === null ? (
          <p className="text-sm text-tebesir-silik" role="status">Yükleniyor…</p>
        ) : events.length === 0 ? (
          !error && (
            <div className="py-16 text-center">
              <CalendarDays className="w-6 h-6 mx-auto mb-3 text-tebesir-silik" strokeWidth={1.5} aria-hidden="true" />
              <p className="text-base font-medium text-tebesir">{view === 'yaklasan' ? 'Yaklaşan etkinlik yok' : 'Geçmiş etkinlik yok'}</p>
              {view === 'yaklasan' && (
                <p className="mt-1 text-sm text-tebesir-soluk">{canWrite ? 'Bir atölye ya da buluşma planlıyorsan buradan duyur.' : 'Etkinlik açılınca burada görünecek.'}</p>
              )}
            </div>
          )
        ) : (
          <div className="space-y-8">
            {groupByMonth(events).map(({ month, items }) => (
              <section key={month}>
                <h2 className="text-sm font-semibold text-tebesir-soluk mb-3">{month.charAt(0).toLocaleUpperCase('tr') + month.slice(1)}</h2>
                <ul className="space-y-3">
                  {items.map((e) => (
                    <li key={e.id} className="kart p-4">
                      <div className="flex gap-4">
                        <DateBlock iso={e.startsAt} />
                        <div className="min-w-0 flex-1">
                          <div className="flex items-start gap-2">
                            <h3 className="min-w-0 flex-1 text-base font-semibold text-tebesir break-words">{e.title}</h3>
                            {canEdit(e) && (
                              <ItemMenu
                                label={`${e.title} seçenekleri`}
                                actions={[
                                  { label: 'Düzenle', icon: Pencil, onSelect: () => setEditing(e) },
                                  { label: 'Sil', icon: Trash2, danger: true, onSelect: () => setToDelete(e) },
                                ]}
                              />
                            )}
                          </div>
                          <div className="mt-1"><EventMeta event={e} /></div>
                          <p className="mt-1 text-xs text-tebesir-silik">Düzenleyen: <UserLink username={e.createdBy} className="text-tebesir-soluk" /></p>
                          {e.description && <p className="mt-2 text-sm text-tebesir-soluk whitespace-pre-wrap break-words">{e.description}</p>}
                          <div className="mt-3 flex flex-wrap items-center gap-3">
                            <AttendButton event={e} onChange={replace} />
                            {e.attendeeCount > 0 && (
                              <button type="button" className="btn-sade h-8 text-sm" aria-expanded={open === e.id} onClick={() => setOpen(open === e.id ? null : e.id)}>
                                {open === e.id ? 'Katılımcıları gizle' : 'Katılımcılar'}
                              </button>
                            )}
                          </div>
                          {open === e.id && (
                            <ul className="mt-3 flex flex-wrap gap-x-3 gap-y-1 text-sm" aria-label="Katılımcılar">
                              {e.attendees.map((name) => <li key={name}><UserLink username={name} className="text-tebesir" /></li>)}
                              {e.attendeeCount > e.attendees.length && <li className="text-tebesir-silik">ve {e.attendeeCount - e.attendees.length} kişi daha</li>}
                            </ul>
                          )}
                        </div>
                      </div>
                    </li>
                  ))}
                </ul>
              </section>
            ))}
          </div>
        )}
      </div>

      {editing && (
        <EventFormModal
          event={editing === 'yeni' ? undefined : editing}
          channelId={channelId}
          onClose={() => setEditing(null)}
          onSaved={() => void load()}
        />
      )}
      {toDelete && (
        <ConfirmDialog
          title="Etkinlik silinsin mi?"
          confirmLabel="Etkinliği sil"
          onClose={() => setToDelete(null)}
          onConfirm={async () => {
            await api(`/api/etkinlik/${toDelete.id}`, { method: 'DELETE' });
            await load();
          }}
        >
          {new Date(toDelete.startsAt).getTime() > Date.now()
            ? `"${toDelete.title}" iptal edilecek ve katılımcılara bildirim gidecek.`
            : `"${toDelete.title}" kalıcı olarak silinecek.`}
        </ConfirmDialog>
      )}
    </div>
  );
}
