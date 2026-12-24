// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

namespace RafDefteri.Web;

public static class CoverArt
{
    // Demo ISBNs are synthetic. Keep artwork tied to the work, not its database id.
    public static string? Url(string title, string author) => (title.Trim(), author.Trim()) switch
    {
        ("Suç ve Ceza", "Fyodor Dostoyevski") => "/images/covers/0.jpg",
        ("1984", "George Orwell") => "/images/covers/1.jpg",
        ("Hayvan Çiftliği", "George Orwell") => "/images/covers/2.jpg",
        ("Cesur Yeni Dünya", "Aldous Huxley") => "/images/covers/3.jpg",
        ("Fahrenheit 451", "Ray Bradbury") => "/images/covers/4.jpg",
        ("Biz", "Yevgeni Zamyatin") => "/images/covers/5.jpg",
        ("Otomatik Portakal", "Anthony Burgess") => "/images/covers/6.jpg",
        ("Körlük", "José Saramago") => "/images/covers/7.jpg",
        ("Dava", "Franz Kafka") => "/images/covers/8.jpg",
        ("Dönüşüm", "Franz Kafka") => "/images/covers/9.jpg",
        ("Şato", "Franz Kafka") => "/images/covers/10.jpg",
        ("Yabancı", "Albert Camus") => "/images/covers/11.jpg",
        ("Veba", "Albert Camus") => "/images/covers/12.jpg",
        ("Karamazov Kardeşler", "Fyodor Dostoyevski") => "/images/covers/13.jpg",
        ("Yeraltından Notlar", "Fyodor Dostoyevski") => "/images/covers/14.jpg",
        ("Kumarbaz", "Fyodor Dostoyevski") => "/images/covers/15.jpg",
        ("Savaş ve Barış", "Lev Tolstoy") => "/images/covers/16.jpg",
        ("Anna Karenina", "Lev Tolstoy") => "/images/covers/17.jpg",
        ("İnsan Ne İle Yaşar?", "Lev Tolstoy") => "/images/covers/18.jpg",
        ("İvan İlyiç'in Ölümü", "Lev Tolstoy") => "/images/covers/19.jpg",
        ("Sefiller", "Victor Hugo") => "/images/covers/20.jpg",
        ("İki Şehrin Hikâyesi", "Charles Dickens") => "/images/covers/21.jpg",
        ("Monte Kristo Kontu", "Alexandre Dumas") => "/images/covers/22.jpg",
        ("Don Kişot", "Miguel de Cervantes") => "/images/covers/23.jpg",
        ("Frankenstein", "Mary Shelley") => "/images/covers/24.jpg",
        ("Dracula", "Bram Stoker") => "/images/covers/25.jpg",
        ("Dune", "Frank Herbert") => "/images/covers/26.jpg",
        ("Vakıf", "Isaac Asimov") => "/images/covers/27.jpg",
        ("Ben, Robot", "Isaac Asimov") => "/images/covers/28.jpg",
        ("2001: Bir Uzay Destanı", "Arthur C. Clarke") => "/images/covers/29.jpg",
        ("Solaris", "Stanisław Lem") => "/images/covers/30.jpg",
        ("Mülksüzler", "Ursula K. Le Guin") => "/images/covers/31.jpg",
        ("Karanlığın Sol Eli", "Ursula K. Le Guin") => "/images/covers/32.jpg",
        ("Otostopçunun Galaksi Rehberi", "Douglas Adams") => "/images/covers/33.jpg",
        ("Mezbaha Beş", "Kurt Vonnegut") => "/images/covers/34.jpg",
        ("Gülün Adı", "Umberto Eco") => "/images/covers/35.jpg",
        ("Usta ile Margarita", "Mihail Bulgakov") => "/images/covers/36.jpg",
        ("Yüzyıllık Yalnızlık", "Gabriel García Márquez") => "/images/covers/37.jpg",
        ("Fareler ve İnsanlar", "John Steinbeck") => "/images/covers/38.jpg",
        ("Gazap Üzümleri", "John Steinbeck") => "/images/covers/39.jpg",
        ("Martin Eden", "Jack London") => "/images/covers/40.jpg",
        ("Beyaz Diş", "Jack London") => "/images/covers/41.jpg",
        ("Satranç", "Stefan Zweig") => "/images/covers/42.jpg",
        ("Bilinmeyen Bir Kadının Mektubu", "Stefan Zweig") => "/images/covers/43.jpg",
        ("Siddhartha", "Hermann Hesse") => "/images/covers/44.jpg",
        ("Bozkırkurdu", "Hermann Hesse") => "/images/covers/45.jpg",
        ("Şeker Portakalı", "José Mauro de Vasconcelos") => "/images/covers/46.jpg",
        ("Tutunamayanlar", "Oğuz Atay") => "/images/covers/47.jpg",
        ("Saatleri Ayarlama Enstitüsü", "Ahmet Hamdi Tanpınar") => "/images/covers/48.jpg",
        ("Aylak Adam", "Yusuf Atılgan") => "/images/covers/49.jpg",
        _ => null
    };
}
