---
description: Çözümü derleyip xUnit testlerini çalıştırır.
---

# /test

1. Depo kökünde `dotnet build RafDefteri.sln` çalıştır. Derleme başarısızsa ilgili ilk hatayı ve projeyi bildir.
2. Derleme geçtiğinde `dotnet test tests/RafDefteri.Tests --no-build` çalıştır.
3. Hata varsa ilgili testi `--filter FullyQualifiedName~TestAdi` ile tekrar çalıştır. İlk koşu ve tekrar koşusunun sonuçlarını ayrı yaz.
