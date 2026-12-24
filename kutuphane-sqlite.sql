-- SPDX-FileCopyrightText: 2026 Xolmir
-- SPDX-License-Identifier: MIT

-- Raf Defteri — Kütüphane Otomasyonu Şeması | SQLite 3.38+
-- Kurulum sırası:
-- 1. ASP.NET Core Identity migration'ını aynı .db dosyasında uygulayın.
-- 2. sqlite3 -bail kutuphane.db < kutuphane-sqlite.sql
-- Notlar:
-- - IdentityUser string kimliğini ve varsayılan AspNetUsers tablosunu kullanır.
-- - Uygulama bağlantısı: Data Source=kutuphane.db;Foreign Keys=True
-- - EF migration içinde çalıştırılırken Pragma, Begin Immediate ve Commit dışarıda yönetilir.
-- - Güncelleme: Üye ihtar/not takibi için `Ihtar` tablosu ve `Trg_Ihtar_Odunc_Uye_Kontrolu` eklendi.

Pragma Foreign_Keys = On;
Begin Immediate;

-- Identity tablosu yoksa kurulum burada durur.
Select "Id" From "AspNetUsers" Limit 0;

-- ============================================================
-- 1. KATALOG (Kitap, Yazar, Kitap_Yazar, Nusha)
-- ============================================================

Create Table Kitap (
    Kitap_Id Integer Primary Key,
    Baslik Text Not Null Check (Length(Trim(Baslik)) Between 1 And 200),
    Isbn Text Unique Check (
        (Length(Isbn) = 13 And Isbn Not Glob '*[^0-9]*')
        Or (Length(Isbn) = 10 And Substr(Isbn, 1, 9) Not Glob '*[^0-9]*'
            And Substr(Isbn, 10, 1) Glob '[0-9X]')
    ),
    Baski Text Check (Length(Baski) <= 80),
    Yayin_Yili Integer Check (Yayin_Yili Between 1 And 9999),
    Baski_Yili Integer Check (Baski_Yili Between 1 And 9999),
    Konu Text Check (Length(Konu) <= 100),
    Ozet Text Check (Length(Trim(Ozet)) Between 1 And 2500),
    Aktif Integer Not Null Default 1 Check (Aktif In (0, 1))
) Strict;

Create Table Yazar (
    Yazar_Id Integer Primary Key,
    Ad_Soyad Text Not Null Check (Length(Trim(Ad_Soyad)) Between 1 And 120),
    Aktif Integer Not Null Default 1 Check (Aktif In (0, 1))
) Strict;

Create Table Kitap_Yazar (
    Kitap_Id Integer Not Null,
    Yazar_Id Integer Not Null,
    Primary Key (Kitap_Id, Yazar_Id),
    Foreign Key (Kitap_Id) References Kitap (Kitap_Id),
    Foreign Key (Yazar_Id) References Yazar (Yazar_Id)
) Strict;

Create Index Ix_Kitap_Yazar_Yazar On Kitap_Yazar (Yazar_Id);

Create Table Nusha (
    Nusha_Id Integer Primary Key,
    Kitap_Id Integer Not Null,
    Barkod Text Not Null Unique Check (Length(Trim(Barkod)) Between 1 And 30),
    Raf_No Text Not Null Check (Length(Trim(Raf_No)) Between 1 And 40),
    Fiziksel_Durum Text Not Null Default 'kullanilabilir'
        Check (Fiziksel_Durum In ('kullanilabilir', 'kayip', 'hasarli', 'pasif')),
    Foreign Key (Kitap_Id) References Kitap (Kitap_Id)
) Strict;

Create Index Ix_Nusha_Kitap On Nusha (Kitap_Id);

-- ============================================================
-- 2. ÜYELİK, KURALLAR VE PERSONEL
-- ============================================================

Create Table Uye_Turu (
    Uye_Turu_Id Integer Primary Key,
    Ad Text Not Null Unique Check (Length(Trim(Ad)) Between 1 And 40)
) Strict;

Create Table Kural (
    Kural_Id Integer Primary Key,
    Uye_Turu_Id Integer Not Null Unique,
    Max_Kitap Integer Not Null Check (Max_Kitap Between 1 And 32767),
    Sure_Gun Integer Not Null Check (Sure_Gun Between 1 And 32767),
    Gunluk_Ceza_Kurus Integer Not Null Check (Gunluk_Ceza_Kurus Between 0 And 9999999999),
    Borc_Siniri_Kurus Integer Not Null Check (Borc_Siniri_Kurus Between 0 And 999999999999),
    Kayip_Esik_Gun Integer Not Null Default 30 Check (Kayip_Esik_Gun Between 1 And 32767),
    Max_Ihtar Integer Not Null Default 3 Check (Max_Ihtar Between 0 And 32767),
    Kayipta_Otomatik_Yasakla Integer Not Null Default 1 Check (Kayipta_Otomatik_Yasakla In (0, 1)),
    Onayli Integer Not Null Default 0 Check (Onayli In (0, 1)),
    Foreign Key (Uye_Turu_Id) References Uye_Turu (Uye_Turu_Id)
) Strict;

