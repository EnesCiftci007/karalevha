import { useEffect, useRef } from 'react';
import * as signalR from '@microsoft/signalr';
import { API_URL, hubOptions } from './api';

/**
 * Kişiye özel canlı olaylar (/notificationhub): bildirimler, özel mesajlar. Sekme başına tek bağlantı;
 * kullanan bileşen kalmayınca kapanır. Kimlik oturum çerezinden gelir.
 */
let connection: signalR.HubConnection | null = null;
let users = 0;
const reconnectListeners = new Set<() => void>();

function acquire(): signalR.HubConnection {
  users++;
  if (!connection) {
    const c = new signalR.HubConnectionBuilder()
      .withUrl(`${API_URL}/notificationhub`, hubOptions)
      .withAutomaticReconnect()
      // Geliştirmede StrictMode ilk bağlantıyı hemen kapatır; bu ve kopmalar sessiz geçsin (yoklama yedekte)
      .configureLogging(signalR.LogLevel.None)
      .build();
    c.onreconnected(() => reconnectListeners.forEach((l) => l()));
    c.start().catch(() => {});
    connection = c;
  }
  return connection;
}

function release() {
  users--;
  if (users > 0 || !connection) return;
  const c = connection;
  connection = null;
  // Aynı anda başka bir bileşen bağlanacaksa (sayfa geçişi) kapatma beklesin
  setTimeout(() => {
    if (connection === null && users === 0) c.stop().catch(() => {});
  }, 0);
}

/** Bir canlı olayı dinler; bileşen kalktığında bırakır. onReconnected: kopukken kaçanları toparlamak için. */
export function useLiveEvent<T>(event: string, handler: (payload: T) => void, onReconnected?: () => void) {
  const handlerRef = useRef(handler);
  const reconnectRef = useRef(onReconnected);
  useEffect(() => {
    handlerRef.current = handler;
    reconnectRef.current = onReconnected;
  });

  useEffect(() => {
    const c = acquire();
    const on = (payload: T) => handlerRef.current(payload);
    const again = () => reconnectRef.current?.();
    c.on(event, on);
    reconnectListeners.add(again);
    return () => {
      c.off(event, on);
      reconnectListeners.delete(again);
      release();
    };
  }, [event]);
}
