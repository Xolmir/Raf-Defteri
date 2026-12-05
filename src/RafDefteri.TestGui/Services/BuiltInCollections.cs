// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using RafDefteri.TestGui.Models;

namespace RafDefteri.TestGui.Services;

public static class BuiltInCollections
{
    public static List<TestGroup> CreateDefaultGroups() =>
    [
        CreateScenarioCirculation(),
        CreateScenarioTurkishSearch(),
        CreateScenarioAuthMatrix(),
        CreateScenarioAdminRuleChange(),
        CreateGroupCatalog(),
        CreateGroupMembersAndSelf(),
        CreateGroupLoansDebtsWarnings(),
        CreateGroupAdmin()
    ];

    private static TestGroup CreateScenarioCirculation()
    {
        var g = new TestGroup
        {
            Name = "Senaryo: Dolaşım (Ödünç → İade)",
            IsScenario = true,
            ResetDbBeforeRun = true,
            IsExpanded = true
        };
        g.Items.Add(Req("1. Barkod Sorgu (B-001)", "GET", "{{baseUrl}}/api/v1/copies/by-barcode/B-001", role: "Gorevli", expected: 200));
        g.Items.Add(Req("2. Ödünç Ver (B-001 → U-001)", "POST", "{{baseUrl}}/api/v1/loans",
            """{"requestId":"{{uuid}}","cardNumber":"U-001","barcode":"B-001"}""", role: "Gorevli", expected: 201));
        g.Items.Add(Req("3. Aynı Nüshayı Tekrar Ver (409)", "POST", "{{baseUrl}}/api/v1/loans",
            """{"requestId":"{{uuid}}","cardNumber":"U-002","barcode":"B-001"}""", role: "Gorevli", expected: 409));
        g.Items.Add(Req("4. Açık Ödünçleri Listele", "GET", "{{baseUrl}}/api/v1/loans?status=open", role: "Gorevli", expected: 200));
        g.Items.Add(Req("5. Barkodla İade Al (B-001)", "POST", "{{baseUrl}}/api/v1/loans/return-by-barcode",
            """{"barcode":"B-001","fizikselDurum":"kullanilabilir"}""", role: "Gorevli", expected: 200,
            headers: [("Idempotency-Key", "gui-ret-{{uuid}}")]));
        return g;
    }

    private static TestGroup CreateScenarioTurkishSearch()
    {
        var g = new TestGroup
        {
            Name = "Senaryo: Türkçe Arama",
            IsScenario = true,
            ResetDbBeforeRun = false,
            IsExpanded = false
        };
        g.Items.Add(Req("1. Kitap Ara (q=çiftliği)", "GET", "{{baseUrl}}/api/v1/books?q=çiftliği", role: "None", expected: 200));
        g.Items.Add(Req("2. Kitap Ara (q=iki şehrin)", "GET", "{{baseUrl}}/api/v1/books?q=iki şehrin", role: "None", expected: 200));
        g.Items.Add(Req("3. Yazar Ara (q=oğuz)", "GET", "{{baseUrl}}/api/v1/authors?q=oğuz", role: "None", expected: 200));
        g.Items.Add(Req("4. Üye Ara (q=İSMAİL)", "GET", "{{baseUrl}}/api/v1/members?q=İSMAİL", role: "Gorevli", expected: 200));
        g.Items.Add(Req("5. Üye Ara (q=şeyma)", "GET", "{{baseUrl}}/api/v1/members?q=şeyma", role: "Gorevli", expected: 200));
        return g;
    }

    private static TestGroup CreateScenarioAuthMatrix()
    {
        var g = new TestGroup
        {
            Name = "Senaryo: Yetki & Hata (401/403/404)",
            IsScenario = true,
            ResetDbBeforeRun = false,
            IsExpanded = false
        };
        g.Items.Add(Req("1. Girişsiz Ödünç (401)", "GET", "{{baseUrl}}/api/v1/loans", role: "None", expected: 401));
        g.Items.Add(Req("2. Üye Profilim (/me)", "GET", "{{baseUrl}}/api/v1/me", role: "Uye", expected: 200));
        g.Items.Add(Req("3. Üye → Görevli Ucu (403)", "GET", "{{baseUrl}}/api/v1/loans", role: "Uye", expected: 403));
        g.Items.Add(Req("4. Görevli → Yönetici Ucu (403)", "GET", "{{baseUrl}}/api/v1/staff", role: "Gorevli", expected: 403));
        g.Items.Add(Req("5. Olmayan Kitap (404)", "GET", "{{baseUrl}}/api/v1/books/999999", role: "None", expected: 404));
        return g;
    }