Create Table Uye (
    Uye_Id Integer Primary Key,
    Hesap_Id Text Unique,
    Uye_Turu_Id Integer Not Null,
    Kart_No Text Not Null Unique Check (Length(Trim(Kart_No)) Between 1 And 20),
    Ad_Soyad Text Not Null Check (Length(Trim(Ad_Soyad)) Between 1 And 120),
    Durum Text Not Null Default 'aktif' Check (Durum In ('aktif', 'pasif', 'yasakli')),
    Foreign Key (Hesap_Id) References "AspNetUsers" ("Id"),
    Foreign Key (Uye_Turu_Id) References Uye_Turu (Uye_Turu_Id)
) Strict;

Create Index Ix_Uye_Turu On Uye (Uye_Turu_Id);

Create Table Personel (
    Personel_Id Integer Primary Key,
    Hesap_Id Text Not Null Unique,
    Ad_Soyad Text Not Null Check (Length(Trim(Ad_Soyad)) Between 1 And 120),
    Aktif Integer Not Null Default 1 Check (Aktif In (0, 1)),
    Foreign Key (Hesap_Id) References "AspNetUsers" ("Id")
) Strict;

-- ============================================================
-- 3. DOLAŞIM, BORÇ, ÖDEME VE İHTAR
-- ============================================================

Create Table Odunc (
    Odunc_Id Integer Primary Key,
    Istek_Id Text Not Null Unique Check (Length(Istek_Id) = 36),
    Uye_Id Integer Not Null,
    Nusha_Id Integer Not Null,
    Kural_Id Integer Not Null,
    Veren_Id Integer Not Null,
    Iade_Alan_Id Integer,
    Verilis_Zamani Integer Not Null Default (Unixepoch()),
    Verilis_Tarihi Text Not Null Check (Date(Verilis_Tarihi, '+0 days') Is Verilis_Tarihi),
    Son_Teslim Text Not Null Check (Date(Son_Teslim, '+0 days') Is Son_Teslim),
    Iade_Zamani Integer,
    Gunluk_Ceza_Kurus Integer Not Null Check (Gunluk_Ceza_Kurus Between 0 And 9999999999),
    Check (Son_Teslim > Verilis_Tarihi),
    Check ((Iade_Zamani Is Null) = (Iade_Alan_Id Is Null)),
    Check (Iade_Zamani Is Null Or Iade_Zamani >= Verilis_Zamani),
    Foreign Key (Uye_Id) References Uye (Uye_Id),
    Foreign Key (Nusha_Id) References Nusha (Nusha_Id),
    Foreign Key (Kural_Id) References Kural (Kural_Id),
    Foreign Key (Veren_Id) References Personel (Personel_Id),
    Foreign Key (Iade_Alan_Id) References Personel (Personel_Id)
) Strict;

Create Unique Index Uq_Odunc_Acik_Nusha On Odunc (Nusha_Id) Where Iade_Zamani Is Null;
Create Index Ix_Odunc_Uye_Gecmis On Odunc (Uye_Id, Verilis_Zamani Desc);
Create Index Ix_Odunc_Acik_Son_Teslim On Odunc (Son_Teslim) Where Iade_Zamani Is Null;

Create Table Borc (
    Borc_Id Integer Primary Key,
    Odunc_Id Integer Not Null Unique,
    Tutar_Kurus Integer Not Null Check (Tutar_Kurus > 0),
    Kesinlesme_Zamani Integer Not Null,
    Foreign Key (Odunc_Id) References Odunc (Odunc_Id)
) Strict;

Create Table Borc_Odeme (
    Borc_Odeme_Id Integer Primary Key,
    Borc_Id Integer Not Null,
    Personel_Id Integer Not Null,
    Belge_No Text Not Null Unique Check (Length(Trim(Belge_No)) Between 1 And 80),
    Tutar_Kurus Integer Not Null Check (Tutar_Kurus > 0),
    Kayit_Zamani Integer Not Null Default (Unixepoch()),
    Foreign Key (Borc_Id) References Borc (Borc_Id),
    Foreign Key (Personel_Id) References Personel (Personel_Id)
) Strict;

