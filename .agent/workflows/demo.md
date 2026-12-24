---
description: Raf Defteri demosunu yerel adreslerde başlatır.
---

# /demo

1. Depo kökünde `dotnet --version` ile .NET 10 SDK seçimini kontrol et. 5180 ve 5181 portlarını kullanan mevcut süreçleri koru.
2. Linux’ta `bash scripts/run-demo.sh`, Windows’ta `./scripts/run-demo.ps1` çalıştır. Çakışmada betiğin API ve Web port seçeneklerini kullan.
3. Seçilen adreslerde API için `/api/v1/health`, Web için `/books` yanıtlarını doğrula. Adresleri ve Ctrl+C ile durdurma yöntemini belirt.
