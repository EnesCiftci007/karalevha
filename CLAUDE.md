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
