import { useCallback, useEffect, useState } from 'react';
import { ArrowDown, ArrowUp, Check, Crown, Pencil, Plus, Trash2 } from 'lucide-react';
import { api } from '../../services/api';
import Modal from '../ui/Modal';
import Field from '../ui/Field';
import Avatar from '../ui/Avatar';
import ConfirmDialog from '../ui/ConfirmDialog';

export interface ObaRole {
  id: number;
  name: string;
  color: string;
  position: number;
  manageChannels: boolean;
  manageMessages: boolean;
}

export interface ObaRoles {
  canManage: boolean;
  roles: ObaRole[];
  members: { userId: number; username: string; avatarUrl?: string | null; isOwner: boolean; roleIds: number[] }[];
}

/** Rol etiketi: rengin kendisiyle yazı, hafif arka plan */
export function RoleTag({ name, color }: { name: string; color: string }) {
  return (
    <span className="inline-flex items-center h-5 px-1.5 rounded text-xs font-medium border" style={{ color, borderColor: `${color}66`, backgroundColor: `${color}1a` }}>
      {name}
    </span>
  );
}

/**
 * Oba rolleri ve üyeler. Kurucu rol açar, düzenler, sıralar, siler ve üyelere verir; diğerleri yalnızca görür.
 */
export default function RolesModal({ obaId, onClose, onChanged }: { obaId: string; onClose: () => void; onChanged: () => void }) {
  const [data, setData] = useState<ObaRoles | null>(null);
  const [error, setError] = useState('');
  const [editing, setEditing] = useState<ObaRole | 'yeni' | null>(null);
  const [toDelete, setToDelete] = useState<ObaRole | null>(null);

  const load = useCallback(async () => {
    try {
      setData(await api<ObaRoles>(`/api/obaroller/${obaId}`));
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Roller yüklenemedi.');
    }
  }, [obaId]);
  useEffect(() => {
    void load();
  }, [load]);

  const changed = async () => {
    await load();
    onChanged();
  };

  const toggleRole = async (member: ObaRoles['members'][number], roleId: number) => {
    const roleIds = member.roleIds.includes(roleId) ? member.roleIds.filter((r) => r !== roleId) : [...member.roleIds, roleId];
    setError('');
    try {
      await api(`/api/obaroller/${obaId}/uye/${member.userId}`, { method: 'PUT', body: JSON.stringify({ roleIds }) });
      await changed();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Rol verilemedi.');
    }
  };

  const move = async (role: ObaRole, direction: 1 | -1) => {
    if (!data) return;
    const sorted = [...data.roles].sort((a, b) => b.position - a.position);
    const neighbour = sorted[sorted.indexOf(role) - direction];
    if (!neighbour) return;
    await api(`/api/obaroller/rol/${role.id}`, { method: 'PUT', body: JSON.stringify({ ...role, position: neighbour.position }) }).catch(() => {});
    await changed();
  };

  const roleById = (id: number) => data?.roles.find((r) => r.id === id);

  return (
    <Modal title="Roller ve üyeler" onClose={onClose} wide>
      <div className="p-5 space-y-6">
        {error && <p className="text-sm text-hata" role="alert">{error}</p>}
        {data === null ? (
          !error && <p className="text-sm text-tebesir-silik" role="status">Yükleniyor…</p>
        ) : (
          <>
            <section>
              <div className="flex items-center justify-between mb-2">
                <h3 className="text-sm font-semibold text-tebesir">Roller</h3>
                {data.canManage && (
                  <button type="button" className="btn-ikincil h-8" onClick={() => setEditing('yeni')}>
                    <Plus className="w-4 h-4" aria-hidden="true" />Rol ekle
                  </button>
                )}
              </div>
              {data.roles.length === 0 ? (
                <p className="text-sm text-tebesir-silik">{data.canManage ? 'Henüz rol yok. Örneğin "Baş mühendis" ya da "Maker" gibi renkli roller açıp üyelere verebilirsin.' : 'Bu obada henüz rol yok.'}</p>
              ) : (
                <ol className="space-y-1.5">
                  {data.roles.map((r, i) => (
                    <li key={r.id} className="flex items-center gap-2 rounded border border-levha-cizgi px-3 py-2">
                      <RoleTag name={r.name} color={r.color} />
                      <span className="flex-1 min-w-0 text-xs text-tebesir-silik truncate">
                        {[r.manageChannels && 'kanalları yönetir', r.manageMessages && 'mesajları yönetir'].filter(Boolean).join(' · ') || 'yetkisiz etiket'}
                      </span>
                      {data.canManage && (
                        <span className="flex items-center gap-0.5">
                          <button type="button" className="btn-sade h-7 px-1.5" disabled={i === 0} onClick={() => void move(r, 1)} aria-label={`${r.name} rolünü yukarı al`}><ArrowUp className="w-4 h-4" /></button>
                          <button type="button" className="btn-sade h-7 px-1.5" disabled={i === data.roles.length - 1} onClick={() => void move(r, -1)} aria-label={`${r.name} rolünü aşağı al`}><ArrowDown className="w-4 h-4" /></button>
                          <button type="button" className="btn-sade h-7 px-1.5" onClick={() => setEditing(r)} aria-label={`${r.name} rolünü düzenle`}><Pencil className="w-4 h-4" /></button>
                          <button type="button" className="btn-sade h-7 px-1.5 hover:text-hata" onClick={() => setToDelete(r)} aria-label={`${r.name} rolünü sil`}><Trash2 className="w-4 h-4" /></button>
                        </span>
                      )}
                    </li>
                  ))}
                </ol>
              )}
              {data.roles.length > 1 && <p className="mt-1.5 text-xs text-tebesir-silik">Birden fazla rolü olan kişinin yanında en üstteki görünür.</p>}
            </section>

            <section>
              <h3 className="text-sm font-semibold text-tebesir mb-2">Üyeler <span className="veri ml-1">{data.members.length}</span></h3>
              <ul className="divide-y divide-levha-cizgi rounded border border-levha-cizgi max-h-80 overflow-y-auto">
                {data.members.map((m) => (
                  <li key={m.userId} className="flex flex-wrap items-center gap-2 px-3 py-2">
                    <Avatar name={m.username} size="sm" photo={m.avatarUrl} />
                    <span className="text-sm text-tebesir">{m.username}</span>
                    {m.isOwner && <span className="inline-flex items-center gap-1 text-xs text-isaret"><Crown className="w-3.5 h-3.5" aria-hidden="true" />Kurucu</span>}
                    <span className="ml-auto flex flex-wrap gap-1.5">
                      {data.canManage
                        ? data.roles.map((r) => {
                            const on = m.roleIds.includes(r.id);
                            return (
                              <button
                                key={r.id}
                                type="button"
                                aria-pressed={on}
                                onClick={() => void toggleRole(m, r.id)}
                                className={`inline-flex items-center gap-1 h-6 px-2 rounded border text-xs transition-colors ${on ? '' : 'opacity-50 hover:opacity-100'}`}
                                style={{ color: r.color, borderColor: `${r.color}66`, backgroundColor: on ? `${r.color}1a` : 'transparent' }}
                              >
                                {on && <Check className="w-3 h-3" aria-hidden="true" />}{r.name}
                              </button>
                            );
                          })
                        : m.roleIds.map((id) => roleById(id)).filter(Boolean).map((r) => <RoleTag key={r!.id} name={r!.name} color={r!.color} />)}
                    </span>
                  </li>
                ))}
              </ul>
            </section>
          </>
        )}
      </div>

      {editing && (
        <RoleForm
          obaId={obaId}
          role={editing === 'yeni' ? null : editing}
          onClose={() => setEditing(null)}
          onSaved={() => {
            setEditing(null);
            void changed();
          }}
        />
      )}
      {toDelete && (
        <ConfirmDialog
          title="Rolü sil"
          confirmLabel="Sil"
          onClose={() => setToDelete(null)}
          onConfirm={async () => {
            await api(`/api/obaroller/rol/${toDelete.id}`, { method: 'DELETE' });
            setToDelete(null);
            await changed();
          }}
        >
          “{toDelete.name}” rolü silinecek ve bu role sahip herkesten kalkacak.
        </ConfirmDialog>
      )}
    </Modal>
  );
}

