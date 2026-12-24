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
- .NET 10 derlemesi, 21 test, üç rolle HTTP kontrolleri ve Chromium üzerinde masaüstü ve telefon boyutlarında demo denetimi tamamlandı. TestGui masaüstü penceresi elle denenmedi.
- [.agent/examples](.agent/examples) içindeki rol, beceri, kural ve komut dosyaları isteğe bağlı örneklerdir. Uygulama bunları okumaz. Antigravity içinde çalıştırılmadılar.

[Kurulum ve doğrulama](README.md) · [Görsel kaynakları](THIRD-PARTY.md)
