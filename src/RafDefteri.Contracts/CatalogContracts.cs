// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

namespace RafDefteri.Contracts;

public sealed record AuthorDto(
    long YazarId,
    string AdSoyad,
    bool Aktif,
    int KitapSayisi);

public sealed record AuthorBookItemDto(
    long KitapId,
    string Baslik,
    string? Isbn,
    string? Baski,
    int? YayinYili,
    int? BaskiYili,
    string? Konu,
    bool Aktif);

public sealed record AuthorDetailDto(
    long YazarId,
    string AdSoyad,
    bool Aktif,
    IReadOnlyList<AuthorBookItemDto> Kitaplar);

public sealed record CreateAuthorRequest(
    string AdSoyad);

public sealed record UpdateAuthorRequest(
    string AdSoyad,
    bool Aktif);

public sealed record AuthorRefDto(
    long YazarId,
    string AdSoyad)
{
    public bool Aktif { get; init; } = true;
}

public sealed record SetBookAvailabilityRequest(bool Aktif);

public sealed record BookSummaryDto(
    long KitapId,
    string Baslik,
    string? Isbn,
    string? Baski,
    int? YayinYili,
    int? BaskiYili,
    string? Konu,
    bool Aktif,
    IReadOnlyList<AuthorRefDto> Yazarlar,
    int ToplamNusha,
    int RaftakiNusha,
    string? RafNo = null);

public sealed record BookDetailDto(
    long KitapId,
    string Baslik,
    string? Isbn,
    string? Baski,
    int? YayinYili,
    int? BaskiYili,
    string? Konu,
    bool Aktif,
    IReadOnlyList<AuthorRefDto> Yazarlar,
    int ToplamNusha,
    int RaftakiNusha,
    string? Ozet = null);

public sealed record SetBookSummaryRequest(
    [property: System.Text.Json.Serialization.JsonRequired] string? Ozet);

public sealed record CreateBookRequest(
    string Baslik,
    string? Isbn,
    string? Baski,
    int? YayinYili,
    int? BaskiYili,
    string? Konu,
    IReadOnlyList<long> YazarIds);

public sealed record UpdateBookRequest(
    string Baslik,
    string? Isbn,
    string? Baski,
    int? YayinYili,
    int? BaskiYili,
    string? Konu,
    bool Aktif,
    IReadOnlyList<long> YazarIds);

public sealed record CopyStatusDto(
    long NushaId,
    long KitapId,
    string Barkod,
    string RafNo,
    string FizikselDurum,
    string Durum,
    string? SonTeslim);

public sealed record OpenLoanBriefDto(
    long OduncId,
    long UyeId,
    string KartNo,
    string UyeAdSoyad,
    string VerilisTarihi,
    string SonTeslim,
    int GecikmeGun,
    long TahminiCezaKurus);

public sealed record CopyLookupDto(
    CopyStatusDto Nusha,
    string KitapBaslik,
    string? Isbn,
    bool KitapAktif,
    OpenLoanBriefDto? AcikOdunc);

public sealed record CreateCopyRequest(
    string Barkod,
    string RafNo,
    string? FizikselDurum = null);

public sealed record UpdateCopyRequest(
    string RafNo,
    string FizikselDurum);