function RoleForm({ obaId, role, onClose, onSaved }: { obaId: string; role: ObaRole | null; onClose: () => void; onSaved: () => void }) {
  const [name, setName] = useState(role?.name ?? '');
  const [color, setColor] = useState(role?.color ?? '#0066ff');
  const [manageChannels, setManageChannels] = useState(role?.manageChannels ?? false);
  const [manageMessages, setManageMessages] = useState(role?.manageMessages ?? false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    setBusy(true);
    setError('');
    try {
      const body = JSON.stringify({ name, color, manageChannels, manageMessages });
      if (role) await api(`/api/obaroller/rol/${role.id}`, { method: 'PUT', body });
      else await api(`/api/obaroller/${obaId}`, { method: 'POST', body });
      onSaved();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Rol kaydedilemedi.');
      setBusy(false);
    }
  };

  return (
    <Modal title={role ? 'Rolü düzenle' : 'Rol ekle'} onClose={() => !busy && onClose()}>
      <form onSubmit={submit} className="p-5 space-y-4">
        <div className="grid grid-cols-[1fr_5rem] gap-3">
          <Field id="rol-ad" label="Rol adı">
            <input id="rol-ad" autoFocus required maxLength={30} value={name} onChange={(e) => setName(e.target.value)} className="girdi" placeholder="Ör. Baş mühendis" />
          </Field>
          <Field id="rol-renk" label="Renk">
            <input id="rol-renk" type="color" value={color} onChange={(e) => setColor(e.target.value)} className="girdi h-10 p-1" />
          </Field>
        </div>
        {name.trim() && <p className="text-sm text-tebesir-soluk">Görünüşü: <RoleTag name={name.trim()} color={color} /></p>}
        <fieldset className="space-y-2">
          <legend className="alan-etiketi">Yetkiler</legend>
          <label className="flex gap-2 text-sm text-tebesir-soluk">
            <input type="checkbox" checked={manageChannels} onChange={(e) => setManageChannels(e.target.checked)} className="mt-1" />
            <span><span className="text-tebesir">Kanalları yönet</span> — her kanalı düzenler ve siler, duyuru yazar, tablo sütunlarını belirler.</span>
          </label>
          <label className="flex gap-2 text-sm text-tebesir-soluk">
            <input type="checkbox" checked={manageMessages} onChange={(e) => setManageMessages(e.target.checked)} className="mt-1" />
            <span><span className="text-tebesir">Mesajları yönet</span> — başkalarının mesajlarını siler.</span>
          </label>
          <p className="text-xs text-tebesir-silik">İkisi de kapalıysa rol yalnızca renkli bir etikettir.</p>
        </fieldset>
        {error && <p className="text-sm text-hata" role="alert">{error}</p>}
        <div className="flex justify-end gap-3">
          <button type="button" onClick={onClose} disabled={busy} className="btn-ikincil">Vazgeç</button>
          <button type="submit" disabled={busy || !name.trim()} className="btn-ana">{busy ? 'Kaydediliyor…' : 'Kaydet'}</button>
        </div>
      </form>
    </Modal>
  );
}
