# Raf Defteri Web

Raf Defteri'nin ziyaretçi, üye, görevli ve yönetici ekranlarını sunan .NET 10 ASP.NET Core MVC istemcisi. Web uygulaması, API ile ayrı bir süreçte çalışır. İstek ve yanıtlar mevcut `RafDefteri.ClientSdk` ve `RafDefteri.Contracts` üzerinden taşınır.

## Yerel demo

Çözümün kök dizininden iki terminal kullanın. İlk komut, API'yi yalnızca yerel makinede ve ayrı bir demo diziniyle başlatır. `Storage:DataDir` için yeni bir yol kullanırsanız temiz demo verisi oluşturulur.

```text
dotnet run --project src/RafDefteri.Server --no-launch-profile -- --Server:Host=127.0.0.1 --Server:Port=5180 --Server:Environment=Testing --Server:InstanceName=web-demo --Storage:DataDir=../../.local/web-demo-db --Bootstrap:SeedDemoData=true
```

```text
dotnet run --project src/RafDefteri.Web --no-launch-profile -- --urls http://127.0.0.1:5181 --Api:Port=5180
```

Tarayıcıda `http://127.0.0.1:5181` adresini açın. Varsayılan test hesapları için sunucunun demo kurulumuna bakın. OpenAPI sözleşmesi `http://127.0.0.1:5180/openapi/v1.json` adresinde.

## Yapılandırma ve dağıtım

| Ayar | Varsayılan | Ortam değişkeni |
|---|---|---|
| `Api:Scheme` | `http` | `Api__Scheme` |
| `Api:Host` | `127.0.0.1` | `Api__Host` |
| `Api:Port` | `5000` | `Api__Port` |

Web dinleme adresini `ASPNETCORE_URLS` veya `--urls` ile ayrıca ayarlayın. Uzak kullanıma açılan web ve API bağlantıları HTTPS üzerinden sunulmalıdır. Bu komut Windows ve Linux üzerinde aynı .NET 10 uygulamasını yayımlar:

```text
dotnet publish src/RafDefteri.Web -c Release --no-self-contained -p:UseAppHost=false -o publish/web
```

Yayın klasöründen `dotnet RafDefteri.Web.dll` komutunu çalıştırın. Web oturumları bu web sürecinin belleğindedir. Süreç yeniden başlarsa kullanıcılar tekrar giriş yapar. Birden çok web süreci kullanılacaksa oturum bilgisinin ortak bir sunucu tarafı depoya taşınması gerekir.

Arayüz metinleri `Localization/ui.json` dosyasında Türkçe ve İngilizce olarak tutulur. Tasarım değişkenleri `wwwroot/css/theme.css` dosyasındadır. Yerleşim ve bileşenler ayrı CSS dosyalarındadır.

Haricî ödeme ekranı belge numarası ve TL cinsinden tutarla bir ödeme kaydı oluşturur. Web, tutarı API’ye göndermeden önce tam kuruşa dönüştürür. Yönetici yedeği dosyayı API sunucusunda oluşturur ve dönüşte dosya bilgilerini gösterir. Sunucunun OpenAPI sözleşmesi bu işlemler için geçerli yetenekleri tanımlar.

## Test

```text
dotnet test RafDefteri.sln
```
