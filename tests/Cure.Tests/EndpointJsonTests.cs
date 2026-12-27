using Cure.Analyzers;
using Microsoft.CodeAnalysis;

namespace Cure.Tests;

/// <summary>CURE3002: endpoint types that the generated JSON context does not contain.</summary>
public class EndpointJsonTests
{
    // Stand-ins: the analyzer recognises endpoints by name, so ASP.NET Core is not needed here.
    private const string Prelude = """
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        static class CureApp { }
        sealed class App { public void MapGet(string p, Delegate d) { } public void MapPost(string p, Delegate d) { } }
        [AttributeUsage(AttributeTargets.Parameter)] sealed class FromBodyAttribute : Attribute { }
        interface IResult { }
        class JsonSerializerContext { }
        [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)] sealed class JsonSerializableAttribute(Type type) : Attribute { }
        static class Results
        {
            public static IResult Ok(object? value = null) => new Custom();
            public static IResult Ok<T>(T? value) => new Custom();
            public static IResult Created(string uri, object? value) => new Custom();
            public static IResult CreatedAtRoute(string name, object? routeValues, object? value) => new Custom();
            public static IResult BadRequest(object? error = null) => new Custom();
            public static IResult Json(object? data, object? options = null) => new Custom();
        }
        static class TypedResults { public static Ok<T> Ok<T>(T value) => new Ok<T>(); }
        class ProblemDetails { }
        public record Item(string Name);
        public class Plain { public string Name { get; set; } = ""; }
        public enum Colour { Red }
        public record Box<T>(T Value);
        sealed class Custom : IResult { }
        sealed class Ok<T> : IResult { }
        class Service { public string Name => ""; }

        """;

    private static async Task<List<Diagnostic>> Run(string statements, string prelude = Prelude)
    {
        var all = await RoslynHelpers.AnalyzeAsync(
            prelude + "class C { void M(App app) {\n" + statements + "\n} static Plain Handler() => new Plain(); }",
            new EndpointJsonAnalyzer());
        return all.Where(d => d.Id == EndpointJsonAnalyzer.Id).ToList();
    }

    [Theory]
    [InlineData("app.MapGet(\"/\", () => new Item(\"a\"));")]
    [InlineData("app.MapGet(\"/\", () => new[] { new Item(\"a\") });")]
    [InlineData("app.MapGet(\"/\", () => new List<Item>());")]
    [InlineData("app.MapGet(\"/\", IEnumerable<Item> () => new List<Item>());")]
    [InlineData("app.MapGet(\"/\", async () => { await Task.Yield(); return new Item(\"a\"); });")]
    [InlineData("app.MapGet(\"/\", () => \"text\");")]
    [InlineData("app.MapGet(\"/\", () => 42);")]
    [InlineData("app.MapGet(\"/\", () => new[] { \"a\" });")]
    [InlineData("app.MapGet(\"/\", () => new List<Guid>());")]
    [InlineData("app.MapGet(\"/\", () => new Dictionary<string, string>());")]
    [InlineData("app.MapGet(\"/\", () => { });")]
    [InlineData("app.MapGet(\"/\", async () => { await Task.Yield(); });")]
    [InlineData("app.MapGet(\"/\", () => new Ok<Item>());")]
    [InlineData("app.MapGet(\"/\", () => new Custom());")]
    [InlineData("app.MapGet(\"/\", (Service s) => new Item(s.Name));")]
    [InlineData("app.MapPost(\"/\", ([FromBody] Item item) => item);")]
    public async Task Registered_shapes_and_foreign_types_pass(string statement)
    {
        Assert.Empty(await Run(statement));
    }

