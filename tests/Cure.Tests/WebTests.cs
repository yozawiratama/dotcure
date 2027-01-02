using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

/// <summary>CureWeb.cs fills in one part of the shipped CureApp; the rest is not needed here.</summary>
internal static partial class CureApp
{
    static partial void MapWeb(WebApplication app);
}

namespace Cure.Tests
{
    /// <summary>The shipped eng/build/CureWeb.cs, compiled into this project and run without a network.</summary>
    public class WebTests
    {
        private static readonly string[] SinglePage = ["index.html", "index.html.br", "assets/a-1.js", "assets/a-1.js.br", "logo.png"];
        private static readonly string[] Pages = ["index.html", "404.html", "about.html", "about/data.json", "docs/index.html", "_app/immutable/x.js", "notes.br", "en/index.html", "en/404.html"];

        private static async Task<(int Status, string Body, IHeaderDictionary Headers)> Get(string[] files, string path, string? accept = null, string method = "GET")
        {
            // Each file holds its own name, so the body tells which one was sent.
            var site = new CureWeb.Site(files.Select(f => CureWeb.Prefix + f), name => new MemoryStream(Encoding.UTF8.GetBytes(name[CureWeb.Prefix.Length..])));
            var context = new DefaultHttpContext();
            context.Request.Method = method;
            context.Request.Path = path;
            if (accept is not null) context.Request.Headers.AcceptEncoding = accept;
            var body = new MemoryStream();
            context.Response.Body = body;
            await site.ServeAsync(context);
            return (context.Response.StatusCode, Encoding.UTF8.GetString(body.ToArray()), context.Response.Headers);
        }

        [Theory]
        [InlineData("/", 200, "index.html")]
        [InlineData("/some/route", 200, "index.html")]
        [InlineData("/missing.js", 404, "")]
        [InlineData("/api/nope", 404, "")]
        [InlineData("/assets/a-1.js.br", 404, "")]
        public async Task Without_a_404_page_an_unknown_address_belongs_to_the_client_side_router(string path, int status, string body)
        {
            var r = await Get(SinglePage, path);
            Assert.Equal((status, body), (r.Status, r.Body));
        }

        [Theory]
        [InlineData("/", 200, "index.html")]
        [InlineData("/about", 200, "about.html")]
        [InlineData("/about/", 200, "about.html")]
        [InlineData("/docs", 200, "docs/index.html")]
        [InlineData("/nope", 404, "404.html")]
        [InlineData("/404.html", 404, "404.html")]
        [InlineData("/en", 200, "en/index.html")]
        [InlineData("/en/nope/deeper", 404, "en/404.html")]
        [InlineData("/docs/nope", 404, "404.html")]
        [InlineData("/missing.js", 404, "")]
        [InlineData("/api/nope", 404, "")]
        [InlineData("/../appsettings", 404, "404.html")]
        [InlineData("/notes.br", 200, "notes.br")]
        public async Task A_404_page_makes_every_page_its_own_address(string path, int status, string body)
        {
            var r = await Get(Pages, path);
            Assert.Equal((status, body), (r.Status, r.Body));
        }

        [Theory]
        [InlineData("gzip, br", "br")]
        [InlineData("br;q=0.5", "br")]
        [InlineData("br;q=0", "")]
        [InlineData("gzip", "")]
        [InlineData(null, "")]
        public async Task The_compressed_copy_goes_only_to_a_browser_that_accepts_it(string? accept, string encoding)
        {
            var r = await Get(SinglePage, "/", accept);
            Assert.Equal(encoding, r.Headers.ContentEncoding.ToString());
            Assert.Equal(encoding == "br" ? "index.html.br" : "index.html", r.Body);
            Assert.Equal(r.Body.Length, r.Headers.ContentLength);
            Assert.Equal("Accept-Encoding", r.Headers.Vary.ToString());
            Assert.StartsWith("text/html", r.Headers.ContentType.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public async Task Only_names_that_hold_a_hash_are_kept_for_good()
        {
            Assert.Contains("immutable", (await Get(SinglePage, "/assets/a-1.js")).Headers.CacheControl.ToString(), StringComparison.Ordinal);
            Assert.Contains("immutable", (await Get(Pages, "/_app/immutable/x.js")).Headers.CacheControl.ToString(), StringComparison.Ordinal);
            Assert.Equal("no-cache", (await Get(Pages, "/about")).Headers.CacheControl.ToString());
            Assert.Equal("no-cache", (await Get(SinglePage, "/logo.png")).Headers.CacheControl.ToString());
        }

        [Fact]
        public async Task Head_has_the_headers_only_and_other_methods_find_nothing()
        {
            var head = await Get(Pages, "/about", method: "HEAD");
            Assert.Equal((200, "", 10L), (head.Status, head.Body, head.Headers.ContentLength));
            Assert.Equal(404, (await Get(Pages, "/about", method: "POST")).Status);
        }
    }
}
