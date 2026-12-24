---
name: kapak-gorseli
description: Manuel örnek. Sadece kapak-gorseli adı açıkça çağrıldığında kitap kapağı ekle veya eşleşmesini denetle.
---

# Kitap kapakları

1. Başlık ve yazar adını katalogdan doğrula. Demo ISBN’leri yapay olduğundan görsel eşleştirmesinde `src/RafDefteri.Web/CoverArt.cs` içindeki eser ve yazar çiftini kullan.
2. Yeni görsel istendiyse izinli kaynağı ya da özgün çizimi 2:3 oranında hazırla. Türkçe harfleri, kenar kırpılmasını ve küçük boyutta başlığın okunurluğunu incele. Dosyayı `wwwroot/images/covers` altında benzersiz adla sakla.
3. `Views/Catalog/_Cover.cshtml` üzerinden hem listeyi hem detayı kontrol et. Eşleşmeyen eserlerde başlık ve yazarın göründüğünü doğrula. Kaynağı, dosya yolunu ve boyutları raporla.
