// SPDX-License-Identifier: MIT
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using RafDefteri.Contracts;
using RafDefteri.Web.Summaries;
using Xunit;

namespace RafDefteri.Tests;

public sealed class BookResearchTests
{
    private static readonly BookDetailDto Book = new(2, "1984", null, null, null, null, null,
        true, [new(1, "George Orwell")], 1, 1, "Private edit");

    private sealed class Reply(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(respond(request));
    }

    private static HttpResponseMessage Json(object data) => new() { Content = JsonContent.Create(data) };

    [Fact]
    public async Task Search_failure_uses_matching_Wikipedia_book_only()
    {
        var config = new ConfigurationManager { ["Summaries:SearXngUrl"] = "http://localhost:8888" };
        var intro = "George Orwell tarafından yazılmış roman. " + new string('a', 200);
        using var client = new HttpClient(new Reply(request => request.RequestUri!.Host == "localhost"
            ? new(HttpStatusCode.Forbidden)
            : Json(new { query = new { pages = new[] {
                new { pageid = 1, title = "1984", extract = "Bir yıl." },
                new { pageid = 2, title = "Bin Dokuz Yüz Seksen Dört", extract = intro }
            } } })));
        var source = Assert.Single(await new BookResearch(client,config).Find(Book,default));
        Assert.EndsWith("curid=2",source.Url);
        Assert.Empty(await new BookResearch(client,config).Find(Book with { Yazarlar = [new(2,"Başka Yazar")] },default));
    }

    [Fact]
    public async Task Draft_needs_sources_and_can_retry_without_sending_editor_text()
    {
        int calls = 0;
        string result = string.Join(" ",Enumerable.Repeat("kelime",100))+".";
        using var client = new HttpClient(new Reply(request => {
            Assert.Null(request.Headers.Authorization);
            Assert.DoesNotContain("Private edit",request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            return ++calls == 1 ? new(HttpStatusCode.TooManyRequests)
                : Json(new {choices = new[]{new {finish_reason="stop", message=new {content=result}}}});
        }));
        var service = new BookDrafts(client);
        Assert.Null(await service.Generate(Book,[],default));
        Assert.Equal(0,calls);
        var draft = await service.Generate(Book,[new("Test","https://example.org","Kaynak")],default);
        Assert.Equal("Kilo",draft?.Provider);
        Assert.True(draft!.InRange);
        Assert.Equal(2,calls);
    }
}
