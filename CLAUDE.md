# CLAUDE.md — Claude'un günlüğü

Ortak kurallar `AGENTS.md`'de; Claude onları her oturumda buradan yükler:

@AGENTS.md

Bu dosyaya **yalnızca Claude** yazar. Antigravity'nin günlüğü `ANTIGRAVITY.md`'dedir; işe başlamadan onu oku,
düzenleme.

## Şu an üzerinde çalışılan

_(yok)_

## Öbür ajana not

_(yok)_

## Değişiklik günlüğü

### 2026-12-11 · ana2 (main'den açıldı, push edilmedi)
- **Ne:** Kullanıcının isteğiyle `ozellik/etkinlikleri-kaldir` ve `deneme/atolye-siparis` tek dalda
  birleştirildi: Etkinlikler arayüzde yok, Market ile Atölye "Atölye" adıyla birleşik ve yalnızca 3B baskı
  siparişi var. Ayrıntılar aşağıdaki iki kayıtta.
- **Dosyalar:** çakışmalar `App.tsx` (importlar), `Gizlilik.tsx`, `README.md` ve bu günlükte çözüldü.
- **Migration:** yok
- **Test:** API 151/151, tsc, lint (hata yok, eski uyarılar), build, e2e 6/6.
- **Açık kalan:** Ekip kararı bekleniyor; `main`'e birleştirilmedi.

### 2026-12-09 · ozellik/etkinlikleri-kaldir (main'den açıldı, birleştirilmedi, push edilmedi)
- **Ne:** Ekip kararıyla Etkinlikler arayüzden kalktı: üst ve alt menü, ana sayfadaki "yaklaşan etkinlik"
  (topluluk nabzı artık yalnızca son paylaşımı gösteriyor), `/etkinlikler` sayfaları ve aramadaki etkinlik
  grubu. `/etkinlikler/...` adresleri (eski bildirimler dahil) ana sayfaya yönleniyor. Veritabanındaki etkinlik
  kayıtları ve `api/etkinlik` uçları kullanıcının isteğiyle yerinde bırakıldı (ileride geri getirilebilir).
- **Dosyalar:** silinenler `pages/Etkinlikler.tsx`, `pages/EtkinlikDetay.tsx`, `components/etkinlik/EventParts.tsx`;
  değişenler `App.tsx`, `Navbar.tsx`, `Footer.tsx`, `MainLayout.tsx`, `pages/Home.tsx`,
  `components/home/CommunityPulse.tsx`, `pages/Ara.tsx`, `pages/Gizlilik.tsx`, `types/index.ts` (`ClubEvent`); `README.md`
- **Migration:** yok
- **Test:** API 147/147 (sunucu değişmedi), tsc, lint (hata yok), build, e2e 6/6. Tarayıcıda menü, ana sayfa,
  `/etkinlikler/4` yönlendirmesi ve yalnızca etkinlik eşleşen aramada "Sonuç bulunamadı" denendi.
- **Açık kalan:** API hâlâ etkinlik açmaya izin veriyor (arayüzde yolu yok). Sunucuda etkinlik bildirimi
  gönderen kod duruyor; arayüzden etkinlik açılamadığı için tetiklenmiyor. `deneme/atolye-siparis` ile aynı menü
  dosyalarına dokunuyor; birleştirirken küçük bir çakışma çıkabilir.

### 2026-12-06 · deneme/atolye-siparis (main'den açıldı, birleştirilmedi, push edilmedi)
- **Ne:** Market ve Atölye tek sayfada birleşti; menüdeki adı "Atölye" (`/atolye`). Sekmeler: "3B baskı
  siparişi", "Ekipman takvimi" (eski Atölye sayfası), "Siparişlerim", yöneticiye "Gelen siparişler". CNC,
  lazer ve PCB siparişi kapandı: sunucu yalnızca `baski` kabul ediyor; eski siparişler adlarıyla görünüyor ve
  yönetici onları ilerletebiliyor. `/market` adresi (eski bildirimler dahil) sorguyla birlikte `/atolye`'ye
  yönleniyor; yeni bildirimler doğrudan `/atolye`'ye gidiyor. Projelerde "Ürettir" yerine "Bastır" var ve yalnızca
  3B dosyalarda (STL, 3MF, OBJ, STEP) çıkıyor. Projelerdeki PCB/Gerber/KiCad görüntüleyiciye dokunulmadı.
  API adresleri (`api/market/...`) aynı kaldı.
