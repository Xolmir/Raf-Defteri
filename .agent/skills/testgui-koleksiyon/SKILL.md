---
name: testgui-koleksiyon
description: Manuel örnek. Sadece testgui-koleksiyon adı açıkça çağrıldığında TestGui koleksiyonlarını ve hata kurtarmayı doğrula.
---

# Koleksiyon kurtarma

1. `dotnet test tests/RafDefteri.Tests --filter FullyQualifiedName~CollectionStorageTests` ile geçici dizinlerdeki testleri çalıştır.
2. `CollectionStorageService` üzerinde hatalı JSON için yedeğin orijinal baytları koruduğunu ve yeniden kayıtta değişmediğini doğrula. Gerçek kullanıcının koleksiyonunu değiştirme.
3. Yazma hatasında `MainWindow` içindeki `StorageNotice` mesajını ve tekrar denemenin sonucunu kontrol et. `dotnet build src/RafDefteri.TestGui` ile Avalonia derlemesini ayrıca doğrula.