    private static TestGroup CreateScenarioAdminRuleChange()
    {
        var g = new TestGroup
        {
            Name = "Senaryo: Yönetici Kural (3 → 4 Kitap)",
            IsScenario = true,
            ResetDbBeforeRun = true,
            IsExpanded = false
        };
        g.Items.Add(Req("1. Mevcut Kurallar", "GET", "{{baseUrl}}/api/v1/member-types", role: "Yonetici", expected: 200));
        g.Items.Add(Req("2. Öğrenci MaxKitap = 4 Yap", "PUT", "{{baseUrl}}/api/v1/member-types/1/rule",
            """{"maxKitap":4,"sureGun":15,"gunlukCezaKurus":500,"borcSiniriKurus":5000,"kayipEsikGun":30,"maxIhtar":3,"kayiptaOtomatikYasakla":true,"onayli":true}""",
            role: "Yonetici", expected: 200));
        g.Items.Add(Req("3. Üye Yeni Limiti Görür (/me)", "GET", "{{baseUrl}}/api/v1/me", role: "Uye", expected: 200));
        return g;
    }

    private static TestGroup CreateGroupCatalog()
    {
        var g = new TestGroup { Name = "Katalog (Kitap / Yazar / Nüsha)", ResetDbBeforeRun = true, IsExpanded = false };
        g.Items.Add(Req("Sağlık Kontrolü (/health)", "GET", "{{baseUrl}}/api/v1/health", role: "None", expected: 200));
        g.Items.Add(Req("Gösterge Paneli Özeti", "GET", "{{baseUrl}}/api/v1/dashboard/summary", role: "Gorevli", expected: 200));
        g.Items.Add(Req("Kitapları Listele", "GET", "{{baseUrl}}/api/v1/books?page=1&pageSize=20", role: "None", expected: 200));
        g.Items.Add(Req("Kitap Ekle (Görevli)", "POST", "{{baseUrl}}/api/v1/books",
            """{"baslik":"Yeni Test Kitabı","isbn":null,"baski":"1. Baskı","yayinYili":2026,"baskiYili":2026,"konu":"Bilim","yazarIds":[1]}""",
            role: "Gorevli", expected: 201));
        g.Items.Add(Req("Kitap Pasife Al (#2 · 1984)", "PUT", "{{baseUrl}}/api/v1/books/2",
            """{"baslik":"1984","isbn":"9789751000002","baski":"35. Baskı","yayinYili":1949,"baskiYili":2023,"konu":"Distopya","aktif":false,"yazarIds":[2]}""",
            role: "Gorevli", expected: 200));
        g.Items.Add(Req("Nüsha Ekle (Görevli)", "POST", "{{baseUrl}}/api/v1/books/1/copies",
            """{"barkod":"B-999","rafNo":"Z-01","fizikselDurum":"kullanilabilir"}""",
            role: "Gorevli", expected: 201));
        g.Items.Add(Req("Yazar Ekle (Görevli)", "POST", "{{baseUrl}}/api/v1/authors",
            """{"adSoyad":"Orhan Pamuk"}""", role: "Gorevli", expected: 201));
        g.Items.Add(Req("Yazar Detayı + Kitapları", "GET", "{{baseUrl}}/api/v1/authors/1", role: "None", expected: 200));
        return g;
    }