- **Dosyalar:** `Models/MarketOrder.cs` (`MarketCatalog`, `NameOf`), `Controllers/MarketController.cs`;
  istemcide `pages/Atolye.tsx` (eski `Market.tsx`), `components/atolye/EkipmanTakvimi.tsx` (eski `pages/Atolye.tsx`),
  `App.tsx`, `Navbar.tsx`, `Footer.tsx`, `MainLayout.tsx`, `ProjectFiles.tsx`, `ProjectModels.tsx`, `Gizlilik.tsx`,
  `Home.tsx`; `README.md`
- **Migration:** yok
- **Test:** API 151/151. Market testleri yeni duruma göre yazıldı: katalog yalnızca `baski`; `cnc`/`lazer`/`pcb`
  siparişi 400; eski lazer siparişi adıyla listeleniyor ve fiyatlanıp onaylanıyor. tsc, lint (hata yok), build,
  e2e 6/6. Tarayıcıda misafir olarak `/market` yönlendirmesi, iki sekme, projedeki "Yazıcı ayır" ve "Bastır"
  bağlantıları denendi.
- **Açık kalan:** Girişli sipariş formu tarayıcıda denenmedi (API testleriyle doğrulandı). Ekipman türlerindeki
  "Lazer kesici" takvimde duruyor (sipariş değil, rezervasyon).

