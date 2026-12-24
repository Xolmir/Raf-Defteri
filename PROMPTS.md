# İstek geçmişi

Aşağıdaki maddeler geliştirme isteklerinin sıralı özetidir.

1. Raf Defteri deposunu ayrı bir klasöre al. Mevcut arayüzü incele.
2. Kod değişikliğinden önce sunucuyu, web arayüzünü ve masaüstü test uygulamasını ayrı ayrı değerlendir.
3. Görsellerle zenginleştirilmiş, etkileşimli bir katalog taslağı sun. Nüsha barkodunu metin kimliği olarak göster.
4. Onaylanan tasarımı katalog, yönetim, görevli ve üye sayfalarına uygula. Kullanımı kolaylaştır, sunucuyu ve testleri güncelle. Değişiklikleri ayrı commitlerde sakla.
5. Görsel çalışmalar, uzman rolleri, kurallar ve komutlar için uygulamadan bağımsız örnek dosyaları ekle.

## Çalışma kaydı

- Katalogda yerel kapaklar, vitrin, konu kısayolları ve tarayıcıya kaydetme eklendi. Kitap başlığı ve ilk yazar birlikte eşleştiriliyor. Demo ISBN değerleri sentetik olduğundan kapak seçiminde kullanılmıyor.
- Sunucuda tam barkod eşleşmesi, raf bilgisi ve aktif yazarların kitap sayısı düzeltildi. Mevcut SQLite şeması ve demo kayıtları korundu.
- Yönetim özeti, görevli işlemleri, üye kartı, giriş ekranı ve mobil kayıt görünümleri güncellendi. Test istemcisinde hedef sunucu, sıfırlama ve koleksiyon saklama hataları giderildi.
- .NET 10 derlemesi, 22 test, üç rolle HTTP kontrolleri ve Chromium üzerinde masaüstü ve telefon boyutlarında demo denetimi tamamlandı. TestGui masaüstü penceresi elle denenmedi.
- [.agent](.agent) içindeki rol, beceri, kural ve komut dosyaları isteğe bağlı örneklerdir. Uygulama bunları okumaz. Antigravity içinde çalıştırılmadılar.

[Kurulum ve doğrulama](README.md) · [Görsel kaynakları](THIRD-PARTY.md)

## İhtar ve iade güncellemesi

İhtar listesine arama, durum ve tür filtreleri, sıralama ve aktif kayıtlar için kırmızı etiket eklendi. İade ekranında açık ödünçler listeleniyor. Görevli kitap veya üye adıyla arayıp kaydı seçiyor ve iadeyi ayrı bir adımda onaylıyor. Rol, beceri, kural ve iş akışı dizinleri doğrudan `.agent` altına taşındı.

## Raporlar, kayıt seçimi ve bildirimler

Katalog türlerinin yerlerini koruması, dil geçişi, daha küçük kapaklar, kitap özetleri, yazar bilgileri ve benzer kitaplar istendi. Ödünç, borç, ödeme ve ihtarlar gruplandı. Üye ve kitap seçiminde adlar gösteriliyor. İhtarın seçilen üyeye ait ödünçle eşleşmesi sunucuda kontrol ediliyor. Personel ve üye bildirimleri zil simgesinden açılıyor.

Sunum demosuna bir defalık ek veriler eklendi. Son derlemede 26 test geçti. Chromium ile Türkçe ve İngilizce görünüm, adla seçim, borç filtreleri, ihtar formu, kitap ve yazar raporları, üye ve personel bildirimleri kontrol edildi. Ödünç, borç ve ihtar raporlarında baskı çıktısı alındı.

## İşleme özel süre, iade filtresi ve açılır kayıtlar

Ödünç verirken görevli 1 ile 36.500 gün arasında süre seçebilir. Alan boşsa üye türünün süresi uygulanır. İşlem öncesinde özel sürenin teslim tarihi, işlem sonrasında kaydedilen gün sayısı ve tarih gösterilir. İade listesi, arama önerileri ve sayfalama katalogdaki konu filtresini paylaşır.

Gruplu kayıtlar özetle kapalı açılır. Başlığa tıklamak veya klavyede Enter tuşuna basmak ayrıntıları gösterir. Yazdırma sırasında tüm kayıtlar açılır ve işlem bitince önceki durumlarına döner.

29 sunucu testi geçti. Chromium ile masaüstü ve dar ekranlarda kategori seçimi, iç içe kayıtlar ve yazdırma kontrol edildi. Ayrı demo veritabanında 17 günlük ödünç kaydının teslim tarihi önizlemeyle eşleşti.

## Kaynaklı kitap özeti

Yeni kitaplarda başka bir bilgisayardan da API anahtarı girmeden yaklaşık 100 kelimelik Türkçe özet hazırlama isteği üzerine web araması ve taslak düzenleyici eklendi. Varsayılan arama Türkçe Vikipedi, isteğe bağlı arama SearXNG. Taslak ve yayımlanmış metin ayrı tutuluyor.

Ayrı demo veritabanında 1984, Dune ve Suç ve Ceza için canlı taslak oluşturma, katalogda yayımlama ve kaldırma denendi. SearXNG ile 1984 araması da denendi. GPT-OSS 120B isteğinde sağlayıcı HTTP 429 döndürdü. Kaynaklar ekranda kaldı. Windows paketi bu denemeye dahil edilmedi.
