// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

namespace RafDefteri.Contracts;

public sealed record CreateLoanRequest(
    string RequestId,
    string CardNumber,
    string Barcode,
    int? SureGun = null);

public sealed record LoanCreatedDto(
    long OduncId,
    string IstekId,
    long UyeId,
    string KartNo,
    long NushaId,
    string Barkod,
    string KitapBaslik,
    long VerilisZamani,
    string VerilisTarihi,
    string SonTeslim,
    long GunlukCezaKurus);

public sealed record LoanListItemDto(
    long OduncId,
    string IstekId,
    long UyeId,
    string KartNo,
    string UyeAdSoyad,
    long NushaId,
    string Barkod,
    long KitapId,
    string KitapBaslik,
    string FizikselDurum,
    long VerenId,
    string VerenAdSoyad,
    long? IadeAlanId,
    string? IadeAlanAdSoyad,
    long VerilisZamani,
    string VerilisTarihi,
    string SonTeslim,
    long? IadeZamani,
    long GunlukCezaKurus,
    int GecikmeGun,
    long TahminiVeyaKesinCezaKurus,
    long? BorcId)
{
    public string? IadeFizikselDurum { get; init; }
}

public sealed record MemberLoanDto(
    long OduncId,
    long KitapId,
    string KitapBaslik,
    string Barkod,
    string VerilisTarihi,
    string SonTeslim,
    long? IadeZamani,
    long GunlukCezaKurus,
    int GecikmeGun,
    long TahminiVeyaKesinCezaKurus,
    bool Gecikmede);

public sealed record ReturnWarningInput(
    string Tur,
    string Aciklama);

public sealed record ReturnLoanRequest(
    string? FizikselDurum = null,
    ReturnWarningInput? Ihtar = null,
    bool UyeyiYasakla = false);

public sealed record ReturnByBarcodeRequest(
    string Barcode,
    string? FizikselDurum = null,
    ReturnWarningInput? Ihtar = null,
    bool UyeyiYasakla = false);

public sealed record LoanReturnResultDto(
    long OduncId,
    long NushaId,
    string Barkod,
    long UyeId,
    long IadeZamani,
    int GecikmeGun,
    long CezaKurus,
    long? BorcId,
    string YeniFizikselDurum,
    long? OlusturulanIhtarId,
    string UyeDurumu,
    bool OtomatikYasaklandi)
{
    public bool? YeniYasakUygulandi { get; init; }
}

public sealed record LostLoanDto(
    long OduncId, long NushaId, string Barkod, string KitapBaslik, long UyeId, string KartNo,
    string UyeAdSoyad, string UyeDurumu, string SonTeslim, int GecikmeGun, int KayipEsikGun, bool KayiptaYasakla);

public sealed record MarkLostRequest(IReadOnlyList<long> LoanIds);

public sealed record MarkOverdueLostResultDto(
    int MarkedCount,
    IReadOnlyList<string> MarkedBarcodes,
    IReadOnlyList<long> AutoBannedMemberIds)
{
    public IReadOnlyList<LostLoanDto> Loans { get; init; } = [];
}

public sealed record DebtPaymentItemDto(
    long BorcOdemeId,
    long PersonelId,
    string PersonelAdSoyad,
    string BelgeNo,
    long TutarKurus,
    long KayitZamani);

public sealed record DebtDetailDto(
    long BorcId,
    long UyeId,
    string KartNo,
    string UyeAdSoyad,
    long OduncId,
    string Barkod,
    string KitapBaslik,
    long TutarKurus,
    long OdenenKurus,
    long KalanKurus,
    long KesinlesmeZamani,
    IReadOnlyList<DebtPaymentItemDto> Odemeler);

public sealed record MyDebtsDto(
    long ToplamKesinKalanKurus,
    long AcikGecikmeTahminiKurus,
    long? BorcSiniriKurus,
    IReadOnlyList<DebtDetailDto> Borclar);

public sealed record CreateDebtPaymentRequest(
    string BelgeNo,
    long TutarKurus);

public sealed record DebtPaymentResultDto(
    long BorcOdemeId,
    long BorcId,
    string BelgeNo,
    long TutarKurus,
    long KalanKurus,
    long KayitZamani);
