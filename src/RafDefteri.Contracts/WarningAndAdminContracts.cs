// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

namespace RafDefteri.Contracts;

public sealed record WarningDto(
    long IhtarId,
    long UyeId,
    string KartNo,
    string UyeAdSoyad,
    long? OduncId,
    long PersonelId,
    string PersonelAdSoyad,
    string Tur,
    string Aciklama,
    long Zaman,
    bool Aktif);

public sealed record CreateWarningRequest(
    long UyeId,
    long? OduncId,
    string Tur,
    string Aciklama,
    bool UyeyiYasakla = false);

public sealed record WarningCreatedDto(
    WarningDto Ihtar,
    string UyeDurumu,
    int AktifIhtarSayisi,
    bool OtomatikYasaklandi)
{
    public bool? YeniYasakUygulandi { get; init; }
}

public sealed record DeactivateWarningRequest(
    string? Aciklama = null);

public sealed record StaffDto(
    long PersonelId,
    string HesapId,
    string AdSoyad,
    string UserName,
    string? Email,
    string Rol,
    bool Aktif);

public sealed record CreateStaffRequest(
    string AdSoyad,
    string UserName,
    string Email,
    string Password,
    string Rol);

public sealed record UpdateStaffRequest(
    string AdSoyad,
    bool Aktif,
    string Rol);

public sealed record AuditLogDto(
    long IslemKaydiId,
    string? HesapId,
    string? UserName,
    string Varlik,
    string VarlikId,
    string Islem,
    long Zaman,
    string AyrintiJson);
