// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

namespace RafDefteri.Contracts;

public sealed record RuleDto(
    long KuralId,
    long UyeTuruId,
    int MaxKitap,
    int SureGun,
    long GunlukCezaKurus,
    long BorcSiniriKurus,
    int KayipEsikGun,
    int MaxIhtar,
    bool KayiptaOtomatikYasakla,
    bool Onayli)
{
    public IReadOnlyList<AffectedMemberDto> YeniYasaklananUyeler { get; init; } = [];
}

public sealed record AffectedMemberDto(long UyeId, string KartNo, string AdSoyad);

public sealed record UpdateRuleRequest(
    int MaxKitap,
    int SureGun,
    long GunlukCezaKurus,
    long BorcSiniriKurus,
    int KayipEsikGun,
    int MaxIhtar,
    bool KayiptaOtomatikYasakla,
    bool Onayli);

public sealed record MemberTypeWithRuleDto(
    long UyeTuruId,
    string Ad,
    RuleDto? Kural);

public sealed record CreateMemberTypeRequest(
    string Ad);

public sealed record MemberSummaryDto(
    long UyeId,
    string KartNo,
    string AdSoyad,
    string Durum,
    long UyeTuruId,
    string UyeTuruAd,
    bool HesapBagli,
    int AktifOduncSayisi,
    long KalanBorcKurus,
    int AktifIhtarSayisi);

public sealed record MemberDetailDto(
    long UyeId,
    string? HesapId,
    string? UserName,
    string? Email,
    string KartNo,
    string AdSoyad,
    string Durum,
    long UyeTuruId,
    string UyeTuruAd,
    RuleDto? Kural,
    int AktifOduncSayisi,
    long KesinKalanBorcKurus,
    long AcikGecikmeTahminiKurus,
    int AktifIhtarSayisi,
    long? KayitZamani)
{
    public MemberBanDto? YasakBilgisi { get; init; }
}

public sealed record MemberBanDto(string Neden, long Zaman, string? PersonelAdSoyad, long? OduncId);

public sealed record MemberNotificationDto(long Id, string Tur, string Aciklama, long Zaman);

public sealed record CreateMemberRequest(
    string KartNo,
    string AdSoyad,
    long UyeTuruId,
    string? Durum = null);

public sealed record UpdateMemberRequest(
    string AdSoyad,
    long UyeTuruId,
    string Durum);

public sealed record LinkMemberAccountRequest(
    string UserName,
    string Email,
    string Password);

public sealed record LinkMemberAccountResponse(
    long MemberId,
    string AccountId,
    string UserName,
    string Email);

public sealed record MyProfileDto(
    long UyeId,
    string KartNo,
    string AdSoyad,
    string Durum,
    string UyeTuruAd,
    RuleDto? Kural,
    int AktifOduncSayisi,
    long ToplamKalanBorcKurus,
    long AcikGecikmeTahminiKurus,
    int AktifIhtarSayisi,
    long? KayitZamani);
