import { useCallback, useEffect, useState } from 'react';
import type * as signalR from '@microsoft/signalr';
import { ArrowLeft, ArrowRight, Pencil, Plus, Trash2 } from 'lucide-react';
import { api } from '../../services/api';
import Modal from '../ui/Modal';
import Field from '../ui/Field';
import ConfirmDialog from '../ui/ConfirmDialog';
import ItemMenu, { type ItemMenuAction } from '../ui/ItemMenu';
import Avatar from '../ui/Avatar';
import { useChannelUpdates } from './useChannelUpdates';

interface Card {
  id: number;
  column: string;
  title: string;
  description: string | null;
  tag: string | null;
  position: number;
  assignee: { id: number; username: string; avatarUrl?: string | null } | null;
  createdBy: string | null;
}

interface Person {
  id: number;
  username: string;
}

const COLUMN_TITLES: Record<string, string> = { yapilacak: 'Yapılacak', yapiliyor: 'Yapılıyor', bitti: 'Bitti' };

/** Görev panosu: kartlar sütunlar arasında sürükle-bırak ya da menüden taşınır */
export default function PanoKanali({ channelId, obaId, connection }: { channelId: number; obaId: string; connection: signalR.HubConnection | null }) {
  const [columns, setColumns] = useState<string[]>(['yapilacak', 'yapiliyor', 'bitti']);
  const [cards, setCards] = useState<Card[] | null>(null);
  const [canWrite, setCanWrite] = useState(false);
  const [error, setError] = useState('');
  const [form, setForm] = useState<{ card?: Card; column: string } | null>(null);
  const [toDelete, setToDelete] = useState<Card | null>(null);
  const [dragging, setDragging] = useState<number | null>(null);
  const [dropTarget, setDropTarget] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      const d = await api<{ canWrite: boolean; columns: string[]; items: Card[] }>(`/api/obapano/${channelId}/kartlar`);
      setCards(d.items);
      setColumns(d.columns);
      setCanWrite(d.canWrite);
      setError('');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Pano yüklenemedi.');
    }
  }, [channelId]);

  useEffect(() => {
    void load();
  }, [load]);
  useChannelUpdates(connection, channelId, load);

  const move = async (card: Card, column: string, index?: number) => {
    // Hemen yerinde göster; sunucu yanıtı (ve canlı güncelleme) kesin sırayı getirir
    setCards((prev) => prev && prev.map((c) => (c.id === card.id ? { ...c, column, position: index === 0 ? -Infinity : Infinity } : c)));
    try {
      await api(`/api/obapano/kart/${card.id}`, {
        method: 'PUT',
        body: JSON.stringify({ title: card.title, description: card.description, tag: card.tag, assigneeId: card.assignee?.id ?? null, column, index }),
      });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Kart taşınamadı.');
    }
    await load();
  };

  const byColumn = (column: string) => (cards ?? []).filter((c) => c.column === column).sort((a, b) => a.position - b.position);

  return (
    <div className="flex-1 overflow-auto px-3 sm:px-4 py-4">
      {error && <p className="mb-3 text-sm text-hata" role="alert">{error}</p>}
      {cards === null && !error ? (
        <p className="text-sm text-tebesir-silik" role="status">Yükleniyor…</p>
      ) : (
        <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
          {columns.map((column, colIndex) => {
            const list = byColumn(column);
            return (
              <section
                key={column}
                aria-label={COLUMN_TITLES[column] ?? column}
                className={`rounded-lg border bg-levha-yuzey/40 p-2 flex flex-col min-h-[12rem] transition-colors ${dropTarget === column ? 'border-isaret' : 'border-levha-cizgi'}`}
                onDragOver={(e) => {
                  if (dragging == null) return;
                  e.preventDefault();
                  setDropTarget(column);
                }}
                onDragLeave={(e) => {
                  if (!e.currentTarget.contains(e.relatedTarget as Node)) setDropTarget(null);
                }}
                onDrop={(e) => {
                  e.preventDefault();
                  setDropTarget(null);
                  const card = cards?.find((c) => c.id === dragging);
                  setDragging(null);
                  if (card && card.column !== column) void move(card, column);
                }}
              >
                <header className="flex items-center justify-between px-1.5 h-8">
                  <h3 className="text-sm font-semibold text-tebesir">
                    {COLUMN_TITLES[column] ?? column} <span className="veri ml-1">{list.length}</span>
                  </h3>
                  {canWrite && (
                    <button type="button" className="btn-sade h-7 px-1.5" aria-label={`${COLUMN_TITLES[column]} sütununa kart ekle`} onClick={() => setForm({ column })}>
                      <Plus className="w-4 h-4" />
                    </button>
                  )}
                </header>
                <ol className="space-y-2 mt-1 flex-1">
                  {list.map((card) => {
                    const actions: ItemMenuAction[] = [{ label: 'Düzenle', icon: Pencil, onSelect: () => setForm({ card, column }) }];
                    if (colIndex > 0) actions.push({ label: `${COLUMN_TITLES[columns[colIndex - 1]]} sütununa taşı`, icon: ArrowLeft, onSelect: () => void move(card, columns[colIndex - 1]) });
                    if (colIndex < columns.length - 1) actions.push({ label: `${COLUMN_TITLES[columns[colIndex + 1]]} sütununa taşı`, icon: ArrowRight, onSelect: () => void move(card, columns[colIndex + 1]) });
                    actions.push({ label: 'Sil', icon: Trash2, danger: true, onSelect: () => setToDelete(card) });
                    return (
                      <li
                        key={card.id}
                        draggable={canWrite}
                        onDragStart={(e) => {
                          setDragging(card.id);
                          e.dataTransfer.effectAllowed = 'move';
                        }}
                        onDragEnd={() => {
                          setDragging(null);
                          setDropTarget(null);
                        }}
                        className={`kart p-3 bg-levha ${canWrite ? 'cursor-grab active:cursor-grabbing' : ''} ${dragging === card.id ? 'opacity-50' : ''}`}
                      >
                        <div className="flex items-start gap-2">
                          <p className="min-w-0 flex-1 text-sm font-medium text-tebesir break-words">{card.title}</p>
                          {canWrite && <ItemMenu label={`${card.title} seçenekleri`} actions={actions} />}
                        </div>
                        {card.description && <p className="mt-1 text-xs text-tebesir-soluk whitespace-pre-wrap break-words line-clamp-4">{card.description}</p>}
                        {(card.tag || card.assignee) && (
                          <div className="mt-2 flex items-center gap-2">
                            {card.tag && <span className="text-xs px-1.5 py-0.5 rounded bg-levha-yuzey border border-levha-cizgi text-tebesir-soluk">{card.tag}</span>}
                            {card.assignee && (
                              <span className="ml-auto flex items-center gap-1.5 text-xs text-tebesir-silik" title={`Sorumlu: ${card.assignee.username}`}>
                                <Avatar name={card.assignee.username} size="sm" photo={card.assignee.avatarUrl} />
                                <span className="truncate max-w-[8rem]">{card.assignee.username}</span>
                              </span>
                            )}
                          </div>
                        )}
                      </li>
                    );
                  })}
                  {list.length === 0 && <li className="px-1.5 py-6 text-center text-xs text-tebesir-silik">Kart yok</li>}
                </ol>
              </section>
            );
          })}
        </div>
      )}
      {!canWrite && cards !== null && <p className="mt-3 text-xs text-tebesir-silik">Kart eklemek ve taşımak için obaya katıl.</p>}

      {form && (
        <CardForm
          channelId={channelId}
          obaId={obaId}
          column={form.column}
          card={form.card}
          onClose={() => setForm(null)}
          onSaved={() => {
            setForm(null);
            void load();
          }}
        />
      )}
      {toDelete && (
        <ConfirmDialog
          title="Kartı sil"
          confirmLabel="Sil"
          onClose={() => setToDelete(null)}
          onConfirm={async () => {
            await api(`/api/obapano/kart/${toDelete.id}`, { method: 'DELETE' });
            setToDelete(null);
            await load();
          }}
        >
          “{toDelete.title}” kartı silinecek.
        </ConfirmDialog>
      )}
    </div>
  );
}

