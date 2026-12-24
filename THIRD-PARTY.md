# Üçüncü taraf bağımlılıklar

Bu envanter, .NET 10 çözümünün paket geri yüklemesinde çözülen sürümleri gösterir. Paketler proje dosyaları ve `obj/project.assets.json` üzerinden, lisanslar paketlerin [NuGet bildirimleri](https://learn.microsoft.com/nuget/reference/nuspec#license) ve gerektiğinde paket içindeki ya da üst projedeki lisans metinleri üzerinden doğrulandı. Sürüm aralığı tanımlı paketler sonraki geri yüklemelerde değişebilir.

## Doğrudan NuGet paketleri

| Paket | Sürüm | Lisans | Doğrudan kullanan proje |
| --- | --- | --- | --- |
| [Avalonia](https://www.nuget.org/packages/Avalonia/11.2.8) | 11.2.8 | MIT | TestGui |
| [Avalonia.Desktop](https://www.nuget.org/packages/Avalonia.Desktop/11.2.8) | 11.2.8 | MIT | TestGui |
| [Avalonia.Fonts.Inter](https://www.nuget.org/packages/Avalonia.Fonts.Inter/11.2.8) | 11.2.8 | MIT | TestGui |
| [Avalonia.Themes.Fluent](https://www.nuget.org/packages/Avalonia.Themes.Fluent/11.2.8) | 11.2.8 | MIT | TestGui |
| [Microsoft.AspNetCore.Identity.EntityFrameworkCore](https://www.nuget.org/packages/Microsoft.AspNetCore.Identity.EntityFrameworkCore/10.0.15) | 10.0.15 | MIT | Sunucu |
| [Microsoft.AspNetCore.Mvc.Testing](https://www.nuget.org/packages/Microsoft.AspNetCore.Mvc.Testing/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.AspNetCore.OpenApi](https://www.nuget.org/packages/Microsoft.AspNetCore.OpenApi/10.0.15) | 10.0.15 | MIT | Sunucu |
| [Microsoft.Data.Sqlite](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.15) | 10.0.15 | MIT | Sunucu |
| [Microsoft.EntityFrameworkCore.Sqlite](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/10.0.15) | 10.0.15 | MIT | Sunucu |
| [Microsoft.NET.Test.Sdk](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/17.14.2) | 17.14.2 | MIT | Testler |
| [QRCoder](https://www.nuget.org/packages/QRCoder/1.6.0) | 1.6.0 | MIT | Web |
| [Tmds.DBus.Protocol](https://www.nuget.org/packages/Tmds.DBus.Protocol/0.21.3) | 0.21.3 | MIT | TestGui |
| [xunit](https://www.nuget.org/packages/xunit/2.9.3) | 2.9.3 | Apache-2.0 | Testler |
| [xunit.runner.visualstudio](https://www.nuget.org/packages/xunit.runner.visualstudio/2.8.2) | 2.8.2 | Apache-2.0 | Testler |

## Çalışma zamanı ve paketlere gömülü bileşenler

| Bileşen | Kullanım | Kaynak ve lisans |
| --- | --- | --- |
| .NET ve ASP.NET Core | Uygulama çalışma zamanı, ASP.NET Core MVC ve Razor | [.NET Runtime](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT) ve [ASP.NET Core](https://github.com/dotnet/aspnetcore/blob/main/LICENSE.txt) kaynak lisansları MIT |
| SQLite | Sunucuya SQLitePCLRaw üzerinden gelen yerel veritabanı motoru | [SQLite çekirdeği kamu malı](https://www.sqlite.org/copyright.html), SQLitePCLRaw paketleri Apache-2.0 |
| Inter | Avalonia.Fonts.Inter içine gömülü TestGui yazı tipi | [Inter, SIL Open Font License 1.1](https://github.com/rsms/inter/blob/master/LICENSE.txt) |
| Skia ve HarfBuzz | TestGui çizim ve metin işleme | [Skia, BSD-3-Clause](https://github.com/google/skia/blob/main/LICENSE), [HarfBuzz, Old MIT](https://github.com/harfbuzz/harfbuzz/blob/main/COPYING). SkiaSharp ve HarfBuzzSharp sarmalayıcıları MIT. Yerel paketlerde `THIRD-PARTY-NOTICES.txt` bulunur. |
| ANGLE | TestGui'nin Windows çizim bağımlılığı | [ANGLE, BSD-3-Clause](https://chromium.googlesource.com/angle/angle/+/refs/heads/main/LICENSE). NuGet paketi kendi `LICENSE` dosyasını içerir. |

Web istemcisinin tarayıcı tarafı Razor, yerel CSS ve JavaScript kullanır. Kaynak ağacında ayrı bir JavaScript paket yöneticisi veya vendored JavaScript kütüphanesi bulunmuyor.

[Özgün üçüncü taraf telif ve lisans metinleri](THIRD-PARTY-NOTICES.txt) Server, Web ve TestGui yayın klasörlerine kopyalanır. Bağımlılıklar güncellendiğinde paket envanterini ve ilgili bildirimleri de güncelleyin.

## Geçişli NuGet paketleri

Aşağıdaki liste paket geri yükleme grafiğini kapsar. Grafikte farklı platformlar için yerel paketler ve yalnızca test derlemesinde kullanılan araçlar da yer alır.

| Paket | Sürüm | Lisans | Çözüldüğü projeler |
| --- | --- | --- | --- |
| [Avalonia.Angle.Windows.Natives](https://www.nuget.org/packages/Avalonia.Angle.Windows.Natives/2.1.22045.20230930) | 2.1.22045.20230930 | BSD-3-Clause (paketteki LICENSE) | TestGui |
| [Avalonia.BuildServices](https://www.nuget.org/packages/Avalonia.BuildServices/0.0.31) | 0.0.31 | MIT | TestGui |
| [Avalonia.FreeDesktop](https://www.nuget.org/packages/Avalonia.FreeDesktop/11.2.8) | 11.2.8 | MIT | TestGui |
| [Avalonia.Native](https://www.nuget.org/packages/Avalonia.Native/11.2.8) | 11.2.8 | MIT | TestGui |
| [Avalonia.Remote.Protocol](https://www.nuget.org/packages/Avalonia.Remote.Protocol/11.2.8) | 11.2.8 | MIT | TestGui |
| [Avalonia.Skia](https://www.nuget.org/packages/Avalonia.Skia/11.2.8) | 11.2.8 | MIT | TestGui |
| [Avalonia.Win32](https://www.nuget.org/packages/Avalonia.Win32/11.2.8) | 11.2.8 | MIT | TestGui |
| [Avalonia.X11](https://www.nuget.org/packages/Avalonia.X11/11.2.8) | 11.2.8 | MIT | TestGui |
| [HarfBuzzSharp](https://www.nuget.org/packages/HarfBuzzSharp/7.3.0.3) | 7.3.0.3 | MIT | TestGui |
| [HarfBuzzSharp.NativeAssets.Linux](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.Linux/7.3.0.3) | 7.3.0.3 | MIT | TestGui |
| [HarfBuzzSharp.NativeAssets.macOS](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.macOS/7.3.0.3) | 7.3.0.3 | MIT | TestGui |
| [HarfBuzzSharp.NativeAssets.WebAssembly](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.WebAssembly/7.3.0.3) | 7.3.0.3 | MIT | TestGui |
| [HarfBuzzSharp.NativeAssets.Win32](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.Win32/7.3.0.3) | 7.3.0.3 | MIT | TestGui |
| [MicroCom.Runtime](https://www.nuget.org/packages/MicroCom.Runtime/0.11.0) | 0.11.0 | MIT | TestGui |
| [Microsoft.AspNetCore.Cryptography.Internal](https://www.nuget.org/packages/Microsoft.AspNetCore.Cryptography.Internal/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.AspNetCore.Cryptography.KeyDerivation](https://www.nuget.org/packages/Microsoft.AspNetCore.Cryptography.KeyDerivation/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.AspNetCore.TestHost](https://www.nuget.org/packages/Microsoft.AspNetCore.TestHost/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.CodeCoverage](https://www.nuget.org/packages/Microsoft.CodeCoverage/17.14.2) | 17.14.2 | MIT | Testler |
| [Microsoft.Data.Sqlite.Core](https://www.nuget.org/packages/Microsoft.Data.Sqlite.Core/10.0.15) | 10.0.15 | MIT | Sunucu, Testler |
| [Microsoft.EntityFrameworkCore](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore/10.0.15) | 10.0.15 | MIT | Sunucu, Testler |
| [Microsoft.EntityFrameworkCore.Abstractions](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Abstractions/10.0.15) | 10.0.15 | MIT | Sunucu, Testler |
| [Microsoft.EntityFrameworkCore.Analyzers](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Analyzers/10.0.15) | 10.0.15 | MIT | Sunucu, Testler |
| [Microsoft.EntityFrameworkCore.Relational](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Relational/10.0.15) | 10.0.15 | MIT | Sunucu, Testler |
| [Microsoft.EntityFrameworkCore.Sqlite.Core](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite.Core/10.0.15) | 10.0.15 | MIT | Sunucu, Testler |
| [Microsoft.Extensions.Caching.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.Caching.Abstractions/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Caching.Memory](https://www.nuget.org/packages/Microsoft.Extensions.Caching.Memory/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Configuration](https://www.nuget.org/packages/Microsoft.Extensions.Configuration/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Configuration.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.Configuration.Abstractions/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Configuration.Binder](https://www.nuget.org/packages/Microsoft.Extensions.Configuration.Binder/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Configuration.CommandLine](https://www.nuget.org/packages/Microsoft.Extensions.Configuration.CommandLine/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Configuration.EnvironmentVariables](https://www.nuget.org/packages/Microsoft.Extensions.Configuration.EnvironmentVariables/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Configuration.FileExtensions](https://www.nuget.org/packages/Microsoft.Extensions.Configuration.FileExtensions/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Configuration.Json](https://www.nuget.org/packages/Microsoft.Extensions.Configuration.Json/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Configuration.UserSecrets](https://www.nuget.org/packages/Microsoft.Extensions.Configuration.UserSecrets/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.DependencyInjection](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.DependencyInjection.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.DependencyModel](https://www.nuget.org/packages/Microsoft.Extensions.DependencyModel/10.0.15) | 10.0.15 | MIT | Sunucu, Testler |
| [Microsoft.Extensions.Diagnostics](https://www.nuget.org/packages/Microsoft.Extensions.Diagnostics/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Diagnostics.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.Diagnostics.Abstractions/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.FileProviders.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.FileProviders.Abstractions/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.FileProviders.Physical](https://www.nuget.org/packages/Microsoft.Extensions.FileProviders.Physical/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.FileSystemGlobbing](https://www.nuget.org/packages/Microsoft.Extensions.FileSystemGlobbing/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Hosting](https://www.nuget.org/packages/Microsoft.Extensions.Hosting/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Hosting.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.Hosting.Abstractions/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Identity.Core](https://www.nuget.org/packages/Microsoft.Extensions.Identity.Core/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Identity.Stores](https://www.nuget.org/packages/Microsoft.Extensions.Identity.Stores/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Logging](https://www.nuget.org/packages/Microsoft.Extensions.Logging/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Logging.Abstractions](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Logging.Configuration](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Configuration/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Logging.Console](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Console/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Logging.Debug](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Debug/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Logging.EventLog](https://www.nuget.org/packages/Microsoft.Extensions.Logging.EventLog/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Logging.EventSource](https://www.nuget.org/packages/Microsoft.Extensions.Logging.EventSource/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Options](https://www.nuget.org/packages/Microsoft.Extensions.Options/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Options.ConfigurationExtensions](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.Extensions.Primitives](https://www.nuget.org/packages/Microsoft.Extensions.Primitives/10.0.15) | 10.0.15 | MIT | Testler |
| [Microsoft.OpenApi](https://www.nuget.org/packages/Microsoft.OpenApi/2.13.0) | 2.13.0 | MIT | Sunucu, Testler |
| [Microsoft.TestPlatform.ObjectModel](https://www.nuget.org/packages/Microsoft.TestPlatform.ObjectModel/17.14.2) | 17.14.2 | MIT | Testler |
| [Microsoft.TestPlatform.TestHost](https://www.nuget.org/packages/Microsoft.TestPlatform.TestHost/17.14.2) | 17.14.2 | MIT | Testler |
| [Newtonsoft.Json](https://www.nuget.org/packages/Newtonsoft.Json/13.0.3) | 13.0.3 | MIT | Testler |
| [SkiaSharp](https://www.nuget.org/packages/SkiaSharp/2.88.9) | 2.88.9 | MIT | TestGui |
| [SkiaSharp.NativeAssets.Linux](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Linux/2.88.9) | 2.88.9 | MIT | TestGui |
| [SkiaSharp.NativeAssets.macOS](https://www.nuget.org/packages/SkiaSharp.NativeAssets.macOS/2.88.9) | 2.88.9 | MIT | TestGui |
| [SkiaSharp.NativeAssets.WebAssembly](https://www.nuget.org/packages/SkiaSharp.NativeAssets.WebAssembly/2.88.9) | 2.88.9 | MIT | TestGui |
| [SkiaSharp.NativeAssets.Win32](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Win32/2.88.9) | 2.88.9 | MIT | TestGui |
| [SQLitePCLRaw.bundle_e_sqlite3](https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlite3/2.1.13) | 2.1.13 | Apache-2.0 | Sunucu, Testler |
| [SQLitePCLRaw.core](https://www.nuget.org/packages/SQLitePCLRaw.core/2.1.13) | 2.1.13 | Apache-2.0 | Sunucu, Testler |
| [SQLitePCLRaw.lib.e_sqlite3](https://www.nuget.org/packages/SQLitePCLRaw.lib.e_sqlite3/2.1.13) | 2.1.13 | Apache-2.0 | Sunucu, Testler |
| [SQLitePCLRaw.provider.e_sqlite3](https://www.nuget.org/packages/SQLitePCLRaw.provider.e_sqlite3/2.1.13) | 2.1.13 | Apache-2.0 | Sunucu, Testler |
| [System.Diagnostics.EventLog](https://www.nuget.org/packages/System.Diagnostics.EventLog/10.0.15) | 10.0.15 | MIT | Testler |
| [xunit.abstractions](https://www.nuget.org/packages/xunit.abstractions/2.0.3) | 2.0.3 | Apache-2.0 (üst proje lisansı) | Testler |
| [xunit.analyzers](https://www.nuget.org/packages/xunit.analyzers/1.18.0) | 1.18.0 | Apache-2.0 | Testler |
| [xunit.assert](https://www.nuget.org/packages/xunit.assert/2.9.3) | 2.9.3 | Apache-2.0 | Testler |
| [xunit.core](https://www.nuget.org/packages/xunit.core/2.9.3) | 2.9.3 | Apache-2.0 | Testler |
| [xunit.extensibility.core](https://www.nuget.org/packages/xunit.extensibility.core/2.9.3) | 2.9.3 | Apache-2.0 | Testler |
| [xunit.extensibility.execution](https://www.nuget.org/packages/xunit.extensibility.execution/2.9.3) | 2.9.3 | Apache-2.0 | Testler |

## Katalog görselleri ve geliştirme araçları

Kapaklar yayıncı baskılarını temsil etmeyen özgün demo tasarımlarıdır. Fotoğraflar [Unsplash lisansı](https://unsplash.com/license) kapsamında kırpıldı, tonlandı veya yerel çizimlerle birleştirildi. Web istemcisi uzak görsel isteği yapmaz.

| Kullanım | Fotoğraf |
| --- | --- |
| Vitrin ve kütüphane yedeği | [Çöl](https://images.unsplash.com/photo-1473580044384-7ba9967e16a0), [Kitaplık](https://images.unsplash.com/photo-1507842217343-583bb7270b66) |
| Beyaz Diş, Solaris, 2001 ve vitrinleri | [Dağlar](https://images.unsplash.com/photo-1464822759023-fed622ff2c3b), [Uzay](https://images.unsplash.com/photo-1462331940025-496dfbfc7564) |
| Suç ve Ceza, 1984, Dava | [Şehir](https://images.unsplash.com/photo-1519501025264-65ba15a82390), [Orman](https://images.unsplash.com/photo-1441974231531-c6227db76b6e) |
| Anna Karenina ve Martin Eden | [Tren](https://images.unsplash.com/photo-1474487548417-781cb71495f3), [Deniz](https://images.unsplash.com/photo-1518837695005-2083093ee35b) |

Üretim ve doğrulama için [Pillow](https://github.com/python-pillow/Pillow/blob/main/LICENSE), [Noto Sans ve Serif](https://github.com/notofonts/latin-greek-cyrillic) (SIL OFL 1.1) ve [Playwright](https://github.com/microsoft/playwright/blob/main/LICENSE) (Apache-2.0) kullanıldı. Araçlar ve yazı tipi dosyaları uygulama paketine dahil edilmez.
