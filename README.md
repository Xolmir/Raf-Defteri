# Raf Defteri — Kütüphane Otomasyon Sistemi

**Raf Defteri**, okul projesi olarak geliştirilmiş bir kütüphane otomasyon sistemidir. Üyeler katalogda kitap arayabilir ve ödünçlerini takip edebilir. Görevliler ödünç, iade ve üye işlemlerini yönetebilir.

## Katalog ve yönetim

[Yardım](src/RafDefteri.Web/Views/Support/Help.cshtml) ve [İletişim](src/RafDefteri.Web/Views/Support/Contact.cshtml) sayfalarına alt menüden oturum açmadan erişilebilir. Kütüphanenin e-posta adresini göstermek için web uygulamasında `Library__Email` ortam değişkenini ayarlayın. Adres tanımlanmazsa yalnızca yüz yüze başvuru bilgisi gösterilir. Teknik bildirimler için GitHub bağlantısı herkese açıktır.

![Katalog vitrini](docs/katalog.jpg)

- Aramada başlık, yazar, konu, ISBN veya tam nüsha barkodu kullanın. Örneğin `B-064` ile Dune kaydını açın. [Kitap detayında](docs/kitap.jpg) özeti, yazar bilgisini, rafı ve benzer kitapları inceleyin. Barkoddaki harf, tire ve baştaki sıfırlar kimliğin parçasıdır.
- Yer imi simgesi kitabı geçerli tarayıcıda saklar. Oturum açan kullanıcıların listeleri birbirinden ve misafir listesinden ayrılır. Tarayıcı verileri silinirse liste de silinir.
- [Yönetim paneli](docs/yonetim.jpg) personel, kurallar, yedekler ve denetim kayıtlarına erişim sağlar. Görevli panelinde ödünç ve iade kısayolları, üye ekranında açık ödünçler ve son teslim tarihleri bulunur.
- 50 demo kitabının kapağı yereldir. Yeni kitaplarda başlık ve yazardan yedek kapak oluşturulur. Özel kapak için 2:3 oranlı JPEG dosyasını `wwwroot/images/covers` altına ekleyin ve [eşlemesini](src/RafDefteri.Web/CoverArt.cs) tanımlayın. [Üretim betiği](scripts/generate-covers.py) Python, Pillow ve Noto ile 41 çizimli kapağı yeniden üretir.

[İstekler ve çalışma kaydı](PROMPTS.md) · [Roller ve iş akışları](.agent)

## Kitap özeti ve taşınabilir arama

Görevli veya yönetici olarak **Kitaplar → kitap detayı → Özet oluştur** yolunu izleyin. Yeni kitapta önce kitabı ve yazarını kaydedin. **Ara ve özet oluştur** ile kaynakları ve 80–120 kelimelik Türkçe taslağı inceleyin. **Taslağı düzenleyiciye aktar** ile metni düzeltin. **Kaydet ve yayımla** onaylanan metni SQLite’a yazar. Kayıtlı özeti kaldırınca varsa hazır metin geri gelir.