function CardForm({ channelId, obaId, column, card, onClose, onSaved }: {
  channelId: number; obaId: string; column: string; card?: Card; onClose: () => void; onSaved: () => void;
}) {
  const [title, setTitle] = useState(card?.title ?? '');
  const [description, setDescription] = useState(card?.description ?? '');
  const [tag, setTag] = useState(card?.tag ?? '');
  const [assigneeId, setAssigneeId] = useState<number | null>(card?.assignee?.id ?? null);
  const [people, setPeople] = useState<Person[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    let cancelled = false;
    api<Person[]>(`/api/obachannels/${obaId}/kisiler`)
      .then((list) => !cancelled && setPeople(list))
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, [obaId]);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError('');
    try {
      const body = JSON.stringify({ title, description: description || null, tag: tag || null, assigneeId, column: card?.column ?? column });
      if (card) await api(`/api/obapano/kart/${card.id}`, { method: 'PUT', body });
      else await api(`/api/obapano/${channelId}/kartlar`, { method: 'POST', body });
      onSaved();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Kart kaydedilemedi.');
      setBusy(false);
    }
  };

  return (
    <Modal title={card ? 'Kartı düzenle' : `${COLUMN_TITLES[column] ?? ''} sütununa kart ekle`} onClose={() => !busy && onClose()}>
      <form onSubmit={submit} className="p-5 space-y-4">
        <Field id="kart-baslik" label="Başlık">
          <input id="kart-baslik" autoFocus required maxLength={200} value={title} onChange={(e) => setTitle(e.target.value)} className="girdi" placeholder="Ör. Gövdeyi bas" />
        </Field>
        <Field id="kart-aciklama" label="Açıklama" note="isteğe bağlı">
          <textarea id="kart-aciklama" rows={3} maxLength={2000} value={description} onChange={(e) => setDescription(e.target.value)} className="girdi resize-y" />
        </Field>
        <div className="grid sm:grid-cols-2 gap-4">
          <Field id="kart-etiket" label="Etiket" note="isteğe bağlı">
            <input id="kart-etiket" maxLength={30} value={tag} onChange={(e) => setTag(e.target.value)} className="girdi" placeholder="Ör. elektronik" />
          </Field>
          <Field id="kart-sorumlu" label="Sorumlu" note="isteğe bağlı">
            <select id="kart-sorumlu" value={assigneeId ?? ''} onChange={(e) => setAssigneeId(e.target.value ? Number(e.target.value) : null)} className="girdi">
              <option value="">Kimse</option>
              {people.map((p) => <option key={p.id} value={p.id}>{p.username}</option>)}
            </select>
          </Field>
        </div>
        {error && <p className="text-sm text-hata" role="alert">{error}</p>}
        <div className="flex justify-end gap-3">
          <button type="button" onClick={onClose} disabled={busy} className="btn-ikincil">Vazgeç</button>
          <button type="submit" disabled={busy || !title.trim()} className="btn-ana">{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
        </div>
      </form>
    </Modal>
  );
}
