import React, { useState, useEffect, useRef } from 'react';
import { useParams, Link, useNavigate, useSearchParams } from 'react-router-dom';
import * as signalR from '@microsoft/signalr';
import { api, apiFetch, API_URL, hubOptions } from '../services/api';
import { useAuth } from '../context/AuthContext';
import { Hash, Send, ChevronLeft, MessageSquare, Lock, Menu, X, Paperclip, FolderOpen, Trash2, Plus, Pencil, LogOut, Link2, Flag, Users, ImageIcon, UserPlus } from 'lucide-react';
import { useReport } from '../components/ui/Report';
import InviteModal from '../components/oba/InviteModal';
import ConfirmDialog from '../components/ui/ConfirmDialog';
import UserLink from '../components/ui/UserLink';
import Avatar from '../components/ui/Avatar';
import Field from '../components/ui/Field';
import Skeleton from '../components/ui/Skeleton';
import { fullDate } from '../utils/time';
import { Oba } from '../types';
import { forgetOba, lastChannelOf, rememberOba } from '../utils/lastOba';
import Attachment, { FileTypeIcon } from '../components/oba/Attachment';
import FileViewer from '../components/oba/FileViewer';
import ItemMenu from '../components/ui/ItemMenu';
import ChannelFormModal, { categoryLabel, type ChannelDetail, type ChannelSummary } from '../components/oba/ChannelFormModal';
import { channelIcon } from '../components/oba/channelTypes';
import DuyuruKanali from '../components/oba/DuyuruKanali';
import PanoKanali from '../components/oba/PanoKanali';
import TabloKanali from '../components/oba/TabloKanali';
import EtkinlikKanali from '../components/oba/EtkinlikKanali';
import AtolyeKanali from '../components/oba/AtolyeKanali';
import RolesModal, { RoleTag, type ObaRoles } from '../components/oba/RolesModal';
import ObaImagesModal, { InviteUserModal } from '../components/oba/ObaImagesModal';
import { MAX_FILE_SIZE, ObaFile, canPreview, downloadObaFile, formatSize } from '../services/files';

/** Kanal açılınca gelen son mesaj sayısı; daha eskileri "Daha eski mesajlar" ile istenir */
const MESSAGE_PAGE = 50;

type Channel = ChannelSummary;

interface Message {
  id: number;
  channelId?: number;
  content: string;
  createdAt: string;
  user: {
    id: number;
    username: string;
    avatarUrl?: string | null;
    /** Obadaki en üst rolü */
    role?: { name: string; color: string } | null;
  };
  file?: ObaFile | null;
  uploading?: boolean; // sadece istemcide: dosya henüz sunucuya gidiyor
}

