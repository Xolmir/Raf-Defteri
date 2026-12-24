---
name: odunc-iade
description: Manuel örnek. Sadece odunc-iade adı açıkça çağrıldığında ödünç ve iade akışında veri tutarlılığını denetle.
---

# Ödünç ve iade

1. İzole bir testte raftaki bir nüsha ve etkin üye seç. `CirculationService` ile kullanılan kuraldaki ödünç sınırını ve teslim tarihini kaydet.
2. Aynı işlem anahtarıyla ödüncü tekrarla. Tek açık ödünç bekle. İade sonrası nüshayı yeniden ödünç ver ve eski ödünç kimliğine yapılan iadenin yenisini kapatmadığını doğrula.
3. `dotnet test tests/RafDefteri.Tests --filter 'FullyQualifiedName~Loan_Idempotency|FullyQualifiedName~Returning_An_Old'` çalıştır. Her adımda açık ödünç sayısını belirt.
