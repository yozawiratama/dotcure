using Cure.Analyzers;
using Cure.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Cure.Tests;

/// <summary>ALGO-01: the shipped eng/build/CureSort.cs against Array.Sort, then CURE5001 and its fix.</summary>
public class SortTests
{
    // Around the insertion sort (16), around every switch to the radix sort (32, 64, 128, 256), and long.
    private static readonly int[] Lengths = [0, 1, 2, 3, 15, 16, 17, 18, 31, 32, 33, 63, 64, 65, 127, 128, 129, 255, 256, 257, 1000, 5000];

    private static void SameAsArraySort<T>(Func<Random, T> any, params T[] corners) where T : unmanaged, IComparable<T>
    {
        var random = new Random(7);
        foreach (int n in Lengths)
        {
            var shapes = new Dictionary<string, T[]>
            {
                ["random"] = Enumerable.Range(0, n).Select(_ => any(random)).ToArray(),
                ["corners"] = Enumerable.Range(0, n).Select(_ => corners[random.Next(corners.Length)]).ToArray(),
                ["mixed"] = Enumerable.Range(0, n).Select(i => i % 5 == 0 ? corners[random.Next(corners.Length)] : any(random)).ToArray(),
                ["equal"] = Enumerable.Repeat(corners[0], n).ToArray(),
            };
            shapes["sorted"] = [.. shapes["random"].Order()];
            shapes["reversed"] = [.. shapes["random"].OrderDescending()];
            shapes["one out of place"] = [.. shapes["sorted"]];
            if (n > 1) shapes["one out of place"][^1] = shapes["sorted"][0];
            foreach (var (shape, data) in shapes)
            {
                var expected = (T[])data.Clone();
                Array.Sort(expected);
                var array = (T[])data.Clone();
                CureSort.Sort(array);
                Assert.True(expected.AsSpan().SequenceEqual(array), $"{typeof(T).Name} {shape} {n}");
                var list = new List<T>(data);
                CureSort.Sort(list);
                Assert.True(expected.AsSpan().SequenceEqual(list.ToArray()), $"{typeof(T).Name} list {shape} {n}");
            }
        }
    }

    [Fact]
    public void Every_integer_type_is_sorted_like_Array_Sort()
    {
        SameAsArraySort(r => (byte)r.Next(), byte.MinValue, byte.MaxValue, (byte)127, (byte)128);
        SameAsArraySort(r => (sbyte)r.Next(), sbyte.MinValue, sbyte.MaxValue, (sbyte)0, (sbyte)-1);
        SameAsArraySort(r => (short)r.Next(), short.MinValue, short.MaxValue, (short)0, (short)-1);
        SameAsArraySort(r => (ushort)r.Next(), ushort.MinValue, ushort.MaxValue, (ushort)255, (ushort)256);
        SameAsArraySort(r => (char)r.Next(), char.MinValue, char.MaxValue, 'a', 'Z');
        SameAsArraySort(r => (int)r.NextInt64(), int.MinValue, int.MaxValue, 0, -1);
        SameAsArraySort(r => (uint)r.NextInt64(), uint.MinValue, uint.MaxValue, 0x7FFF_FFFFu, 0x8000_0000u);
        SameAsArraySort(r => r.NextInt64(long.MinValue, long.MaxValue), long.MinValue, long.MaxValue, 0, -1);
        SameAsArraySort(r => (ulong)r.NextInt64(long.MinValue, long.MaxValue), ulong.MinValue, ulong.MaxValue, 0x7FFF_FFFF_FFFF_FFFFul, 0x8000_0000_0000_0000ul);
        SameAsArraySort(r => r.Next(100), 0, 1, 99); // the high bytes are all the same: their passes are skipped
    }

    [Fact]
    public void Floating_point_is_sorted_like_Array_Sort_with_NaN_first()
    {
        double otherNaN = BitConverter.Int64BitsToDouble(0x7FF8_0000_0000_1234);
        SameAsArraySort(r => (r.NextDouble() - 0.5) * Math.Pow(10, r.Next(-300, 300)), double.NaN, -double.NaN, otherNaN, double.NegativeInfinity, double.PositiveInfinity, 0.0, -0.0, double.Epsilon, -double.Epsilon, double.MinValue, double.MaxValue);
        SameAsArraySort(r => (r.NextSingle() - 0.5f) * MathF.Pow(10, r.Next(-36, 36)), float.NaN, -float.NaN, float.NegativeInfinity, float.PositiveInfinity, 0f, -0f, float.Epsilon, -float.Epsilon, float.MinValue, float.MaxValue);
    }

    [Fact]
    public void Only_the_given_span_is_touched()
    {
        var data = Enumerable.Range(0, 1000).Reverse().ToArray();
        CureSort.Sort(data.AsSpan(100, 800));
        Assert.Equal(Enumerable.Range(900, 100).Reverse(), data[..100]);
        Assert.Equal(Enumerable.Range(100, 800), data[100..900]);
        Assert.Equal(Enumerable.Range(0, 100).Reverse(), data[900..]);
    }

    private delegate void QuickSort(Span<long> data, int depth);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void A_quicksort_that_goes_too_deep_ends_as_a_heap_sort(int depth)
    {
        // Data that defeats the pivot is hard to come by, so the allowed depth is lowered instead.
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var order = typeof(CureSort).GetNestedType("Plain`1", Hidden)!.MakeGenericType(typeof(long));
        var quick = typeof(CureSort).GetMethod("Quick", Hidden)!.MakeGenericMethod(typeof(long), order).CreateDelegate<QuickSort>();
        var random = new Random(5);
        for (int n = 0; n < 300; n++)
        {
            long[] data = [.. Enumerable.Range(0, n).Select(_ => (long)random.Next(-50, 50))];
            long[] expected = [.. data.Order()];
            quick(data, depth);
            Assert.Equal(expected, data);
        }
    }

