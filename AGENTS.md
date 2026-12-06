# AGENTS.md — ortak çalışma kuralları

Bu depoda birden fazla yapay zekâ ajanı çalışıyor: **Claude** (Claude Code) ve **Antigravity**. Bu dosya ikisinin
de uyduğu ortak kurallardır. Her ajan yaptığı değişiklikleri **kendi** günlüğüne yazar:

| Dosya | Kim yazar | Ne var |
|---|---|---|
| `AGENTS.md` | ikisi de (yalnızca kural değişince, kullanıcı onayıyla) | ortak kurallar, ürün yönü, çalışma düzeni |
| `CLAUDE.md` | yalnızca Claude | Claude'un değişiklik günlüğü ve açık işleri |
| `ANTIGRAVITY.md` | yalnızca Antigravity | Antigravity'nin değişiklik günlüğü ve açık işleri |

Kurulum, çalıştırma ve test komutları `README.md`'dedir; burada tekrarlanmaz.

## 1. İşe başlamadan

1. `AGENTS.md`'yi, sonra **öbür ajanın** günlüğünü oku (Claude → `ANTIGRAVITY.md`, Antigravity → `CLAUDE.md`).
   Özellikle "Şu an üzerinde çalışılan" bölümüne bak: orada yazan dosyalara/özelliğe dokunma, önce kullanıcıya sor.
2. `git status` ve `git log --oneline -10` ile depo durumuna bak; öbür ajanın commit'lenmemiş değişikliği
   varsa onları commit'leme, silme, üzerine yazma — kullanıcıya söyle.
3. Başlayacağın işi kendi günlüğündeki "Şu an üzerinde çalışılan" bölümüne bir satırla yaz (dal, dosyalar/alan).

## 2. İş bitince

1. Testleri çalıştır (aşağıdaki "Kurallar"). Çalıştırmadığın testi geçti diye yazma.
2. Commit at. Claude commit mesajına ve PR açıklamasına imza satırı (`Co-Authored-By: Claude`,
   "Generated with Claude Code") **eklemez**; işi kimin yaptığı günlüklerden görülür. Antigravity
   `Agent: Antigravity` satırını yazar.
3. Kendi günlüğüne bir kayıt ekle (biçim aşağıda) ve "Şu an üzerinde çalışılan" satırını kaldır.
4. Öbür ajanın günlüğünü **düzenleme**. Onun işiyle ilgili bir şey fark ettiysen kendi günlüğüne
   "Öbür ajana not" olarak yaz.

### Günlük kaydı biçimi

```markdown
### 2026-12-06 · main · 9d95db4
- **Ne:** kısa açıklama (kullanıcının gördüğü değişiklik)
- **Dosyalar:** değişen başlıca dosyalar/alanlar
- **Migration:** yok | adı ve ne eklediği
- **Test:** ne çalıştı, sonuç (ör. API 145/145, e2e 6/6) ya da "çalıştırılmadı"
- **Açık kalan:** yapılmayan, doğrulanmayan şeyler
```

En yeni kayıt en üstte olur.

## 3. Kurallar (kullanıcının koyduğu, değişmez)

- Production veritabanına bağlanma, canlı veriyi değiştirme ve deployment yapma.
- Gerçek secret, token veya parola kullanma ya da loglama. (Gizli ayarlar `dotnet user-secrets`'tadır, depoya girmez.)
- Migration gerekiyorsa önce etkisini ve SQL'ini açıkla; mevcut veriyi otomatik silme/değiştirme.
  Migration'lar yalnızca ekleme yapar (yeni tablo, boş bırakılabilir sütun, indeks).
- Testleri silme veya gevşetme. Test çalıştırılmadıysa başarılı gösterme.
- Mevcut özellikleri, API sözleşmelerini ve kullanıcı verilerini koru.
- Bir görev tamamlanıp testleri doğrulanmadan sonraki göreve geçme. Her aşamadan önce Git commit oluştur.
- `main`'e push etmek canlıya çıkmak demektir (Vercel ve Render GitHub'daki `main`'i izler): kullanıcı
  açıkça istemeden push etme. Özellik dallarını da sormadan push etme.

Testler: API `dotnet test Karalevha.API.Tests`, istemci `npm run lint` ve `npm run build`,
uçtan uca `npm run e2e` (`karalevha-client` içinde; ayrıntı `README.md`).

## 4. Ürün yönü (2026-12-06)

- Şu an hedef **küçük**: önce kendi üniversitemizdeki maker'lar ve kulüpler KaraLevha'yı kullanıyor mu,
  sipariş ve bitirme projesi işlerinde bizi tercih ediyor mu, onu deniyoruz. Siparişler kulübe gelir;
  kulüp yöneticileri fiyat verir ve durumu ilerletir (`main`'deki Market).
- Büyük plan (şirket ölçeğinde sosyal medya, eski v2.6 sitesinin bütün özellikleri) beklemede. O iş
  `ozellik/eski-site-ozellikleri` dalında hazır altyapı olarak duruyor (GitHub'da da var). **Kullanıcı
  istemedikçe bu dala iş ekleme ve onu `main`'e birleştirme.**

## 5. Kod ve arayüz alışkanlıkları

- Arayüz metinleri, kod yorumları ve kullanıcıya verilen yanıtlar **Türkçe**.
- Slogan, "yapay zekâ kokan" kampanya cümlesi, konu esprisi yazma; düz ve açık metin. Stil yazıyla değil
  tipografi, renk ve dokuyla verilir.
- README'de ve diğer dokümanlarda (`*.md`) emoji kullanma; başlıklar ve metin düz yazılır.
- **Logonun şekline dokunma.** Renk istenirse yalnızca renk değişir.
- İstemcide hazır sınıfları kullan (`kart`, `girdi`, `btn-ana`, `btn-ikincil`, `btn-sade`, `etiket`, `veri`)
  ve `components/ui` bileşenlerini (Modal, Field, Badge, ConfirmDialog, ItemMenu, PageHeader…).
- API'de her yeni uç nokta için `Karalevha.API.Tests` altında gerçek PostgreSQL'e karşı entegrasyon testi yaz.
- Yetki kontrolü sunucuda yapılır; istemcideki gizleme yalnızca görünüm içindir.

## 6. Yerel geliştirme notları

- PostgreSQL yerelde **5433** portunda (`scripts/db-start.ps1`). Testler `karalevha_test`, e2e testleri
  `karalevha_e2e` veritabanını kullanır; geliştirme veritabanı `karalevha`.
- API çalışırken `dotnet build`/`dotnet test` exe kilidi yüzünden düşer: önce API'yi durdur.
- Depo OneDrive içinde: `karalevha-client/dist` yazılırken ara sıra `EPERM` çıkar. Bu kod hatası değildir;
  derlemeyi başka bir çıktı klasörüne (`npx vite build --outDir <geçici klasör>`) alarak doğrula.