Create Index Ix_Borc_Odeme_Borc On Borc_Odeme (Borc_Id);

-- Üye ihtarları ve görevli notları (hasar, gecikme, kayıp veya genel ihtar)
-- Silme yerine Aktif = 0 ile geri çekilir, geçmiş korunur.
Create Table Ihtar (
    Ihtar_Id Integer Primary Key,
    Uye_Id Integer Not Null,
    Odunc_Id Integer,
    Personel_Id Integer Not Null,
    Tur Text Not Null Check (Tur In ('hasar', 'gecikme', 'kayip', 'diger')),
    Aciklama Text Not Null Check (Length(Trim(Aciklama)) Between 1 And 500),
    Zaman Integer Not Null Default (Unixepoch()),
    Aktif Integer Not Null Default 1 Check (Aktif In (0, 1)),
    Foreign Key (Uye_Id) References Uye (Uye_Id),
    Foreign Key (Odunc_Id) References Odunc (Odunc_Id),
    Foreign Key (Personel_Id) References Personel (Personel_Id)
) Strict;

Create Index Ix_Ihtar_Uye On Ihtar (Uye_Id, Zaman Desc);
Create Index Ix_Ihtar_Odunc On Ihtar (Odunc_Id) Where Odunc_Id Is Not Null;

-- ============================================================
-- 4. DENETİM KAYDI (Islem_Kaydi)
-- ============================================================

Create Table Islem_Kaydi (
    Islem_Kaydi_Id Integer Primary Key,
    Hesap_Id Text,
    Varlik Text Not Null Check (Length(Trim(Varlik)) Between 1 And 40),
    Varlik_Id Text Not Null Check (Length(Trim(Varlik_Id)) Between 1 And 80),
    Islem Text Not Null Check (Length(Trim(Islem)) Between 1 And 32),
    Zaman Integer Not Null Default (Unixepoch()),
    Ayrinti Text Not Null Default '{}' Check (Json_Valid(Ayrinti) And Json_Type(Ayrinti) = 'object'),
    Foreign Key (Hesap_Id) References "AspNetUsers" ("Id")
) Strict;

Create Index Ix_Islem_Kaydi_Varlik On Islem_Kaydi (Varlik, Varlik_Id, Zaman Desc);

-- ============================================================
-- 5. GÖRÜNÜMLER (Views)
-- ============================================================

Create View V_Nusha_Durumu As
Select N.Nusha_Id, N.Kitap_Id, N.Barkod, N.Raf_No, N.Fiziksel_Durum,
       Case
           When N.Fiziksel_Durum <> 'kullanilabilir' Then N.Fiziksel_Durum
           When O.Odunc_Id Is Not Null Then 'oduncte'
           Else 'rafta'
       End As Durum,
       O.Son_Teslim
From Nusha As N
Left Join Odunc As O On O.Nusha_Id = N.Nusha_Id And O.Iade_Zamani Is Null;

Create View V_Kesin_Borc As
Select B.Borc_Id, O.Uye_Id, B.Odunc_Id, B.Tutar_Kurus,
       Coalesce(Sum(P.Tutar_Kurus), 0) As Odenen_Kurus,
       B.Tutar_Kurus - Coalesce(Sum(P.Tutar_Kurus), 0) As Kalan_Kurus
From Borc As B
Join Odunc As O On O.Odunc_Id = B.Odunc_Id
Left Join Borc_Odeme As P On P.Borc_Id = B.Borc_Id
Group By B.Borc_Id, O.Uye_Id, B.Odunc_Id, B.Tutar_Kurus;

-- ============================================================
-- 6. TETİKLEYİCİLER (Triggers — INSERT ve UPDATE Korumaları)
-- ============================================================

Create Trigger Trg_Borc_Iade_Kontrolu
Before Insert On Borc
When Not Exists (
    Select 1 From Odunc
    Where Odunc_Id = New.Odunc_Id And Iade_Zamani = New.Kesinlesme_Zamani
)
Begin
    Select Raise(Abort, 'Borç ancak iade tamamlandığında kesinleşir.');
End;

Create Trigger Trg_Borc_Iade_Kontrolu_Update
Before Update Of Odunc_Id, Kesinlesme_Zamani On Borc
When Not Exists (
    Select 1 From Odunc
    Where Odunc_Id = New.Odunc_Id And Iade_Zamani = New.Kesinlesme_Zamani
)
Begin
    Select Raise(Abort, 'Borç kesinleşme zamanı iade zamanıyla eşleşmelidir.');