    [Fact]
    public void What_it_cannot_sort_is_refused_and_not_left_unsorted()
    {
        Assert.Throws<ArgumentNullException>(() => CureSort.Sort((int[])null!));
        Assert.Throws<ArgumentNullException>(() => CureSort.Sort((List<int>)null!));
        Assert.Throws<NotSupportedException>(() => CureSort.Sort(new[] { 2m, 1m }));
        Assert.Throws<NotSupportedException>(() => CureSort.Sort(new[] { DateTime.MaxValue, DateTime.MinValue }));
    }

    // ---- CURE5001 ------------------------------------------------------------------------------

    private const string Head = "using System;\nusing System.Collections.Generic;\n";
    private const string Shipped = "static class CureSort { public static void Sort<T>(T[] a) { } public static void Sort<T>(List<T> a) { } public static void Sort<T>(Span<T> a) { } }";

    private static async Task<(string[] Ids, string? Fixed)> Look(string body, string helper = Shipped)
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Sort", LanguageNames.CSharp)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
            .WithParseOptions(new CSharpParseOptions(LanguageVersion.Latest)).AddMetadataReferences(RoslynHelpers.FrameworkReferences);
        project = project.AddDocument("CureSort.cs", Head + helper).Project;
        var document = project.AddDocument("A.cs", Head + "class C { " + body + " }");
        var compilation = (await document.Project.GetCompilationAsync())!;
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        var found = await compilation.WithAnalyzers([new SortAnalyzer()]).GetAnalyzerDiagnosticsAsync();
        if (found.Length == 0) return ([], null);

        var actions = new List<CodeAction>();
        await new SortCodeFix().RegisterCodeFixesAsync(new CodeFixContext(document, found[0], (action, _) => actions.Add(action), default));
        if (actions.Count == 0) return ([.. found.Select(d => d.Id)], null);
        var operation = Assert.Single((await Assert.Single(actions).GetOperationsAsync(default)).OfType<ApplyChangesOperation>());
        var changed = operation.ChangedSolution.GetDocument(document.Id)!;
        Assert.Empty((await changed.Project.GetCompilationAsync())!.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        return ([.. found.Select(d => d.Id)], (await changed.GetTextAsync()).ToString()[(Head.Length + "class C { ".Length)..^2]);
    }

    [Theory]
    [InlineData("void M(int[] a) { Array.Sort(a); }", "void M(int[] a) { CureSort.Sort(a); }")]
    [InlineData("void M(int[] a) { Array.Sort(array: a); }", "void M(int[] a) { CureSort.Sort(a); }")]
    [InlineData("void M(double[] a) { a.AsSpan(1, 2).Sort(); }", "void M(double[] a) { CureSort.Sort(a.AsSpan(1, 2)); }")]
    [InlineData("void M(Span<byte> a) { MemoryExtensions.Sort(a); }", "void M(Span<byte> a) { CureSort.Sort(a); }")]
    [InlineData("void M(List<long> a) { /* why */ a.Sort(); }", "void M(List<long> a) { /* why */ CureSort.Sort(a); }")]
    [InlineData("void M(char[] a) => Array.Sort(a);", "void M(char[] a) => CureSort.Sort(a);")]
    [InlineData("void M(List<int>? a) { a?.Sort(); }", null)] // found, but the change is not this simple
    public async Task Sorting_numbers_is_CURE5001_and_one_click_away(string before, string? after)
    {
        var (ids, changed) = await Look(before);
        Assert.Equal(new[] { SortAnalyzer.SlowSortId }, ids);
        Assert.Equal(after, changed);
    }

    [Theory]
    [InlineData("void M(string[] a) { Array.Sort(a); }")]
    [InlineData("void M(decimal[] a, DayOfWeek[] b) { Array.Sort(a); Array.Sort(b); }")]
    [InlineData("void M(int[] a) { Array.Sort(a, (x, y) => y - x); Array.Sort(a, 0, 2); }")]
    [InlineData("void M(int[] keys, string[] items) { Array.Sort(keys, items); keys.AsSpan().Sort(items.AsSpan()); }")]
    [InlineData("void M(List<int> a) { a.Sort(Comparer<int>.Default); a.Sort((x, y) => y - x); }")]
    [InlineData("void M<T>(T[] a) { Array.Sort(a); }")]
    [InlineData("class D { public void Sort() { } } void M(D d) { d.Sort(); }")]
    public async Task Everything_CureSort_does_not_replace_is_left_alone(string body) => Assert.Empty((await Look(body)).Ids);

    [Fact]
    public async Task No_advice_to_use_what_the_program_does_not_have() =>
        Assert.Empty((await Look("void M(int[] a) { Array.Sort(a); }", helper: "class Other { }")).Ids);

    [Fact]
    public void The_advice_never_stops_a_build()
    {
        foreach (var profile in new[] { "dev", "production", "strict" })
            Assert.Contains("dotnet_diagnostic.CURE5001.severity = suggestion", File.ReadAllText(FullStackTests.RepoFile("eng", "build", $"cure-{profile}.globalconfig")));
    }
}