### 2026-12-06 · main · 20cebe4
- **Ne:** `deneme/oba-serit` (sol oba şeridi, sağda çevrimiçi üye paneli) ve `deneme/kirmizi-vurgu`
  (vurgu rengi #cd1919) kullanıcının isteğiyle `main`'e birleştirildi ve pushlandı. Ayrıntılar aşağıdaki
  iki deneme kaydında.
- **Dosyalar:** iki dalın dosyaları; çakışma yalnızca bu günlükte oldu, iki kayıt da korundu.
- **Migration:** `UserLastSeen` — `Users` tablosuna boş bırakılabilir `LastSeenAt` sütunu. API açılışta
  canlı veritabanına kendisi uygular; mevcut veriye dokunmaz.
- **Test:** birleşmiş `main` üzerinde API 147/147, lint (hata yok, eski uyarılar), tsc, build, e2e 6/6.
- **Açık kalan:** Canlıdaki dağıtım (Render/Vercel) izlenmedi. Düğme yazısı kontrastı (~3,5:1) ve
  `hata` renginin vurguya yakınlığı duruyor; kullanıcı şimdilik böyle istedi.

### 2026-12-06 · deneme/oba-serit (deneme dalı, main'e birleştirilmedi)
- **Ne:** Oba ekranının sağına üye paneli: kurucu ve üyeler, çevrimiçi olanlar üstte, çevrimdışılar soluk,
  kurucuda taç. Gizli kanalda yalnızca o kanalı görebilenler listelenir. Kanal başlığındaki kişi simgesiyle
  açılıp kapanır; geniş ekranda (1280px+) sohbetin yanında durur ve tercih hatırlanır, dar ekranda kapalı
  başlar ve sohbetin üstüne açılır. Çevrimiçi durumu: açık sekme bildirim bağlantısı üzerinden dakikada bir
  "Nabiz" gönderir, son 2 dakikada görülen çevrimiçi sayılır (birden fazla API örneğinde de doğru).
  Misafire çevrimiçi bilgisi verilmez.
- **Dosyalar:** `Services/Presence.cs` (yeni), `Hubs/NotificationHub.cs`, `Controllers/ObaChannelsController.cs`
  (`GET api/obachannels/{obaId}/uyeler`), `Models/User.cs`; istemcide `components/oba/MembersPanel.tsx` (yeni),
  `pages/ObaDetay.tsx`, `components/layout/NotificationBell.tsx`
- **Migration:** `UserLastSeen` — `ALTER TABLE "Users" ADD "LastSeenAt" timestamp with time zone NULL;`
  (yalnızca ekleme, mevcut veriye dokunmaz)
- **Test:** API 147/147 (yeni `ObaMemberListTests`), e2e 6/6, tsc, lint (hata yok), build; tarayıcıda geniş
  ve dar ekranda denendi.
- **Açık kalan:** Kullanıcının denemesi bekleniyor. "Boşta" durumu ve üyeye tıklayınca açılan kart yok
  (şimdilik profile gidiyor).

### 2026-12-06 · deneme/oba-serit (deneme dalı, main'e birleştirilmedi)
- **Ne:** Oba ekranının en soluna ince bir şerit: kişinin üyesi olduğu obalar (oba renginde baş harfler),
  tıklayınca o obanın son açık kanalına geçiş; açık oba solda çizgiyle işaretli. Alttaki "+" oba listesine
  (`/e-oba`) gider. Oba değişince içerik baştan kurulur, şerit yerinde kalır. Mobilde şerit gizli.
- **Dosyalar:** `karalevha-client/src/components/oba/ObaRail.tsx` (yeni), `karalevha-client/src/pages/ObaDetay.tsx`
- **Migration:** yok (mevcut `GET /api/obalar` kullanılıyor)
- **Test:** tsc, lint (yeni uyarı yok), build; e2e 6/6; tarayıcıda iki oba arasında geçiş ve geçişten sonra
  mesaj gönderme denendi. API testleri çalıştırılmadı (sunucu değişmedi).
- **Açık kalan:** Kullanıcının denemesi bekleniyor. Mobil görünüm şeritsiz bırakıldı.

### 2026-12-06 · deneme/kirmizi-vurgu (deneme dalı, main'den açıldı, birleştirilmedi)
- **Ne:** Vurgu rengi (`isaret`) neon sarı-yeşilden (#d4ff3d) kırmızıya çekildi (önce #ef4444, kullanıcının isteğiyle sonra #cd1919; üstüne gelince #e03434):
  ana düğmeler, etkin sekme, odak çizgisi, logo rengi, favicon, ana sayfadaki 3B sahne işareti, kod vurgusu.
  Logonun şekline dokunulmadı. #cd1919 üstündeki koyu düğme yazısının kontrastı düşük (~3,5:1); beyaz yazı önerildi.
- **Dosyalar:** `tailwind.config.js`, `src/index.css`, `public/favicon.svg`, `components/home/PrintScene.tsx`,
  `components/kod/CodeBlock.tsx`
- **Migration:** yok
- **Test:** tsc temiz; tarayıcıda ana sayfa ve E-Oba listesine bakıldı. API/e2e çalıştırılmadı (yalnızca renk).
- **Açık kalan:** Hata rengi (`hata`, #f2836f) de kırmızımsı; vurguyla karışabilir. Kullanıcının kararı bekleniyor.

### 2026-12-06 · main · 842645f
- **Ne:** Üst menüden "Ana sayfa" kaldırıldı; ana sayfaya logodan gidiliyor. Atölye ve Etkinlikler yerinde kaldı
  (obalara taşınması konuşuldu, kullanıcı şimdilik istemedi).
- **Dosyalar:** `karalevha-client/src/components/layout/Navbar.tsx`
- **Migration:** yok
- **Test:** tsc ve build temiz, lint'te yeni uyarı yok; tarayıcıda menü kontrol edildi (Akış, Projeler, Market,
  E-Oba, Atölye, Etkinlikler). API/e2e testleri çalıştırılmadı (yalnızca menü dizisi değişti).
- **Açık kalan:** push edilmedi.

### 2026-12-06 · main · 9d95db4
- **Ne:** Atölyede aynı ekipmana aynı anda gelen rezervasyon isteklerinden biri 500 hatası (deadlock)
  alıyordu. Artık ekipman başına kilitle sırayla işleniyor; ikinci istek kimin hangi saati tuttuğunu söyleyen
  409 alıyor.
- **Dosyalar:** `Karalevha.API/Controllers/AtolyeController.cs` (`pg_advisory_xact_lock(7301, ekipmanId)`)
- **Migration:** yok
- **Test:** API 145/145; `ReservationTests` 3 tur üst üste 7/7
- **Açık kalan:** yok

### 2026-12-06 · ozellik/eski-site-ozellikleri · f28e39e (beklemede, `main`'e birleştirilmedi)
- **Ne:** Eski KaraLevha v2.6'nın özellikleri bu dala taşındı: oba kanal türleri (duyuru, görev panosu,
  tablo, etkinlik, atölye odası), direkt mesajlar, akışta görsel/anket/alıntı/kaydetme, profil fotoğrafı,
  oba rolleri ve kanal izinleri, rozetler, mini profil kartı, Market yerine eski 3B Baskı İstasyonu, sade menü.
- **Migration:** birkaç tane, hepsi ekleme (son ikisi `EventWorkshopChannels`, `PrintStation`)
- **Test:** API 197/197, e2e 6/6, lint ve build temiz
- **Açık kalan:** Ürün yönü küçültüldüğü için dal bekletiliyor (`AGENTS.md` §4). Kullanıcı istemedikçe
  dokunulmayacak. Baskı istasyonunun yönetici ekranı tarayıcıda denenmedi, yalnızca API testleriyle doğrulandı.