- Windows ve Linux’ta varsayılan arama Türkçe Vikipedi’nin çevrimiçi API’sini kullanır. Kitap adıyla eşleşen maddeler yazar bilgisine göre kontrol edilir. Arama için ayrıca kurulum, API anahtarı, Docker veya yerel model gerekmez. İnternet yokken kayıtlı metinler okunabilir ve elle düzenlenebilir.
- Daha geniş web araması için isteğe bağlı olarak JSON çıktı veren bir [SearXNG sunucusu](https://docs.searxng.org/admin/installation-docker.html) kullanın. Web uygulamasını başlatmadan önce PowerShell’de `$env:Summaries__SearXngUrl = 'http://127.0.0.1:8888'` ayarlayın veya web yapılandırmasında `Summaries.SearXngUrl` alanına temel adresi yazın. Başka bilgisayarda 127.0.0.1 o bilgisayarı gösterir. Uzak sunucuda erişilebilir HTTPS adresini kullanın. Yeterli sonuç gelmezse uygulama Vikipedi’yi dener. Kaynak bulunamazsa model çağrılmaz.
- Otomatik seçim OVHcloud üzerinde Qwen3.8-27B’yi, gerekirse Kilo’nun ücretsiz modelini dener. GPT-OSS 120B seçimi yalnızca OVHcloud’a gider. Ücretsiz erişim sınırları değişebilir. Arama ve model hizmetleri kitap adını, ilk yazar bilgisini ve ilgili kaynak parçalarını işleyebilir ve kaydedebilir. Üye, ödünç, oturum ve düzenleyici verileri gönderilmez. Taslaklarda hatalar olabilir. Kaynakları kontrol edin.

## Sunumda denenebilecek işlemler

- Yönetici veya görevli hesabında sağ üstteki zil gecikme, ihtar, borç ve yasak özetlerini açar. [Üye bildirimlerinde](docs/bildirimler.jpg) yalnızca oturum açan kişinin kayıtları görünür. Okundu bilgisi tarayıcıda tutulur.
- Görevli panelinde Kitaplar üzerinden Dune, Yazarlar üzerinden Frank Herbert arayın. Açık ödünçler, teslim tarihi ve üye bağlantıları görünür. Ödünç verirken üye adını ve kitap adını listeden seçin. Belirli bir fiziksel nüsha için görevli kitap detayından ilgili nüshayı seçebilir.
- Ödünç kayıtlarını üye veya kitap bazında gruplayın. Üyelerde Deniz Ergin yasaklı, Ekin Sönmez pasiftir. Xolmir için yeni ihtar ekranı açık ödüncü seçer. Kaydetmeden önce doğru kitabı seçtiğinizi kontrol edin.
- Borçlar ve ödemelerde Tümü ile kapanmış kayıtlar da görünür. İlk kurulumda Xolmir için Ödenmemiş altında iki, Tümü altında üç kayıt bulunur. Tarih aralığı borcun kesinleştiği güne göre uygulanır.
- Yazdırma açık rapor sayfasını kapsar. Üstteki toplamlar filtrelenen tüm kayıtları kapsar. Ödünç, ihtar ve borç gruplarının bölünmemesi için web sunucusu eşleşen API sayfalarını birlikte işler. Büyük arşivlerde arama ve tarih filtreleriyle kapsamı daraltın.

## Proje Yapısı

| Klasör | Açıklama |
| --- | --- |
| `src/RafDefteri.Server` | ASP.NET Core Web API (`/api/v1`), SQLite `STRICT` şeması, Identity + Bearer/Refresh, TOTP 2FA, online yedekleme/geri yükleme |
| `src/RafDefteri.Web` | ASP.NET Core MVC web istemcisi (Ziyaretçi kataloğu, Üye portalı, Görevli paneli, Yönetici paneli, TR/EN, açık/koyu tema, QR 2FA, kalıcı şifreli oturumlar) |
| `src/RafDefteri.TestGui` | Avalonia UI masaüstü API test istemcisi (canlı `theme.json`, TR/EN, port tarayıcı, izole test sunucusu) |
| `src/RafDefteri.Contracts` | Paylaşılan DTO, rol ve hata kodu sözleşmeleri |
| `src/RafDefteri.ClientSdk` | Tek-uçuş (*single-flight*) token yenilemeli tipli HTTP istemcisi |
| `tests/RafDefteri.Tests` | xUnit entegrasyon, güvenlik, 2FA, yedek geri yükleme ve dolaşım testleri |
| `kutuphane-sqlite.sql` | 13 tablo, 2 görünüm (`V_Nusha_Durumu`, `V_Kesin_Borc`) ve 9 tetikleyicili SQLite 3.38+ şeması |
| `scripts/` | Windows (`.ps1`) ve Linux (`.sh`) tek komutla demo başlatma ve toplu derleme/yayımlama betikleri |

## Gereksinimler

- **.NET 10 SDK** (Windows veya Linux)
- `RafDefteri.TestGui` için masaüstü ortamı (Windows veya Linux X11/Wayland)

[Üçüncü taraf bağımlılıklar ve lisansları](THIRD-PARTY.md)

## Demoyu Başlatma

50 kitap, 121 nüsha, 13 üye ve örnek ödünç/borç/ihtar verisiyle hem API (`:5180`) hem Web istemcisini (`:5181`) izole `demo-data/` klasöründe başlatır.

**Windows (PowerShell)**

```powershell
.\scripts\run-demo.ps1
# Demo veritabanını sıfırdan başlatmak için:
.\scripts\run-demo.ps1 -Reset
```

**Linux (Bash)**

```bash
chmod +x scripts/*.sh
./scripts/run-demo.sh
# Demo veritabanını sıfırdan başlatmak için:
./scripts/run-demo.sh --reset
# Aynı ağdaki diğer cihazlardan erişmek için:
./scripts/run-demo.sh --lan
```

Hazır olduğunda tarayıcıda [Raf Defteri’ni açın](http://127.0.0.1:5181). Demo, belgelenmiş örnek hesaplarla çalışır. `--lan` seçeneğini yalnızca güvendiğiniz yerel ağda kullanın.

## Visual Studio ile Başlatma (F5)

`RafDefteri.sln` dosyasını Visual Studio'da açtığınızda `RafDefteri.slnLaunch` sayesinde üstteki **Başlat (F5)** profil listesinden doğrudan istediğinizi seçebilirsiniz:

- **`Demo Sunucu + Web`** — API (`:5180`, `Development`, 50 kitap demo verisi) + Web (`:5181`) birlikte başlar ve tarayıcı açılır.
- **`TestGui (İzole Sunucu ile)`** — Avalonia TestGui kendi izole `Testing` sunucusuyla (`--auto-sandbox`) açılır; pencere kapatılınca sunucu da otomatik durur.
- **`Demo Sunucu`** — Yalnızca demo API sunucusunu başlatır.
- **`Tam Paket (Demo + Web + İzole TestGui)`** — Demo API + Web ile birlikte TestGui kendi izole `Testing` sunucusunda açılır (TestGui yalnızca `Testing` sunucularını görür, Demo/Development/Production veritabanına dokunmaz).

## Yayımlanan Uygulamayı Çalıştırma

`scripts/build-all.ps1` (veya `./scripts/build-all.sh`) çalıştırıldıktan sonra oluşan **`publish/`** klasörünü başka bir dizine veya bilgisayara kopyalayabilirsiniz. API ve Web için hedef makinede ASP.NET Core 10 çalışma zamanı gerekir. TestGui için .NET 10 çalışma zamanı ve bir masaüstü oturumu gerekir.

- **Windows:** `.\start-demo.ps1` (veya tek tek `server\RafDefteri.Server.exe`, `web\RafDefteri.Web.exe`, `testgui\RafDefteri.TestGui.exe`)
- **Linux:** `./start-demo.sh` (`--lan` ile ağa açık, `--reset` ile sıfırlayarak)

### Demo Hesapları (`Development` / `Testing`)

| Rol | Kullanıcı Adı | Parola | Not |
| --- | --- | :--- | :--- |
| **Yönetici** | `admin` | `Admin123!` | Tüm yönetim, kurallar, personel, denetim, yedek |
| **Görevli** | `gorevli` | `Gorevli123!` | Ödünç ver, iade al, katalog, üyeler, borç, ihtar |
| **Üye** | `uye1` | `Uye123!` | Kart No: `U-001` (`Xolmir`) |

## Testler ve Toplu Derleme / Yayımlama

### Otomatik Testler

```bash
dotnet test RafDefteri.sln
```

### Tüm Uygulamaları Sırayla Derle, Test Et ve Yayımla (`publish/`)
**Windows:**
```powershell
.\scripts\build-all.ps1
```

**Linux:**
```bash
./scripts/build-all.sh
```

Çıktılar üç ayrı klasörde üretilir:
- `publish/server/` → `dotnet publish/server/RafDefteri.Server.dll`
- `publish/web/` → `dotnet publish/web/RafDefteri.Web.dll`
- `publish/testgui/` → `dotnet publish/testgui/RafDefteri.TestGui.dll`

### Projeleri Tek Tek Derleme / Çalıştırma

```bash
# 1. API Sunucusu
dotnet build src/RafDefteri.Server
dotnet run --project src/RafDefteri.Server -- --Server:Host=127.0.0.1 --Server:Port=5000

# 2. Web İstemcisi (ayrı terminalde)
dotnet build src/RafDefteri.Web
dotnet run --project src/RafDefteri.Web -- --urls http://127.0.0.1:5181 --Api:Host=127.0.0.1 --Api:Port=5000

# 3. Grafiksel Test İstemcisi
dotnet build src/RafDefteri.TestGui
dotnet run --project src/RafDefteri.TestGui
```

## Canlı Kurulum (`Production`)

`Production` ortamında varsayılan parola (`Admin123!`) devre dışıdır ve test uçları kapalıdır. İlk çalıştırmada ilk yönetici parolası ortam değişkeniyle verilir:

**Linux:**
```bash
export RAFDEFTERI_ADMIN_PASSWORD="GucluYoneticiParolasi2026!"

dotnet publish/server/RafDefteri.Server.dll \
  --Server:Environment=Production \
  --Server:Host=0.0.0.0 \
  --Server:Port=5000 \
  --Storage:DataDir=/var/lib/rafdefteri/data \
  --Bootstrap:DefaultAdminUserName=admin \
  --Bootstrap:SeedDemoData=false
```

**Windows (PowerShell)**

```powershell
$env:RAFDEFTERI_ADMIN_PASSWORD = "GucluYoneticiParolasi2026!"

dotnet publish\server\RafDefteri.Server.dll `
  --Server:Environment=Production `
  --Server:Host=0.0.0.0 `
  --Server:Port=5000 `
  --Storage:DataDir=C:\RafDefteriData `
  --Bootstrap:DefaultAdminUserName=admin `
  --Bootstrap:SeedDemoData=false
```

Web istemcisi (kalıcı şifreli oturum diziniyle):
```bash
dotnet publish/web/RafDefteri.Web.dll \
  --urls http://0.0.0.0:8080 \
  --Api:Host=127.0.0.1 \
  --Api:Port=5000 \
  --Web:StateDir=/var/lib/rafdefteri/web-state
```

> İlk yönetici oluştuktan sonra kendi yönetici hesabınızı açıp başlangıç `admin` hesabını pasife alabilirsiniz; sonraki açılışlarda `RAFDEFTERI_ADMIN_PASSWORD` gerekmez. Harici JSON ayar dosyası kullanmak için sunucuya `--config <dosya.json>` verebilirsiniz.

## İlham Kaynakları

Kütüphane otomasyonu için yaptığım ilk araştırmada [Koha](https://koha-community.org/) katalog, nüsha ve ödünç süreçlerini tasarlamama ilham verdi.

TestGui’nin istek ve yanıt düzenine Bruno, ayrı dosyadan düzenlenebilen tema yapısına Hyprland ve Waybar ilham verdi.

## Lisans

Raf Defteri kaynak kodu ve proje yapılandırması [MIT lisansıyla](LICENSE) yayımlanır. Özgün kaynak dosyalarında kısa SPDX lisans ve telif başlıkları bulunur.

Bağımlılıkların kendi lisansları geçerlidir. [Paket envanteri](THIRD-PARTY.md) sürümleri ve lisansları, [üçüncü taraf bildirimleri](THIRD-PARTY-NOTICES.txt) ise özgün telif ve lisans metinlerini içerir. Bildirimler, uygulamaların yayın çıktısına da kopyalanır.

## Tarayıcı testi

Varsayılan portlarda yerel demo açıkken ayrı bir terminalde çalıştırın. Test, demo yöneticisiyle oturum açar ve bir kitap formunda iki yazar seçer. Formu kaydetmez. Node.js ve Playwright yalnızca bu denetim için gereklidir.

```bash
npm install --prefix ./test-run-browser --no-save playwright@1.66.1
./test-run-browser/node_modules/.bin/playwright install chromium
NODE_PATH="$PWD/test-run-browser/node_modules" node scripts/check-demo.cjs
```

Sunucu ve istemci testleri için `dotnet test RafDefteri.sln` çalıştırın.
