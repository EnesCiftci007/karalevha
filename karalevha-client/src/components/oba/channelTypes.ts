import { CalendarDays, Hash, Lock, Megaphone, SquareKanban, Table2, Wrench, type LucideIcon } from 'lucide-react';

/** Sunucudaki ObaChannelTypes ile aynı */
export type ChannelType = 'text' | 'duyuru' | 'pano' | 'tablo' | 'etkinlik' | 'atolye';

export const CHANNEL_TYPES: { value: ChannelType; icon: LucideIcon; title: string; text: string }[] = [
  { value: 'text', icon: Hash, title: 'Sohbet', text: 'Mesajlaşma ve dosya paylaşımı.' },
  { value: 'duyuru', icon: Megaphone, title: 'Duyuru', text: 'Yalnızca yönetenler yazar; önemli olanlar sabitlenir.' },
  { value: 'pano', icon: SquareKanban, title: 'Görev panosu', text: 'Yapılacak, yapılıyor, bitti kartları.' },
  { value: 'tablo', icon: Table2, title: 'Tablo', text: 'Malzeme listesi gibi satır satır kayıtlar.' },
  { value: 'etkinlik', icon: CalendarDays, title: 'Etkinlikler', text: 'Atölye, toplantı, yarışma; üyeler katılacağını bildirir.' },
  { value: 'atolye', icon: Wrench, title: 'Atölye odası', text: 'Yazıcı ve istasyonların takvimi; üyeler saat ayırır.' },
];

/** Kenar çubuğu ve başlıktaki simge: gizli sohbet kanalı kilit, diğerleri türüne göre */
export function channelIcon(channel: { type: string; isPrivate: boolean }): LucideIcon {
  if (channel.type === 'text' || !CHANNEL_TYPES.some((t) => t.value === channel.type)) return channel.isPrivate ? Lock : Hash;
  return CHANNEL_TYPES.find((t) => t.value === channel.type)!.icon;
}