    [Theory]
    [InlineData("app.MapGet(\"/\", () => new Plain());", "'Plain' is returned", "declare it as a record")]
    [InlineData("app.MapGet(\"/\", async () => { await Task.Yield(); return new Plain(); });", "'Plain' is returned", "declare it as a record")]
    [InlineData("app.MapGet(\"/\", () => new[] { new Plain() });", "'Plain[]' is returned", "declare it as a record")]
    [InlineData("app.MapGet(\"/\", Handler);", "'Plain' is returned", "declare it as a record")]
    [InlineData("app.MapGet(\"/\", () => new { Name = \"a\" });", "is returned", "anonymous object")]
    [InlineData("app.MapGet(\"/\", () => Colour.Red);", "'Colour' is returned", "property of a record")]
    [InlineData("app.MapGet(\"/\", () => new Box<int>(1));", "'Box<int>' is returned", "return a record, or an array")]
    [InlineData("app.MapGet(\"/\", () => new Dictionary<string, Item>());", "'Dictionary<string, Item>' is returned", "return a record, or an array")]
    [InlineData("app.MapGet(\"/\", () => new List<Item[]>());", "is returned", "List or IEnumerable of a record")]
    [InlineData("app.MapGet(\"/\", () => new Ok<Plain>());", "'Ok<Plain>' is returned", "declare it as a record")]
    [InlineData("app.MapGet(\"/\", () => (short)1);", "'short' is returned", "property of a record")]
    [InlineData("app.MapGet(\"/\", () => TimeSpan.Zero);", "'TimeSpan' is returned", "property of a record")]
    [InlineData("app.MapGet(\"/\", () => new Dictionary<string, int>());", "is returned", "return a record, or an array")]
    [InlineData("app.MapPost(\"/\", ([FromBody] Plain p) => \"ok\");", "'Plain' is read as the request body", "declare it as a record")]
    public async Task Types_outside_the_context_are_errors(string statement, string subject, string advice)
    {
        var only = Assert.Single(await Run(statement));
        Assert.Equal(DiagnosticSeverity.Error, only.Severity);
        Assert.Contains(subject, only.GetMessage());
        Assert.Contains(advice, only.GetMessage());
    }

    [Theory]
    [InlineData("app.MapGet(\"/\", () => Results.Ok(new Item(\"a\")));")]
    [InlineData("app.MapGet(\"/\", () => Results.Ok());")]
    [InlineData("app.MapGet(\"/\", () => Results.Ok(null));")]
    [InlineData("app.MapGet(\"/\", () => Results.Ok(\"text\"));")]
    [InlineData("app.MapGet(\"/\", () => Results.CreatedAtRoute(\"r\", new { id = 1 }, new Item(\"a\")));")]
    [InlineData("app.MapGet(\"/\", () => Results.Json(new Plain(), new object()));")]
    [InlineData("app.MapGet(\"/\", () => Results.BadRequest(new ProblemDetails()));")]
    [InlineData("object o = 1; app.MapGet(\"/\", () => Results.Ok(o));")]
    public async Task Values_a_result_can_write_pass(string statement) => Assert.Empty(await Run(statement));

    [Theory]
    [InlineData("app.MapGet(\"/\", () => Results.Ok(new { id = 1 }));", "anonymous object")]
    [InlineData("app.MapGet(\"/\", () => Results.Ok(new Plain()));", "declare it as a record")]
    [InlineData("app.MapGet(\"/\", () => Results.Created(\"/1\", new Plain()));", "declare it as a record")]
    [InlineData("app.MapGet(\"/\", () => Results.BadRequest(new { why = \"a\" }));", "anonymous object")]
    [InlineData("app.MapGet(\"/\", () => Results.Json(new List<Plain>()));", "declare it as a record")]
    [InlineData("app.MapGet(\"/\", () => TypedResults.Ok(new Plain()));", "declare it as a record")]
    [InlineData("app.MapGet(\"/\", IResult () => TypedResults.Ok(new Plain()));", "declare it as a record")]
    [InlineData("IResult Later() => Results.Ok(new Plain()); app.MapGet(\"/\", Later);", "declare it as a record")]
    public async Task Values_a_result_cannot_write_are_reported_once(string statement, string advice) =>
        Assert.Contains(advice, Assert.Single(await Run(statement)).GetMessage());

    [Fact]
    public async Task A_type_registered_in_a_context_of_the_project_passes()
    {
        const string context = "[JsonSerializable(typeof(Plain))] class Mine : JsonSerializerContext { }\n";
        Assert.Empty(await Run("app.MapGet(\"/\", () => new Plain()); app.MapGet(\"/b\", () => Results.Ok(new Plain()));", Prelude + context));
        Assert.Single(await Run("app.MapGet(\"/\", () => new List<Plain>());", Prelude + context));
    }

    [Fact]
    public async Task A_private_nested_record_cannot_be_named_by_the_context()
    {
        var all = await RoslynHelpers.AnalyzeAsync(
            Prelude + "class C { private record Hidden(int X); void M(App app) { app.MapGet(\"/\", () => new Hidden(1)); } }",
            new EndpointJsonAnalyzer());
        Assert.Contains("not private", Assert.Single(all).GetMessage());
    }

    [Fact]
    public async Task Projects_without_CureApp_are_left_alone()
    {
        Assert.Empty(await Run("app.MapGet(\"/\", () => new Plain());", Prelude.Replace("static class CureApp { }", "")));
    }
}