End;

Create Trigger Trg_Borc_Tutar_Kontrolu_Update
Before Update Of Tutar_Kurus On Borc
When New.Tutar_Kurus < (
    Select Coalesce(Sum(Tutar_Kurus), 0) From Borc_Odeme Where Borc_Id = New.Borc_Id
)
Begin
    Select Raise(Abort, 'Borç tutarı ödenen toplamın altına düşürülemez.');
End;

Create Trigger Trg_Odunc_Borc_Kilidi_Update
Before Update Of Iade_Zamani On Odunc
When Exists (
    Select 1 From Borc
    Where Odunc_Id = Old.Odunc_Id And Kesinlesme_Zamani Is Not New.Iade_Zamani
)
Begin
    Select Raise(Abort, 'Kesinleşmiş borcu olan ödüncün iade zamanı değiştirilemez.');
End;

Create Trigger Trg_Odunc_Ihtar_Uye_Kilidi_Update
Before Update Of Uye_Id On Odunc
When Exists (
    Select 1 From Ihtar
    Where Odunc_Id = Old.Odunc_Id And Uye_Id <> New.Uye_Id
)
Begin
    Select Raise(Abort, 'İhtara bağlı ödünç başka üyeye aktarılamaz.');
End;

Create Trigger Trg_Odeme_Bakiye_Kontrolu
Before Insert On Borc_Odeme
When New.Tutar_Kurus > (
    Select Kalan_Kurus From V_Kesin_Borc Where Borc_Id = New.Borc_Id
)
Begin
    Select Raise(Abort, 'Ödeme kalan borcu aşamaz.');
End;

Create Trigger Trg_Odeme_Bakiye_Kontrolu_Update
Before Update Of Borc_Id, Tutar_Kurus On Borc_Odeme
When (
    New.Borc_Id = Old.Borc_Id
    And (New.Tutar_Kurus - Old.Tutar_Kurus) > (
        Select Kalan_Kurus From V_Kesin_Borc Where Borc_Id = New.Borc_Id
    )
) Or (
    New.Borc_Id <> Old.Borc_Id
    And New.Tutar_Kurus > (
        Select Kalan_Kurus From V_Kesin_Borc Where Borc_Id = New.Borc_Id
    )
)
Begin
    Select Raise(Abort, 'Güncellenen ödeme kalan borcu aşamaz.');
End;

Create Trigger Trg_Ihtar_Odunc_Uye_Kontrolu
Before Insert On Ihtar
When New.Odunc_Id Is Not Null
And Not Exists (
    Select 1 From Odunc
    Where Odunc_Id = New.Odunc_Id And Uye_Id = New.Uye_Id
)
Begin
    Select Raise(Abort, 'İhtarın ödünç kaydı ilgili üyeye ait olmalıdır.');
End;

Create Trigger Trg_Ihtar_Odunc_Uye_Kontrolu_Update
Before Update Of Uye_Id, Odunc_Id On Ihtar
When New.Odunc_Id Is Not Null
And Not Exists (
    Select 1 From Odunc
    Where Odunc_Id = New.Odunc_Id And Uye_Id = New.Uye_Id
)
Begin
    Select Raise(Abort, 'İhtarın ödünç kaydı ilgili üyeye ait olmalıdır.');
End;

-- Şema sürüm izleme (ilerideki artımlı şema güncellemeleri için)
Pragma User_Version = 1;

-- ============================================================
-- 7. UYGULAMA KURALI NOTLARI
-- ============================================================
-- - Ödünç, iade, ödeme ve ihtar yazma kontrolleri BEGIN IMMEDIATE başladıktan sonra yapılır.
-- - Açık gecikme sorgusunda API, Europe/Istanbul yerel tarihini parametre verir:
--   Where Iade_Zamani Is Null And Son_Teslim < @Bugun
-- - Gecikme günleri = Europe/Istanbul yerel takvim tarih farkı.
-- - Açık gecikme tahmini + V_Kesin_Borc.Kalan_Kurus toplamı ödünç borç sınırı kontrolünü besler.
-- - İade anında kesinleşen tutar Borc tablosuna yazılır (Kesinlesme_Zamani = Iade_Zamani).
-- - Kayıp eşiği (Kural.Kayip_Esik_Gun) aşılan açık ödünçlerde Nusha.Fiziksel_Durum = 'kayip'
--   olarak işaretlenebilir; kitap sonradan iade edilirse Fiziksel_Durum tekrar 'kullanilabilir'
--   veya 'hasarli' durumuna döner.

Commit;
