# Raf Defteri — Kütüphane Otomasyon Sistemi

**Raf Defteri**, .NET 10 ve SQLite (`STRICT` + WAL) üzerinde çalışan, Windows ve Linux uyumlu kütüphane otomasyon sistemidir. Sunucu (Web API), Web İstemcisi (ASP.NET Core MVC), Grafiksel API Test Aracı (Avalonia UI), Ortak Sözleşme/SDK kütüphaneleri ve xUnit entegrasyon testlerinden oluşur.

## Proje Yapısı

| Klasör | Açıklama |
| :--- | :--- |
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

## Tek Komutla Demo Başlatma

50 kitap, 121 nüsha, 10 üye ve örnek ödünç/borç/ihtar verisiyle hem API (`:5180`) hem Web istemcisini (`:5181`) izole `demo-data/` klasöründe başlatır:

**Windows (PowerShell):**
```powershell
.\scripts\run-demo.ps1
# Demo veritabanını sıfırdan başlatmak için:
.\scripts\run-demo.ps1 -Reset
```

**Linux (Bash):**
```bash
chmod +x scripts/*.sh
./scripts/run-demo.sh
# Demo veritabanını sıfırdan başlatmak için:
./scripts/run-demo.sh --reset
# Aynı ağdaki diğer cihazlardan erişmek için:
./scripts/run-demo.sh --lan
```

Hazır olduğunda tarayıcıda **`http://127.0.0.1:5181`** adresini açın.

## Visual Studio ile Tek Tıkla (F5) Başlatma

`RafDefteri.sln` dosyasını Visual Studio'da açtığınızda `RafDefteri.slnLaunch` sayesinde üstteki **Başlat (F5)** profil listesinden doğrudan istediğinizi seçebilirsiniz:

- **`Demo Sunucu + Web`** — API (`:5180`, `Development`, 50 kitap demo verisi) + Web (`:5181`) birlikte başlar ve tarayıcı açılır.
- **`TestGui (İzole Sunucu ile)`** — Avalonia TestGui kendi izole `Testing` sunucusuyla (`--auto-sandbox`) açılır; pencere kapatılınca sunucu da otomatik durur.
- **`Demo Sunucu`** — Yalnızca demo API sunucusunu başlatır.
- **`Tam Paket (Demo + Web + İzole TestGui)`** — Demo API + Web ile birlikte TestGui kendi izole `Testing` sunucusunda açılır (TestGui yalnızca `Testing` sunucularını görür, Demo/Development/Production veritabanına dokunmaz).

## Taşınabilir (`publish/`) Klasörü — `.sln` Olmadan Çalıştırma

`scripts/build-all.ps1` (veya `./scripts/build-all.sh`) çalıştırıldıktan sonra oluşan **`publish/`** klasörü tamamen bağımsızdır. Bu klasörü `.sln` ve kaynak kod olmadan başka bir dizine veya bilgisayara kopyalayıp doğrudan çalıştırabilirsiniz:

- **Windows:** `.\start-demo.ps1` (veya tek tek `server\RafDefteri.Server.exe`, `web\RafDefteri.Web.exe`, `testgui\RafDefteri.TestGui.exe`)
- **Linux:** `./start-demo.sh` (`--lan` ile ağa açık, `--reset` ile sıfırlayarak)

### Demo Hesapları (`Development` / `Testing`)

| Rol | Kullanıcı Adı | Parola | Not |
| :--- | :--- | :--- | :--- |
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

**Windows (PowerShell):**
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
