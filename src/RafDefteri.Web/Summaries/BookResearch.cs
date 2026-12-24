// SPDX-License-Identifier: MIT
using Microsoft.Extensions.Configuration;
using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Summaries;

public sealed record BookSource(string Name, string Url, string Text);

public sealed class BookResearch(HttpClient client, IConfiguration config)
{
    public bool HasSearch => Uri.TryCreate(config["Summaries:SearXngUrl"], UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https" && uri.UserInfo == "";

    public async Task<List<BookSource>> Find(BookDetailDto book, CancellationToken ct)
    {
        var author = book.Yazarlar.FirstOrDefault()?.AdSoyad ?? "";
        if (HasSearch)
        {
            var hits = await Search(book.Baslik, author, ct);
            if (hits.Count >= 2 && hits.Sum(x => x.Text.Length) >= 280) return hits;
        }
        return await Wikipedia(book.Baslik, author, ct);
    }

    private async Task<JsonElement> Fetch(string url, CancellationToken ct)
    {
        try
        {
            using var response = await client.GetAsync(url, ct);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException) { }
        return default;
    }

    private static string Clean(string text) =>
        Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]{0,300}>", "")), @"\s+", " ").Trim();

    private static string Key(string text) =>
        Regex.Replace(text.Replace('İ','i').Replace('ı','i').ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();

    private static string Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

    private async Task<List<BookSource>> Search(string title, string author, CancellationToken ct)
    {
        var query = Uri.EscapeDataString($"\"{title}\" {author} kitap konusu roman özeti");
        var root = await Fetch($"{config["Summaries:SearXngUrl"]!.TrimEnd('/')}/search?format=json&language=tr-TR&q={query}",ct);
        List<BookSource> result = [];
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("results",out var rows)
            || rows.ValueKind != JsonValueKind.Array) return result;
        var surname = Key(author).Split(' ')[^1];
        foreach (var row in rows.EnumerateArray())
        {
            var text = Clean(Field(row,"content"));
            var heading = Clean(Field(row,"title"));
            var key = " " + Key(heading + " " + text) + " ";
            if (!Uri.TryCreate(Field(row,"url"),UriKind.Absolute,out var url) || url.Scheme is not ("https" or "http")
                || url.UserInfo.Length > 0 || text.Length < 60 || !key.Contains(" "+Key(title)+" ")
                || (surname.Length > 0 && !key.Contains(" "+surname))
                || Regex.IsMatch(Key(heading), @"\b(film|filmi|fragman|satın al|pdf indir|dizi|devam kitabı)\b")
                || result.Any(x => x.Name == url.Host || x.Text == text)) continue;
            result.Add(new(url.Host,url.AbsoluteUri,text[..Math.Min(text.Length,450)]));
            if (result.Count == 4) break;
        }
        return result;
    }

    private async Task<List<BookSource>> Wikipedia(string title, string author, CancellationToken ct)
    {
        const string api = "https://tr.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&prop=extracts&explaintext=1&";
        title = title.Replace('|',' ').Trim();
        var names = Uri.EscapeDataString($"{title}|{title} (roman)|{title} (kitap)");
        var root = await Fetch(api+"redirects=1&exlimit=3&exintro=1&titles="+names,ct);
        static JsonElement[] Pages(JsonElement data) => data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty("query",out var query) && query.ValueKind==JsonValueKind.Object &&
            query.TryGetProperty("pages",out var pages) && pages.ValueKind==JsonValueKind.Array
                ? pages.EnumerateArray().ToArray() : [];
        var matches = Pages(root).Where(page => {
            var intro = Key(Field(page,"extract"));
            return !intro.Contains("anlamlara gelebilir") && !intro.Contains("anlam ayrımı")
                && Regex.IsMatch(intro[..Math.Min(600,intro.Length)],@"\b(roman|kitap|öykü|hik[aâ]ye|novella|şiir|eser|edebiyat)")
                && (author.Length == 0 || intro.Contains(Key(author).Split(' ')[^1]));
        }).ToArray();
        if (matches.Length != 1 || !matches[0].TryGetProperty("pageid",out var pid) || pid.ValueKind != JsonValueKind.Number || !pid.TryGetInt64(out var id)) return [];
        var intro = Field(matches[0],"extract");
        var full = Field(Pages(await Fetch(api+"pageids="+id,ct)).FirstOrDefault(),"extract");
        var plot = Regex.Match(full,@"(?im)^==+[ \t]*(?:Konusu ve özeti|Konu(?:su)?|Özet(?:i)?|Olay örgüsü)[ \t]*==+[ \t]*\r?$\n(?<body>[\s\S]*?)(?=^==|\z)").Groups["body"].Value;
        if (plot.Length < 240)
        {
            var extra = full.Split('\n').Where(line => Regex.IsMatch(line,@"^(Romanda |Romanın (distopik|ana|baş|konusu|kahramanı)|Kitabın (konusu|kahramanı)|Eserde |Hikâyede )") && !intro.Contains(line));
            plot = intro + " " + string.Join(' ',extra);
        }
        var text = Clean(plot);
        return text.Length < 180 ? [] : [new("Vikipedi · "+Field(matches[0],"title"),$"https://tr.wikipedia.org/?curid={id}",text[..Math.Min(1500,text.Length)])];
    }
}
