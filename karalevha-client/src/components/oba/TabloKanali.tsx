import { useCallback, useEffect, useState } from 'react';
import type * as signalR from '@microsoft/signalr';
import { Columns3, Plus, Trash2, X } from 'lucide-react';
import { api } from '../../services/api';
import Modal from '../ui/Modal';
import { useChannelUpdates } from './useChannelUpdates';

interface Row {
  id: number;
  cells: string[];
  updatedAt: string;
  updatedBy: string | null;
}

interface Table {
  canWrite: boolean;
  canManage: boolean;
  columns: string[];
  rows: Row[];
}

/**
 * Tablo kanalı (ör. malzeme listesi). Hücreler yerinde düzenlenir, alandan çıkınca kaydedilir.
 * Sütunları kanalı yönetenler belirler.
 */
export default function TabloKanali({ channelId, connection }: { channelId: number; connection: signalR.HubConnection | null }) {
  const [table, setTable] = useState<Table | null>(null);
  const [error, setError] = useState('');
  const [editingColumns, setEditingColumns] = useState(false);
  const [adding, setAdding] = useState(false);

  const load = useCallback(async () => {
    try {
      setTable(await api<Table>(`/api/obapano/${channelId}/tablo`));
      setError('');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Tablo yüklenemedi.');
    }
  }, [channelId]);

  useEffect(() => {
    void load();
  }, [load]);
  useChannelUpdates(connection, channelId, load);

  const saveCell = async (row: Row, index: number, value: string) => {
    if ((row.cells[index] ?? '') === value) return;
    const cells = table!.columns.map((_, i) => (i === index ? value : row.cells[i] ?? ''));
    setTable((t) => t && { ...t, rows: t.rows.map((r) => (r.id === row.id ? { ...r, cells } : r)) });
    try {
      await api(`/api/obapano/tablo/satir/${row.id}`, { method: 'PUT', body: JSON.stringify({ cells }) });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Hücre kaydedilemedi.');
      await load();
    }
  };

  const addRow = async () => {
    setAdding(true);
    try {
      await api(`/api/obapano/${channelId}/tablo/satir`, { method: 'POST', body: JSON.stringify({ cells: [] }) });
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Satır eklenemedi.');
    } finally {
      setAdding(false);
    }
  };

  const deleteRow = async (row: Row) => {
    setTable((t) => t && { ...t, rows: t.rows.filter((r) => r.id !== row.id) });
    try {
      await api(`/api/obapano/tablo/satir/${row.id}`, { method: 'DELETE' });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Satır silinemedi.');
      await load();
    }
  };

  return (
    <div className="flex-1 overflow-auto px-3 sm:px-4 py-4">
      {error && <p className="mb-3 text-sm text-hata" role="alert">{error}</p>}
      {table === null ? (
        !error && <p className="text-sm text-tebesir-silik" role="status">Yükleniyor…</p>
      ) : (
        <>
          <div className="flex items-center justify-end gap-2 mb-3">
            {table.canManage && (
              <button type="button" className="btn-ikincil" onClick={() => setEditingColumns(true)}>
                <Columns3 className="w-4 h-4" aria-hidden="true" />Sütunlar
              </button>
            )}
            {table.canWrite && (
              <button type="button" className="btn-ana" onClick={addRow} disabled={adding}>
                <Plus className="w-4 h-4" aria-hidden="true" />Satır ekle
              </button>
            )}
          </div>
          <div className="overflow-x-auto rounded-lg border border-levha-cizgi">
            <table className="w-full text-sm">
              <thead className="bg-levha-yuzey">
                <tr>
                  {table.columns.map((c, i) => (
                    <th key={i} scope="col" className="px-3 h-9 text-left font-semibold text-tebesir whitespace-nowrap border-b border-levha-cizgi">{c}</th>
                  ))}
                  {table.canWrite && <th className="w-10 border-b border-levha-cizgi"><span className="sr-only">Sil</span></th>}
                </tr>
              </thead>
              <tbody>
                {table.rows.length === 0 && (
                  <tr>
                    <td colSpan={table.columns.length + 1} className="px-3 py-8 text-center text-tebesir-silik">
                      {table.canWrite ? 'Henüz satır yok. "Satır ekle" ile başla.' : 'Henüz satır yok.'}
                    </td>
                  </tr>
                )}
                {table.rows.map((row, r) => (
                  <tr key={row.id} className="border-b border-levha-cizgi last:border-b-0 hover:bg-levha-yuzey/40">
                    {table.columns.map((column, i) => (
                      <td key={i} className="p-0 align-top min-w-[8rem]">
                        {table.canWrite ? (
                          <Cell
                            label={`${r + 1}. satır, ${column}`}
                            value={row.cells[i] ?? ''}
                            onSave={(v) => void saveCell(row, i, v)}
                          />
                        ) : (
                          <span className="block px-3 py-2 text-tebesir-soluk whitespace-pre-wrap break-words">{row.cells[i]}</span>
                        )}
                      </td>
                    ))}
                    {table.canWrite && (
                      <td className="text-center align-middle">
                        <button type="button" className="btn-sade h-7 px-1.5 text-tebesir-silik hover:text-hata" aria-label={`${r + 1}. satırı sil`} onClick={() => void deleteRow(row)}>
                          <Trash2 className="w-4 h-4" />
                        </button>
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {!table.canWrite && <p className="mt-3 text-xs text-tebesir-silik">Tabloyu düzenlemek için obaya katıl.</p>}
        </>
      )}

      {editingColumns && table && (
        <ColumnsForm
          channelId={channelId}
          columns={table.columns}
          onClose={() => setEditingColumns(false)}
          onSaved={() => {
            setEditingColumns(false);
            void load();
          }}
        />
      )}
    </div>
  );
}

/** Yerinde düzenlenen hücre: yazarken yerel, alandan çıkınca (ya da Enter) kaydedilir */
function Cell({ label, value, onSave }: { label: string; value: string; onSave: (v: string) => void }) {
  const [text, setText] = useState(value);
  const [focused, setFocused] = useState(false);
  // Başkası değiştirince (canlı güncelleme) yazmıyorsak yeni değeri göster
  const shown = focused ? text : value;
  return (
    <input
      aria-label={label}
      value={shown}
      maxLength={500}
      onFocus={() => {
        setText(value);
        setFocused(true);
      }}
      onChange={(e) => setText(e.target.value)}
      onBlur={() => {
        setFocused(false);
        onSave(text.trim());
      }}
      onKeyDown={(e) => {
        if (e.key === 'Enter') (e.target as HTMLInputElement).blur();
        if (e.key === 'Escape') {
          setText(value);
          setFocused(false);
          (e.target as HTMLInputElement).blur();
        }
      }}
      className="w-full h-9 bg-transparent px-3 text-tebesir focus:outline-none focus:bg-levha focus:ring-1 focus:ring-isaret"
    />
  );
}

function ColumnsForm({ channelId, columns, onClose, onSaved }: { channelId: number; columns: string[]; onClose: () => void; onSaved: () => void }) {
  // Her sütunun eski sırası: sunucu hücreleri sütunlarıyla birlikte taşır
  const [list, setList] = useState<{ name: string; from: number | null }[]>(() =>
    columns.length ? columns.map((name, i) => ({ name, from: i })) : [{ name: '', from: null }]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError('');
    try {
      await api(`/api/obapano/${channelId}/tablo/sutunlar`, { method: 'PUT', body: JSON.stringify({ columns: list.map((c) => c.name.trim()), from: list.map((c) => c.from) }) });
      onSaved();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Sütunlar kaydedilemedi.');
      setBusy(false);
    }
  };

  return (
    <Modal title="Tablonun sütunları" onClose={() => !busy && onClose()}>
      <form onSubmit={submit} className="p-5 space-y-4">
        <p className="text-sm text-tebesir-soluk">Sütunlar soldan sağa bu sırayla görünür. Bir sütunu kaldırırsan içindeki hücreler de silinir.</p>
        <ol className="space-y-2">
          {list.map((c, i) => (
            <li key={i} className="flex items-center gap-2">
              <span className="veri w-5 text-right">{i + 1}</span>
              <input
                aria-label={`${i + 1}. sütunun adı`}
                value={c.name}
                maxLength={40}
                onChange={(e) => setList((l) => l.map((x, j) => (j === i ? { ...x, name: e.target.value } : x)))}
                className="girdi flex-1"
              />
              <button type="button" className="btn-sade h-9 px-2" aria-label={`${i + 1}. sütunu kaldır`} disabled={list.length === 1} onClick={() => setList((l) => l.filter((_, j) => j !== i))}>
                <X className="w-4 h-4" />
              </button>
            </li>
          ))}
        </ol>
        {list.length < 12 && (
          <button type="button" className="btn-ikincil" onClick={() => setList((l) => [...l, { name: '', from: null }])}>
            <Plus className="w-4 h-4" aria-hidden="true" />Sütun ekle
          </button>
        )}
        {error && <p className="text-sm text-hata" role="alert">{error}</p>}
        <div className="flex justify-end gap-3">
          <button type="button" onClick={onClose} disabled={busy} className="btn-ikincil">Vazgeç</button>
          <button type="submit" disabled={busy || list.some((c) => !c.name.trim())} className="btn-ana">{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
        </div>
      </form>
    </Modal>
  );
}