    private static TestGroup CreateGroupMembersAndSelf()
    {
        var g = new TestGroup { Name = "Üyeler & /me", ResetDbBeforeRun = true, IsExpanded = false };
        g.Items.Add(Req("Profilim (/me)", "GET", "{{baseUrl}}/api/v1/me", role: "Uye", expected: 200));
        g.Items.Add(Req("Ödünçlerim (/me/loans)", "GET", "{{baseUrl}}/api/v1/me/loans?status=all", role: "Uye", expected: 200));
        g.Items.Add(Req("Borçlarım (/me/debts)", "GET", "{{baseUrl}}/api/v1/me/debts", role: "Uye", expected: 200));
        g.Items.Add(Req("İhtarlarım (/me/warnings)", "GET", "{{baseUrl}}/api/v1/me/warnings", role: "Uye", expected: 200));
        g.Items.Add(Req("Üyeleri Listele (Görevli)", "GET", "{{baseUrl}}/api/v1/members?page=1&pageSize=20", role: "Gorevli", expected: 200));
        g.Items.Add(Req("Kart No Sorgu (U-001)", "GET", "{{baseUrl}}/api/v1/members/by-card/U-001", role: "Gorevli", expected: 200));
        g.Items.Add(Req("Üye Ekle (Görevli)", "POST", "{{baseUrl}}/api/v1/members",
            """{"kartNo":"U-500","adSoyad":"Deneme Üye","uyeTuruId":1,"durum":"aktif"}""", role: "Gorevli", expected: 201));
        return g;
    }

    private static TestGroup CreateGroupLoansDebtsWarnings()
    {
        var g = new TestGroup { Name = "Senaryo: Hasarlı İade & İhtar", IsScenario = true, ResetDbBeforeRun = true, IsExpanded = false };
        g.Items.Add(Req("1. Ödünç Ver (B-002 → U-001)", "POST", "{{baseUrl}}/api/v1/loans",
            """{"requestId":"{{uuid}}","cardNumber":"U-001","barcode":"B-002"}""", role: "Gorevli", expected: 201));
        g.Items.Add(Req("2. Hasarlı İade + İhtar", "PUT", "{{baseUrl}}/api/v1/loans/{{lastLoanId}}/return",
            """{"fizikselDurum":"hasarli","ihtar":{"tur":"hasar","aciklama":"Kapak yırtık"},"uyeyiYasakla":false}""",
            role: "Gorevli", expected: 200));
        g.Items.Add(Req("3. İhtarları Listele", "GET", "{{baseUrl}}/api/v1/warnings?onlyActive=true", role: "Gorevli", expected: 200));
        g.Items.Add(Req("4. Borçları Listele", "GET", "{{baseUrl}}/api/v1/debts?onlyUnpaid=false", role: "Gorevli", expected: 200));
        return g;
    }

    private static TestGroup CreateGroupAdmin()
    {
        var g = new TestGroup { Name = "Yönetim (Admin)", ResetDbBeforeRun = true, IsExpanded = false };
        g.Items.Add(Req("Üye Türleri & Kurallar", "GET", "{{baseUrl}}/api/v1/member-types", role: "Yonetici", expected: 200));
        g.Items.Add(Req("Personel Listesi", "GET", "{{baseUrl}}/api/v1/staff", role: "Yonetici", expected: 200));
        g.Items.Add(Req("İşlem Kayıtları (Audit)", "GET", "{{baseUrl}}/api/v1/audit-logs?page=1&pageSize=20", role: "Yonetici", expected: 200));
        g.Items.Add(Req("Online Yedek Al", "POST", "{{baseUrl}}/api/v1/admin/backup", role: "Yonetici", expected: 201));
        return g;
    }

    private static ApiRequestItem Req(
        string name,
        string method,
        string url,
        string body = "",
        string role = "Gorevli",
        int? expected = 200,
        (string Name, string Value)[]? headers = null)
    {
        var item = new ApiRequestItem
        {
            Name = name,
            Method = method,
            Url = url,
            BodyJson = string.IsNullOrWhiteSpace(body) ? string.Empty : RequestRunnerService.FormatJsonOrRaw(body),
            AutoAuthRole = role,
            BearerToken = "{{accessToken}}",
            ExpectedStatus = expected
        };
        if (headers is not null)
        {
            foreach (var (k, v) in headers)
                item.Headers.Add(new KeyValueRow(k, v));
        }
        return item;
    }
}
