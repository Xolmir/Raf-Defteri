---
description: Katalog araması ve görsel eşleşmelerini elle denetler.
---

# /katalog-denetimi

1. Depo kökünde `dotnet test tests/RafDefteri.Tests --filter 'FullyQualifiedName~Catalog_Matches|FullyQualifiedName~Turkish_CaseInsensitive'` çalıştır.
2. Demo açıksa `/books?q=B-001` sonucunu ve detayını karşılaştır. Başlık, yazar, kapak ve raf bilgilerini kontrol et. Sonuçsuz bir aramayı da dene.
3. Başarısız adımı ve beklenen sonucu yaz. Demo kapalıysa ekran kontrolünü yapılmadı olarak işaretle.