export default function ObaDetay() {
  const { id } = useParams();
  const { user } = useAuth();
  const [channels, setChannels] = useState<Channel[]>([]);
  const [activeChannel, setActiveChannel] = useState<Channel | null>(null);
  // SignalR olayları kurulduğu andaki değeri değil, güncel açık kanalı görsün
  const activeChannelRef = useRef<Channel | null>(null);
  activeChannelRef.current = activeChannel;
  const [messages, setMessages] = useState<Message[]>([]);
  // Kanalda daha eski mesaj var mı (ilk açılışta son MESSAGE_PAGE mesaj gelir, gerisi istenince)
  const [hasOlder, setHasOlder] = useState(false);
  const [loadingOlder, setLoadingOlder] = useState(false);
  const [olderError, setOlderError] = useState('');
  // Eski mesajlar üste eklenince okunan yer kaymasın: eklemeden önceki kaydırma durumu
  const keepScrollRef = useRef<{ height: number; top: number } | null>(null);
  const [newMessage, setNewMessage] = useState('');
  const [loading, setLoading] = useState(true);
  const [needsPassword, setNeedsPassword] = useState(false);
  const [password, setPassword] = useState('');
  const [joinError, setJoinError] = useState('');
  const [connection, setConnection] = useState<signalR.HubConnection | null>(null);
  const [isSidebarOpen, setIsSidebarOpen] = useState(false);


  const [needsLogin, setNeedsLogin] = useState(false);
  const [pendingFile, setPendingFile] = useState<File | null>(null);
  const [sendError, setSendError] = useState('');
  // Açık bağlantıdayken bu kanala erişim kalktıysa (kanaldan çıkarıldın, kanal gizlendi/silindi, obadan ayrıldın)
  const [accessNotice, setAccessNotice] = useState('');
  const [viewer, setViewer] = useState<{ messageId: number; file: ObaFile } | null>(null);
  const [showFiles, setShowFiles] = useState(false);
  const [dragOver, setDragOver] = useState(false);
  const [obaName, setObaName] = useState<string | null>(null);
  const [obaOwner, setObaOwner] = useState<string | null>(null);
  const [obaImages, setObaImages] = useState<{ imagePath: string | null; bannerPath: string | null }>({ imagePath: null, bannerPath: null });
  const [showImages, setShowImages] = useState(false);
  const [showInviteUser, setShowInviteUser] = useState(false);
  // Açık obada okumak serbest, yazmak üyelik ister ("Katıl")
  const [isMember, setIsMember] = useState(false);
  const [joining, setJoining] = useState(false);
  const [confirmLeave, setConfirmLeave] = useState(false);
  const [showInvite, setShowInvite] = useState(false);
  const [showRoles, setShowRoles] = useState(false);
  // "Mesajları yönet" rolü: başkalarının mesajlarını silebilir
  const [canModerate, setCanModerate] = useState(false);
  const navigate = useNavigate();
  const [toDelete, setToDelete] = useState<Message | null>(null);
  const report = useReport();
  const [, setSearchParams] = useSearchParams();
  // Kanal formu: yeni kanal (bölümüyle) ya da düzenlenen kanal
  const [channelForm, setChannelForm] = useState<{ category?: string; channel?: ChannelDetail } | null>(null);
  const [channelInfo, setChannelInfo] = useState<ChannelDetail | null>(null);
  const [channelToDelete, setChannelToDelete] = useState<Channel | null>(null);

  const fileInputRef = useRef<HTMLInputElement>(null);
  const messagesBoxRef = useRef<HTMLDivElement>(null);
  const scrolledChannelRef = useRef<number | null>(null);

  // Setup SignalR connection
  // Misafirler de bağlanır: açık obaları canlı olarak (salt okunur) izleyebilirler.
  useEffect(() => {
    const newConnection = new signalR.HubConnectionBuilder()
      // Gizli obaların kanalları için kimlik oturum çerezinden gelir
      .withUrl(`${API_URL}/chathub`, hubOptions)
      .withAutomaticReconnect()
      .build();

    setConnection(newConnection);
    return () => {
      setIsConnected(false);
      newConnection.stop().catch(() => {});
    };
    // Hub kimlik istemiyor; giriş/çıkışta yeniden bağlanmaya gerek yok
  }, []);

  const [isConnected, setIsConnected] = useState(false);

  // Connect and subscribe to messages
  useEffect(() => {
    if (!connection) return;
    let active = true;

    const onMessageDeleted = (messageId: number) => {
      setMessages(prev => prev.filter(m => m.id !== messageId));
    };
    const onReceiveMessage = (message: Message) => {
      // Yalnızca açık kanalın mesajı (kanal değiştirirken eski kanaldan gelen yayın karışmasın)
      if (message.channelId !== undefined && message.channelId !== activeChannelRef.current?.id) return;
      setMessages(prev => {
        if (prev.some(m => m.id === message.id)) return prev;
        return [...prev, message];
      });
    };
    const onAccessRevoked = (channelId: number) => {
      if (activeChannelRef.current?.id !== channelId) return;
      setMessages([]);
      setActiveChannel(null);
      setAccessNotice('Bu kanala erişimin kalktı.');
      fetchChannelsRef.current();
    };

    connection.on('MessageDeleted', onMessageDeleted);
    connection.on('ReceiveMessage', onReceiveMessage);
    connection.on('KanalErisimiKalkti', onAccessRevoked);
    connection.onreconnecting(() => { if (active) setIsConnected(false); });
    connection.onreconnected(() => {
      if (!active) return;
      setIsConnected(true);
      const ch = activeChannelRef.current;
      if (ch) {
        connection.invoke('JoinChannel', ch.id.toString()).catch(() => {});
      }
    });
    connection.onclose(() => { if (active) setIsConnected(false); });

    connection.start()
      .then(() => { if (active) setIsConnected(true); })
      .catch(() => { if (active) setIsConnected(false); });

    return () => {
      active = false;
      connection.off('MessageDeleted', onMessageDeleted);
      connection.off('ReceiveMessage', onReceiveMessage);
      connection.off('KanalErisimiKalkti', onAccessRevoked);
    };
  }, [connection]);

  // Join channel group when activeChannel changes OR when connection establishes
  useEffect(() => {
    if (activeChannel) setAccessNotice('');
    if (isConnected && connection && activeChannel) {
      connection.invoke('JoinChannel', activeChannel.id.toString())
        .catch(() => {});

      return () => {
        // Bağlantı zaten kapandıysa (çıkış, sayfadan ayrılma) ayrılma çağrısı gereksiz
        if (connection.state !== signalR.HubConnectionState.Connected) return;
        connection.invoke('LeaveChannel', activeChannel.id.toString())
          .catch(err => console.error(err));
      };
    }
  }, [isConnected, connection, activeChannel]);


  useEffect(() => {
    fetchChannels();
    void loadMyPerms();
  }, [id, user?.id]);

  // Başlıkta göstermek için obanın adı ve kişinin üyeliği (liste herkese açık)
  useEffect(() => {
    let cancelled = false;
    api<Oba[]>('/api/obalar')
      .then((list) => {
        const oba = list.find((o) => String(o.id) === id);
        if (cancelled) return;
        setObaName(oba?.name ?? null);
        setObaOwner(oba?.owner ?? null);
        setObaImages({ imagePath: oba?.imagePath ?? null, bannerPath: oba?.bannerPath ?? null });
        setIsMember(!!oba?.isMember);
      })
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, [id, user?.id]);

  const joinPublic = async () => {
    setJoining(true);
    try {
      await api(`/api/obalar/${id}/join`, { method: 'POST', body: JSON.stringify({}) });
      setIsMember(true);
    } catch (err) {
      setSendError(err instanceof Error ? err.message : 'Katılılamadı.');
    } finally {
      setJoining(false);
    }
  };

  useEffect(() => {
    if (activeChannel) {
      fetchMessages();
      // Simple polling for new messages every 3 seconds


    }
  }, [activeChannel]);

  // Yeni mesajda listenin sonuna in. Yalnızca mesaj kutusu kayar; scrollIntoView
  // bütün sayfayı da kaydırıyordu (kanala tıklayınca sayfa en alta iniyordu).
  useEffect(() => {
    const box = messagesBoxRef.current;
    if (!box || !activeChannel) return;
    // Üste eski mesajlar eklendiyse: en alta inme, okunan mesaj yerinde kalsın
    const keep = keepScrollRef.current;
    if (keep) {
      keepScrollRef.current = null;
      box.scrollTop = box.scrollHeight - keep.height + keep.top;
      return;
    }
    const sameChannel = scrolledChannelRef.current === activeChannel.id;
    scrolledChannelRef.current = activeChannel.id;
    box.scrollTo({ top: box.scrollHeight, behavior: sameChannel ? 'smooth' : 'auto' });
  }, [messages, activeChannel]);

  // Gizli kanalın kişileri başlıkta gösterilir
  useEffect(() => {
    setChannelInfo(null);
    if (!activeChannel?.isPrivate) return;
    let cancelled = false;
    api<ChannelDetail>(`/api/obachannels/kanal/${activeChannel.id}`)
      .then((d) => !cancelled && setChannelInfo(d))
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, [activeChannel]);

  // Açık oba ve kanal hatırlanır: E-Oba'ya dönünce burası açılsın
  useEffect(() => {
    if (activeChannel) rememberOba(user?.id, Number(id), activeChannel.id);
  }, [activeChannel, id, user?.id]);

  const selectChannel = (channel: Channel) => {
    setActiveChannel(channel);
    setIsSidebarOpen(false);
    // Bağlantıyla paylaşılabilsin; geçmişe yeni kayıt eklemeden
    setSearchParams({ kanal: String(channel.id) }, { replace: true });
  };

  const openEdit = async (channel: Channel) => {
    try {
      const detail = await api<ChannelDetail>(`/api/obachannels/kanal/${channel.id}`);
      setChannelForm({ channel: detail });
    } catch (err) {
      console.error('Kanal bilgisi alınamadı:', err);
    }
  };


  const fetchChannelsRef = useRef<() => void>(() => {});
  const loadMyPerms = async () => {
    if (!id || !user) return setCanModerate(false);
    try {
      const d = await api<ObaRoles>(`/api/obaroller/${id}`);
      const mine = d.members.find((m) => m.userId === user.id);
      setCanModerate(!!mine && d.roles.some((r) => r.manageMessages && mine.roleIds.includes(r.id)));
    } catch {
      setCanModerate(false);
    }
  };

  const fetchChannels = async (selectId?: number) => {
    try {
      const res = await apiFetch(`/api/obachannels/${id}`);

      // Gizli oba + giriş yapılmamış: önce giriş gerekli
      if (res.status === 401) {
        setNeedsLogin(true);
        setLoading(false);
        return;
      }
      setNeedsLogin(false);

      if (res.status === 403) {
        setNeedsPassword(true);
        setLoading(false);
        return;
      }

      // Oba silinmiş: son açılanlardan çıkar, listeye dön
      if (res.status === 404) {
        forgetOba(user?.id, Number(id));
        navigate('/e-oba', { replace: true });
        return;
      }

      if (res.ok) {
        setNeedsPassword(false);
        const data: Channel[] = await res.json();
        setChannels(data);
        // Seçilecek kanal: az önce kaydedilen, bağlantıdaki ?kanal=, bu obada en son açık olan ya da şimdiki; yoksa ilk kanal
        const wanted = selectId ?? (Number(new URLSearchParams(window.location.search).get('kanal')) || lastChannelOf(user?.id, Number(id)));
        setActiveChannel((current) =>
          data.find((c) => c.id === wanted) ?? data.find((c) => c.id === current?.id) ?? data[0] ?? null
        );
      }
    } catch (error) {
      console.error('Kanallar yüklenemedi:', error);
    } finally {
      setLoading(false);
    }
  };
  fetchChannelsRef.current = () => { fetchChannels(); };

  const messagesReqRef = useRef(0);
  const fetchMessages = async () => {
    if (!activeChannel) return;
    const reqId = ++messagesReqRef.current;
    const chId = activeChannel.id;
    setHasOlder(false);
    setOlderError('');
    try {
      const data = await api<Message[]>(`/api/obamessages/${chId}?take=${MESSAGE_PAGE}`);
      if (messagesReqRef.current === reqId && activeChannelRef.current?.id === chId) {
        setMessages(data);
        setHasOlder(data.length === MESSAGE_PAGE);
      }
    } catch (error) {
      if (messagesReqRef.current === reqId) {
        setAccessNotice(error instanceof Error ? error.message : 'Mesajlar yüklenemedi.');
      }
    }
  };

  /** Görünen en eski mesajdan öncekiler; tekrar edenler atılır, kanal değiştiyse sonuç yok sayılır */
  const loadOlder = async () => {
    const ch = activeChannelRef.current;
    const oldest = messages.find((m) => m.id > 0);
    if (!ch || !oldest || loadingOlder) return;
    setLoadingOlder(true);
    setOlderError('');
    try {
      const data = await api<Message[]>(`/api/obamessages/${ch.id}?beforeId=${oldest.id}&take=${MESSAGE_PAGE}`);
      if (activeChannelRef.current?.id !== ch.id) return;
      const box = messagesBoxRef.current;
      if (box) keepScrollRef.current = { height: box.scrollHeight, top: box.scrollTop };
      setMessages((prev) => {
        const seen = new Set(prev.map((m) => m.id));
        return [...data.filter((m) => !seen.has(m.id)), ...prev];
      });
      setHasOlder(data.length === MESSAGE_PAGE);
    } catch (error) {
      if (activeChannelRef.current?.id === ch.id) setOlderError(error instanceof Error ? error.message : 'Eski mesajlar yüklenemedi.');
    } finally {
      setLoadingOlder(false);
    }
  };

  const pickFile = (file: File | undefined | null) => {
    if (!file) return;
    if (file.size > MAX_FILE_SIZE) {
      setSendError(`Dosya en fazla ${formatSize(MAX_FILE_SIZE)} olabilir.`);
      return;
    }
    setSendError('');
    setPendingFile(file);
  };

  const handleSendMessage = async (e: React.FormEvent) => {
    e.preventDefault();
    const currentText = newMessage.trim();
    const currentFile = pendingFile;
    if ((!currentText && !currentFile) || !activeChannel || !user) return;

    setNewMessage('');
    setPendingFile(null);
    setSendError('');

    // Ekrana aninda yansit
    const tempId = -Math.floor(Math.random() * 1000000);
    const optimisticMessage: Message = {
      id: tempId,
      content: currentText,
      createdAt: new Date().toISOString(),
      user: {
        id: user.id,
        username: user.username
      },
      file: currentFile
        ? { name: currentFile.name, size: currentFile.size, contentType: currentFile.type }
        : null,
      uploading: !!currentFile
    };

    setMessages(prev => [...prev, optimisticMessage]);

    // Gonderim basarisiz olursa yazilani ve secilen dosyayi geri koy
    const rollback = (reason: string) => {
      setMessages(prev => prev.filter(m => m.id !== tempId));
      setNewMessage(currentText);
      setPendingFile(currentFile);
      setSendError(reason);
    };

    try {
      let res: Response;
      if (currentFile) {
        const form = new FormData();
        form.append('file', currentFile);
        if (currentText) form.append('content', currentText);
        res = await apiFetch(`/api/obamessages/${activeChannel.id}/file`, { method: 'POST', body: form });
      } else {
        res = await apiFetch(`/api/obamessages/${activeChannel.id}`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ content: currentText })
        });
      }

      if (res.ok) {
        const msg: Message = await res.json();
        // Gercegiyle degistir (SignalR yayini daha once ulastiysa kopyasini at)
        setMessages(prev => prev.filter(m => m.id !== msg.id).map(m => m.id === tempId ? msg : m));
      } else {
        const body = await res.json().catch(() => null);
        rollback(
          body?.message ??
          (res.status === 429 ? 'Çok hızlı gönderiyorsunuz, biraz bekleyin.'
            : res.status === 413 ? `Dosya en fazla ${formatSize(MAX_FILE_SIZE)} olabilir.`
            : 'Mesaj gönderilemedi.')
        );
      }
    } catch (error) {
      console.error('Hata:', error);
      rollback('Sunucuya ulaşılamadı.');
    }
  };

  const sharedFiles = messages.filter(m => m.file && !m.uploading).slice().reverse();

  const handleJoin = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!password.trim()) return;
    setJoinError('');
    try {
      await api(`/api/obalar/${id}/join`, { method: 'POST', body: JSON.stringify({ password }) });
      setPassword('');
      setNeedsPassword(false);
      setIsMember(true);
      setLoading(true);
      fetchChannels();
    } catch (err) {
      setJoinError(err instanceof Error ? err.message : 'Bir hata oluştu.');
    }
  };

  // Kanalları kategoriye göre grupla (sunucudaki sırayı koru)
  const channelGroups = channels.reduce((acc, ch) => {
    (acc[ch.category] ??= []).push(ch);
    return acc;
  }, {} as Record<string, Channel[]>);
  // Yeni kanal var olan bölümlerden birine ya da yeni bir bölüme eklenir
  const textCategories = Object.keys(channelGroups);

  // Aynı kişinin 5 dakika içindeki ardışık mesajları tek başlık altında toplanır
  const startsGroup = (idx: number) => {
    if (idx === 0) return true;
    const prev = messages[idx - 1];
    const cur = messages[idx];
    return prev.user.id !== cur.user.id ||
      new Date(cur.createdAt).getTime() - new Date(prev.createdAt).getTime() > 5 * 60 * 1000;
  };

  // Sayfa iskeleti (MainLayout) obayı üst menünün altındaki alanın tamamına yayar; burada yalnızca o alanı doldururuz
  const shell = 'h-full';

  if (loading) {
    return (
      <div className={`${shell} flex overflow-hidden`} role="status" aria-label="Yükleniyor">
        <div className="hidden md:block w-64 lg:w-72 border-r border-levha-cizgi p-4 space-y-3">
          <Skeleton className="h-5 w-32" />
          <Skeleton className="h-4 w-40" />
          <Skeleton className="h-4 w-36" />
        </div>
        <div className="flex-1 p-6 space-y-5">
          <Skeleton className="h-5 w-40" />
          <Skeleton className="h-4 w-full max-w-md" />
          <Skeleton className="h-4 w-2/3 max-w-sm" />
        </div>
      </div>
    );
  }

  if (needsLogin || needsPassword) {
    return (
      <div className={`${shell} flex items-center justify-center px-4`}>
        <div className="w-full max-w-sm kart p-6">
          <Lock className="w-6 h-6 mb-4 text-tebesir-silik" strokeWidth={1.75} aria-hidden="true" />
          <h1 className="font-display font-bold text-lg text-tebesir">{obaName ?? 'Gizli oba'}</h1>
          {needsLogin ? (
            <>
              <p className="mt-1 text-sm text-tebesir-soluk">Bu oba gizli. İçeriği görmek için önce giriş yap.</p>
              <Link to="/auth" state={{ from: `/e-oba/${id}` }} className="btn-ana w-full mt-6">Giriş yap</Link>
            </>
          ) : (
            <>
              <p className="mt-1 text-sm text-tebesir-soluk">Bu obaya katılmak için kurucunun paylaştığı şifre gerekiyor.</p>
              <form onSubmit={handleJoin} className="mt-6 space-y-4">
                <Field id="oba-katil-sifre" label="Katılım şifresi" error={joinError || undefined}>
                  <input
                    id="oba-katil-sifre"
                    type="password"
                    autoFocus
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    className="girdi"
                  />
                </Field>
                <button type="submit" disabled={!password.trim()} className="btn-ana w-full">Obaya katıl</button>
              </form>
            </>
          )}
          <Link to="/e-oba" className="btn-sade w-full mt-3">Obalara dön</Link>
        </div>
      </div>
    );
  }

  return (
    <div className={`${shell} flex overflow-hidden relative`}>

      {/* Mobilde kanal listesi açıkken arka plan */}
      {isSidebarOpen && (
        <div className="absolute inset-0 bg-black/60 z-30 md:hidden" onClick={() => setIsSidebarOpen(false)} aria-hidden="true" />
      )}

      {/* KANALLAR */}
      <aside
        className={`absolute inset-y-0 left-0 z-40 w-72 md:w-64 lg:w-72 bg-levha-yuzey md:bg-levha-koyu/60 border-r border-levha-cizgi flex flex-col shrink-0 transition-transform md:relative md:translate-x-0 ${
          isSidebarOpen ? 'translate-x-0' : '-translate-x-full'
        }`}
        aria-label="Kanallar"
      >
        <div className="h-14 flex items-center gap-2 px-3 border-b border-levha-cizgi shrink-0">
          <Link to="/e-oba" className="p-1.5 rounded-md text-tebesir-silik hover:text-tebesir hover:bg-levha-yuzey transition-colors" aria-label="Obalara dön">
            <ChevronLeft className="w-4 h-4" />
          </Link>
          {obaImages.imagePath && <Avatar name={obaName ?? 'Oba'} size="sm" photo={obaImages.imagePath} />}
          <h1 className="flex-1 min-w-0 text-sm font-semibold text-tebesir truncate">{obaName ?? 'Oba'}</h1>
          {isMember && user && user.username !== obaOwner && (
            <ItemMenu label="Oba seçenekleri" actions={[
              { label: 'Roller ve üyeler', icon: Users, onSelect: () => setShowRoles(true) },
              { label: 'Obadan ayrıl', icon: LogOut, danger: true, onSelect: () => setConfirmLeave(true) },
            ]} />
          )}
          {user && obaOwner && user.username === obaOwner && (
            <ItemMenu label="Oba seçenekleri" actions={[
              { label: 'Davet bağlantısı', icon: Link2, onSelect: () => setShowInvite(true) },
              { label: 'Kullanıcı adıyla davet et', icon: UserPlus, onSelect: () => setShowInviteUser(true) },
              { label: 'Oba görselleri', icon: ImageIcon, onSelect: () => setShowImages(true) },
              { label: 'Roller ve üyeler', icon: Users, onSelect: () => setShowRoles(true) },
            ]} />
          )}
          <button onClick={() => setIsSidebarOpen(false)} className="md:hidden p-1.5 rounded-md text-tebesir-silik hover:text-tebesir" aria-label="Kanal listesini kapat">
            <X className="w-4 h-4" />
          </button>
        </div>

        <nav className="flex-1 overflow-y-auto p-2 space-y-5">
          {Object.entries(channelGroups).map(([category, list]) => (
            <div key={category}>
              <div className="group/bolum flex items-center justify-between px-2 mb-1">
                <p className="etiket">{categoryLabel(category)}</p>
                {user && isMember && textCategories.includes(category) && (
                  <button
                    type="button"
                    onClick={() => setChannelForm({ category })}
                    className="p-0.5 rounded text-tebesir-silik hover:text-tebesir md:opacity-0 md:group-hover/bolum:opacity-100 focus:opacity-100 transition-opacity"
                    aria-label={`${categoryLabel(category)} bölümüne kanal ekle`}
                    title="Kanal ekle"
                  >
                    <Plus className="w-4 h-4" />
                  </button>
                )}
              </div>
              <ul className="space-y-0.5">
                {[...list].sort((a, b) => (a.desk ?? '').localeCompare(b.desk ?? '', 'tr')).map((channel, i, sorted) => {
                  const active = activeChannel?.id === channel.id;
                  const Icon = channelIcon(channel);
                  // Masa başlığı: masanın ilk kanalından önce
                  const deskStarts = !!channel.desk && channel.desk !== sorted[i - 1]?.desk;
                  return (
                    <li key={channel.id} className={channel.desk ? 'pl-3' : ''}>
                      {deskStarts && <p className="-ml-1 mt-2 mb-0.5 px-2 text-xs font-medium text-tebesir-silik truncate">{channel.desk}</p>}
                      <button
                        onClick={() => selectChannel(channel)}
                        aria-current={active ? 'page' : undefined}
                        className={`w-full flex items-center gap-2 h-8 px-2 rounded-md text-sm text-left transition-colors ${
                          active ? 'bg-levha-yuzey text-tebesir font-medium md:bg-levha-yuzey' : 'text-tebesir-soluk hover:bg-levha-yuzey/60 hover:text-tebesir'
                        }`}
                      >
                        <Icon className={`w-4 h-4 shrink-0 ${active ? 'text-isaret' : 'text-tebesir-silik'}`} aria-hidden="true" />
                        <span className="truncate">{channel.name}</span>
                      </button>
                    </li>
                  );
                })}
              </ul>
            </div>
          ))}
          {user && isMember && (
            <button
              type="button"
              onClick={() => setChannelForm({})}
              className="w-full flex items-center gap-2 h-8 px-2 rounded-md text-sm text-tebesir-silik hover:bg-levha-yuzey/60 hover:text-tebesir transition-colors"
            >
              <Plus className="w-4 h-4" aria-hidden="true" />
              Kanal ekle
            </button>
          )}
        </nav>

        {user && (
          <div className="h-14 flex items-center gap-2.5 px-3 border-t border-levha-cizgi shrink-0">
            <Avatar name={user.username} size="sm" photo={user.avatarUrl} />
            <span className="min-w-0">
              <span className="block text-sm font-medium text-tebesir truncate">{user.username}</span>
              <span className="block text-xs text-tebesir-silik">{isConnected ? 'Bağlı' : 'Bağlanıyor…'}</span>
            </span>
          </div>
        )}
      </aside>

      {/* SOHBET */}
      <section
        className="flex-1 min-w-0 flex flex-col relative"
        aria-label={`#${activeChannel?.name ?? 'kanal'}`}
        onDragOver={(e) => {
          if (!user || activeChannel?.type !== 'text' || !e.dataTransfer.types.includes('Files')) return;
          e.preventDefault();
          setDragOver(true);
        }}
        onDragLeave={(e) => {
          if (!e.currentTarget.contains(e.relatedTarget as Node)) setDragOver(false);
        }}
        onDrop={(e) => {
          if (!user || activeChannel?.type !== 'text') return;
          e.preventDefault();
          setDragOver(false);
          pickFile(e.dataTransfer.files[0]);
        }}
      >
        {dragOver && (
          <div className="absolute inset-2 z-30 rounded-lg border-2 border-dashed border-isaret bg-levha/90 flex items-center justify-center pointer-events-none">
            <span className="text-base font-medium text-tebesir">Dosyayı göndermek için bırak</span>
          </div>
        )}

        {/* Kanal başlığı */}
        <header className="h-14 flex items-center gap-2 px-3 sm:px-4 border-b border-levha-cizgi shrink-0">
          <button onClick={() => setIsSidebarOpen(true)} className="md:hidden p-1.5 rounded-md text-tebesir-silik hover:text-tebesir" aria-label="Kanal listesini aç">
            <Menu className="w-4 h-4" />
          </button>
          {activeChannel?.isPrivate && activeChannel.type === 'text' ? (
            <Lock className="w-4 h-4 text-tebesir-silik shrink-0" aria-label="Gizli kanal" />
          ) : (
            (() => {
              const Icon = activeChannel ? channelIcon(activeChannel) : Hash;
              return <Icon className="w-4 h-4 text-tebesir-silik shrink-0" aria-hidden="true" />;
            })()
          )}
          {activeChannel?.isPrivate && activeChannel.type !== 'text' && <Lock className="w-3.5 h-3.5 text-tebesir-silik shrink-0" aria-label="Gizli kanal" />}
          <h2 className="min-w-0 text-base font-semibold text-tebesir truncate">{activeChannel?.name ?? 'Kanal'}</h2>
          <span className="flex-1 min-w-0 truncate text-xs text-tebesir-silik">
            {channelInfo && (
              <span title={channelInfo.members.map((m) => m.username).join(', ')}>
                {channelInfo.members.length} kişi<span className="hidden sm:inline"> · {channelInfo.members.slice(0, 4).map((m) => m.username).join(', ')}
                {channelInfo.members.length > 4 && ` +${channelInfo.members.length - 4}`}</span>
              </span>
            )}
          </span>
          {activeChannel?.canManage && (
            <ItemMenu
              label="Kanal seçenekleri"
              actions={[
                { label: activeChannel.isPrivate ? 'Kanalı ve kişileri düzenle' : 'Kanalı düzenle', icon: Pencil, onSelect: () => openEdit(activeChannel) },
                { label: 'Kanalı sil', icon: Trash2, danger: true, onSelect: () => setChannelToDelete(activeChannel) },
              ]}
            />
          )}
          {activeChannel?.type === 'text' && <button
            type="button"
            onClick={() => setShowFiles((v) => !v)}
            aria-pressed={showFiles}
            className={`btn-sade h-8 ${showFiles ? 'bg-levha-yuzey text-tebesir' : ''}`}
          >
            <FolderOpen className="w-4 h-4" aria-hidden="true" />
            <span className="hidden sm:inline">Dosyalar</span>
            {sharedFiles.length > 0 && <span className="veri">{sharedFiles.length}</span>}
          </button>}
        </header>

        {activeChannel && activeChannel.type !== 'text' ? (
          <>
            {activeChannel.type === 'duyuru' && <DuyuruKanali key={activeChannel.id} channelId={activeChannel.id} connection={connection} />}
            {activeChannel.type === 'pano' && <PanoKanali key={activeChannel.id} channelId={activeChannel.id} obaId={id!} connection={connection} />}
            {activeChannel.type === 'tablo' && <TabloKanali key={activeChannel.id} channelId={activeChannel.id} connection={connection} />}
            {activeChannel.type === 'etkinlik' && <EtkinlikKanali key={activeChannel.id} channelId={activeChannel.id} connection={connection} />}
            {activeChannel.type === 'atolye' && <AtolyeKanali key={activeChannel.id} channelId={activeChannel.id} connection={connection} />}
            {user && !isMember && activeChannel.type !== 'duyuru' && (
              <div className="px-3 sm:px-4 pb-3 sm:pb-4 shrink-0">
                <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-levha-cizgi px-4 py-3">
                  <p className="text-sm text-tebesir-soluk">Okumak serbest. Eklemek ve düzenlemek için obaya katıl.</p>
                  {sendError && <p className="w-full text-sm text-hata" role="alert">{sendError}</p>}
                  <button type="button" onClick={joinPublic} disabled={joining} className="btn-ana">{joining ? 'Katılıyor…' : 'Obaya katıl'}</button>
                </div>
              </div>
            )}
          </>
        ) : (
        <>
        {/* Mesajlar */}
        <div ref={messagesBoxRef} className="flex-1 overflow-y-auto px-3 sm:px-4 py-4">
          {accessNotice && (
            <p className="mb-3 rounded-md border border-hata/40 bg-hata/10 px-3 py-2 text-sm text-hata" role="alert">{accessNotice}</p>
          )}
          {messages.length === 0 ? (
            <div className="h-full flex flex-col items-center justify-center text-center px-6">
              <MessageSquare className="w-6 h-6 mb-3 text-tebesir-silik" strokeWidth={1.5} aria-hidden="true" />
              <p className="text-base font-medium text-tebesir">#{activeChannel?.name} kanalının başı</p>
              <p className="mt-1 text-sm text-tebesir-soluk">Henüz mesaj yok. Bir not, soru ya da dosya paylaşarak başlat.</p>
            </div>
          ) : (
            <>
            {(hasOlder || olderError) && (
              <div className="mb-3 flex flex-col items-center gap-1">
                <button type="button" className="btn-ikincil" onClick={loadOlder} disabled={loadingOlder}>
                  {loadingOlder ? 'Yükleniyor…' : 'Daha eski mesajlar'}
                </button>
                {olderError && <p className="text-xs text-hata" role="alert">{olderError}</p>}
              </div>
            )}
            <ol className="space-y-0.5">
              {messages.map((msg, idx) => {
                const first = startsGroup(idx);
                const canDelete = !!user && msg.id > 0 && (user.id === msg.user.id || user.username === obaOwner || !!user.isAdmin || canModerate);
                return (
                  <li key={msg.id} className={`group relative flex gap-3 px-2 py-1 rounded-md hover:bg-levha-yuzey/50 ${first && idx > 0 ? 'mt-3' : ''}`}>
                    <span className="absolute right-2 top-1 flex items-center gap-0.5 opacity-100 sm:opacity-0 sm:group-hover:opacity-100 focus-within:opacity-100 transition-opacity">
                      {!!user && msg.id > 0 && user.id !== msg.user.id && (
                        <button
                          type="button"
                          onClick={() => report('obamessage', msg.id, `${msg.user.username} adlı kişinin mesajı`)}
                          className="p-1.5 rounded-md text-tebesir-silik hover:text-tebesir hover:bg-levha"
                          aria-label="Mesajı bildir"
                          title="Bildir"
                        >
                          <Flag className="w-4 h-4" />
                        </button>
                      )}
                      {canDelete && (
                        <button
                          type="button"
                          onClick={() => setToDelete(msg)}
                          className="p-1.5 rounded-md text-tebesir-silik hover:text-hata hover:bg-levha"
                          aria-label="Mesajı sil"
                        >
                          <Trash2 className="w-4 h-4" />
                        </button>
                      )}
                    </span>
                    <div className="w-8 shrink-0">
                      {first ? (
                        <Avatar name={msg.user.username} size="sm" photo={msg.user.avatarUrl} />
                      ) : (
                        <time dateTime={msg.createdAt} className="hidden group-hover:block pt-0.5 text-right veri">
                          {new Date(msg.createdAt).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' })}
                        </time>
                      )}
                    </div>
                    <div className="min-w-0 flex-1">
                      {first && (
                        <div className="flex items-baseline gap-2">
                          <UserLink username={msg.user.username} className={`text-sm font-semibold ${user?.id === msg.user.id ? 'text-isaret' : 'text-tebesir'}`} />
                          {msg.user.role && <RoleTag name={msg.user.role.name} color={msg.user.role.color} />}
                          <time dateTime={msg.createdAt} title={fullDate(msg.createdAt)} className="text-xs text-tebesir-silik">
                            {new Date(msg.createdAt).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' })}
                          </time>
                        </div>
                      )}
                      {msg.content && (
                        <p className={`text-base leading-relaxed whitespace-pre-wrap break-words ${msg.id < 0 ? 'text-tebesir-silik' : 'text-tebesir'}`}>
                          {msg.content}
                        </p>
                      )}
                      {msg.file && (
                        <div className="mt-1.5">
                          <Attachment
                            messageId={msg.id}
                            file={msg.file}
                            uploading={msg.uploading}
                            onOpen={() => setViewer({ messageId: msg.id, file: msg.file! })}
                          />
                        </div>
                      )}
                    </div>
                  </li>
                );
              })}
            </ol>
            </>
          )}
        </div>

        {/* Yazma alanı */}
        <div className="px-3 sm:px-4 pb-3 sm:pb-4 shrink-0">
          {user && !isMember ? (
            <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-levha-cizgi px-4 py-3">
              <p className="text-sm text-tebesir-soluk">Okumak serbest. Mesaj ve dosya göndermek için obaya katıl.</p>
              {sendError && <p className="w-full text-sm text-hata" role="alert">{sendError}</p>}
              <button type="button" onClick={joinPublic} disabled={joining} className="btn-ana">{joining ? 'Katılıyor…' : 'Obaya katıl'}</button>
            </div>
          ) : user ? (
            <form onSubmit={handleSendMessage}>
              {sendError && <p className="mb-2 text-sm text-hata" role="alert">{sendError}</p>}
              <div className="rounded-lg border border-levha-cizgi bg-levha-koyu focus-within:border-tebesir-silik transition-colors">
                {pendingFile && (
                  <div className="flex items-center gap-2 mx-2 mt-2 px-2.5 py-2 rounded-md bg-levha-yuzey">
                    <Paperclip className="w-4 h-4 shrink-0 text-tebesir-silik" aria-hidden="true" />
                    <span className="min-w-0 flex-1 text-sm text-tebesir truncate">{pendingFile.name}</span>
                    <span className="veri shrink-0">{formatSize(pendingFile.size)}</span>
                    <button type="button" onClick={() => setPendingFile(null)} className="p-1 text-tebesir-silik hover:text-tebesir" aria-label="Dosyayı kaldır">
                      <X className="w-4 h-4" />
                    </button>
                  </div>
                )}
                <div className="flex items-center gap-1 p-1.5">
                  <input
                    ref={fileInputRef}
                    type="file"
                    className="hidden"
                    onChange={(e) => {
                      pickFile(e.target.files?.[0]);
                      e.target.value = ''; // aynı dosya tekrar seçilebilsin
                    }}
                  />
                  <button
                    type="button"
                    onClick={() => fileInputRef.current?.click()}
                    className="p-2 rounded-md text-tebesir-silik hover:text-tebesir hover:bg-levha-yuzey transition-colors"
                    title={`Dosya ekle (en fazla ${formatSize(MAX_FILE_SIZE)})`}
                    aria-label="Dosya ekle"
                  >
                    <Paperclip className="w-4 h-4" />
                  </button>
                  <label htmlFor="mesaj" className="sr-only">Mesaj</label>
                  <input
                    id="mesaj"
                    type="text"
                    value={newMessage}
                    onChange={(e) => setNewMessage(e.target.value)}
                    maxLength={2000}
                    autoComplete="off"
                    placeholder={pendingFile ? 'Dosyaya not ekle (isteğe bağlı)' : `#${activeChannel?.name ?? 'kanal'} kanalına yaz`}
                    className="flex-1 min-w-0 h-9 bg-transparent px-1 text-base text-tebesir placeholder:text-tebesir-silik focus:outline-none"
                  />
                  <button
                    type="submit"
                    disabled={!newMessage.trim() && !pendingFile}
                    className="p-2 rounded-md text-isaret hover:bg-levha-yuzey disabled:text-tebesir-silik disabled:hover:bg-transparent transition-colors"
                    aria-label="Gönder"
                  >
                    <Send className="w-4 h-4" />
                  </button>
                </div>
              </div>
            </form>
          ) : (
            <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-levha-cizgi px-4 py-3">
              <p className="text-sm text-tebesir-soluk">Okumak serbest; mesaj ve dosya göndermek için giriş yap.</p>
              <Link to="/auth" state={{ from: `/e-oba/${id}` }} className="btn-ikincil">Giriş yap</Link>
            </div>
          )}
        </div>

        {/* Paylaşılan dosyalar */}
        {showFiles && (
          <div className="absolute inset-y-0 right-0 z-20 w-full sm:w-80 bg-levha-yuzey border-l border-levha-cizgi flex flex-col">
            <div className="h-14 flex items-center justify-between px-4 border-b border-levha-cizgi shrink-0">
              <h3 className="text-sm font-semibold text-tebesir">Paylaşılan dosyalar</h3>
              <button type="button" onClick={() => setShowFiles(false)} className="p-1.5 rounded-md text-tebesir-silik hover:text-tebesir" aria-label="Paneli kapat">
                <X className="w-4 h-4" />
              </button>
            </div>
            <div className="flex-1 overflow-y-auto p-2">
              {sharedFiles.length === 0 ? (
                <p className="px-3 py-8 text-sm text-center text-tebesir-silik">Bu kanalda henüz dosya paylaşılmadı.</p>
              ) : (
                <ul className="space-y-0.5">
                  {sharedFiles.map((m) => (
                    <li key={m.id}>
                      <button
                        type="button"
                        onClick={() =>
                          canPreview(m.file!)
                            ? setViewer({ messageId: m.id, file: m.file! })
                            : downloadObaFile(m.id, m.file!.name).catch((err) => console.error(err))
                        }
                        className="w-full flex items-center gap-3 px-2 py-2 rounded-md text-left hover:bg-levha transition-colors"
                      >
                        <FileTypeIcon file={m.file!} className="w-4 h-4 shrink-0 text-tebesir-silik" />
                        <span className="min-w-0">
                          <span className="block text-sm text-tebesir truncate">{m.file!.name}</span>
                          <span className="block text-xs text-tebesir-silik truncate">
                            {m.user.username} · {formatSize(m.file!.size)} · {new Date(m.createdAt).toLocaleDateString('tr-TR')}
                          </span>
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          </div>
        )}
        </>
        )}
      </section>

      {toDelete && (
        <ConfirmDialog
          title="Mesaj silinsin mi?"
          confirmLabel="Sil"
          onClose={() => setToDelete(null)}
          onConfirm={async () => {
            await api(`/api/obamessages/message/${toDelete.id}`, { method: 'DELETE' });
            setMessages((prev) => prev.filter((m) => m.id !== toDelete.id));
          }}
        >
          {toDelete.file ? 'Mesaj ve eklenen dosya herkes için silinecek.' : 'Mesaj herkes için silinecek.'}
        </ConfirmDialog>
      )}

      {showInvite && id && <InviteModal obaId={id} onClose={() => setShowInvite(false)} />}
      {showImages && id && <ObaImagesModal obaId={id} imagePath={obaImages.imagePath} bannerPath={obaImages.bannerPath} onChanged={setObaImages} onClose={() => setShowImages(false)} />}
      {showInviteUser && id && <InviteUserModal obaId={id} onClose={() => setShowInviteUser(false)} />}
      {showRoles && id && <RolesModal obaId={id} onClose={() => setShowRoles(false)} onChanged={() => { void fetchChannels(activeChannel?.id); void loadMyPerms(); }} />}
      {confirmLeave && (
        <ConfirmDialog
          title={`${obaName ?? 'Obadan'} ayrılınsın mı?`}
          confirmLabel="Ayrıl"
          onClose={() => setConfirmLeave(false)}
          onConfirm={async () => {
            await api(`/api/obalar/${id}/leave`, { method: 'POST' });
            forgetOba(user?.id, Number(id));
            navigate('/e-oba');
          }}
        >
          Mesajların obada kalır. Eklendiğin gizli kanallardan da çıkarsın; açık obaya istediğin zaman yeniden katılabilirsin.
        </ConfirmDialog>
      )}

      {channelForm && user && (
        <ChannelFormModal
          obaId={id!}
          userId={user.id}
          categories={textCategories}
          desks={[...new Set(channels.map((c) => c.desk).filter((d): d is string => !!d))]}
          initialCategory={channelForm.category}
          channel={channelForm.channel}
          onClose={() => setChannelForm(null)}
          onSaved={(saved) => {
            setChannelForm(null);
            setSearchParams({ kanal: String(saved.id) }, { replace: true });
            // Düzenlenen kanal açıksa başlık ve kişiler tazelensin
            setActiveChannel((cur) => (cur?.id === saved.id ? { ...saved } : cur));
            fetchChannels(saved.id);
          }}
        />
      )}

      {channelToDelete && (
        <ConfirmDialog
          title={`#${channelToDelete.name} silinsin mi?`}
          confirmLabel="Kanalı sil"
          onClose={() => setChannelToDelete(null)}
          onConfirm={async () => {
            await api(`/api/obachannels/kanal/${channelToDelete.id}`, { method: 'DELETE' });
            setSearchParams({}, { replace: true });
            setActiveChannel(null);
            await fetchChannels();
          }}
        >
          Kanaldaki bütün mesajlar ve paylaşılan dosyalar herkes için silinecek. Bu geri alınamaz.
        </ConfirmDialog>
      )}

      {viewer && (
        <FileViewer messageId={viewer.messageId} file={viewer.file} onClose={() => setViewer(null)} />
      )}
    </div>
  );
}
