import { useEffect, useRef } from 'react';
import type * as signalR from '@microsoft/signalr';

// SignalR'da onreconnected kaydı geri alınamaz: her bağlantıya bir kez kaydolunur, açık kanallar buradan haber alır
const reconnectListeners = new WeakMap<signalR.HubConnection, Set<() => void>>();

function listenReconnect(connection: signalR.HubConnection, listener: () => void) {
  let set = reconnectListeners.get(connection);
  if (!set) {
    const listeners = new Set<() => void>();
    set = listeners;
    reconnectListeners.set(connection, listeners);
    connection.onreconnected(() => listeners.forEach((l) => l()));
  }
  set.add(listener);
  return () => {
    set.delete(listener);
  };
}

/**
 * Kanalda biri bir şey değiştirince (duyuru, kart, tablo satırı) sunucu "KanalGuncellendi" gönderir; bu
 * kanal açıksa içerik yeniden yüklenir. Bağlantı koptuktan sonra kaçan değişiklikler için yeniden
 * bağlanınca da yüklenir.
 */
export function useChannelUpdates(connection: signalR.HubConnection | null, channelId: number, reload: () => void) {
  const reloadRef = useRef(reload);
  useEffect(() => {
    reloadRef.current = reload;
  });

  useEffect(() => {
    if (!connection) return;
    const onChanged = (e: { channelId: number }) => {
      if (e.channelId === channelId) reloadRef.current();
    };
    connection.on('KanalGuncellendi', onChanged);
    const stopReconnect = listenReconnect(connection, () => reloadRef.current());
    return () => {
      connection.off('KanalGuncellendi', onChanged);
      stopReconnect();
    };
  }, [connection, channelId]);
}
