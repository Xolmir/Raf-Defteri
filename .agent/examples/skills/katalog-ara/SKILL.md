---
name: katalog-ara
description: Manuel örnek. Sadece katalog-ara adı açıkça çağrıldığında Türkçe aramayı ve raf eşleşmelerini doğrula.
---

# Katalog aramasını doğrula

1. Demo verisinde `/books?q=iki%20%C5%9Fehrin` ile “İki Şehrin Hikâyesi” eşleşmesini kontrol et. `suc ve ceza` ve `B-001` aramalarında “Suç ve Ceza” bekle.
2. `CatalogService` ve `CatalogController` içinde sorgu ile konu süzgecinin sayfa geçişlerinde korunduğunu incele.
3. `dotnet test tests/RafDefteri.Tests --filter 'FullyQualifiedName~Turkish_CaseInsensitive|FullyQualifiedName~Catalog_Matches'` çalıştır. Eksik bulguyu sorgu, beklenen kitap ve gerçek rafla raporla.
