// CureSort lawan Array.Sort pada angka acak; mikrodetik per larik, putaran tercepat dari 9.
// Bangun: dotnet publish benchmarks/algorithms/sort -c Release -r win-x64 -p:PublishAot=true -p:OptimizationPreference=Size --artifacts-path <folder di luar repo>
using System.Diagnostics;

Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High;
if (OperatingSystem.IsWindows()) Process.GetCurrentProcess().ProcessorAffinity = 4;
Console.WriteLine($"{"tipe",-8}{"n",9}{"Array.Sort",13}{"CureSort",11}  rasio");
foreach (int n in new[] { 100, 1000, 10_000, 500_000 })
{
    Compare("int", n, r => (int)r.NextInt64());
    Compare("long", n, r => r.NextInt64() - long.MaxValue / 2);
    Compare("double", n, r => r.NextDouble() - 0.5);
    Compare("float", n, r => r.NextSingle() - 0.5f);
    Compare("byte", n, r => (byte)r.Next());
}

static void Compare<T>(string type, int n, Func<Random, T> make) where T : unmanaged, IComparable<T>
{
    // Banyak larik kecil yang berbeda, supaya penebak cabang tidak menghafal satu larik.
    int copies = Math.Max(1, 200_000 / n);
    var random = new Random(1);
    var data = new T[n * copies];
    for (int i = 0; i < data.Length; i++) data[i] = make(random);
    var work = new T[data.Length];
    double array = double.MaxValue, cure = double.MaxValue;
    for (int round = 0; round < 9; round++)
    {
        array = Math.Min(array, Time(data, work, n, s => s.Sort()));
        cure = Math.Min(cure, Time(data, work, n, s => CureSort.Sort(s)));
    }
    Console.WriteLine($"{type,-8}{n,9}{array / copies,13:F2}{cure / copies,11:F2}  {array / cure:F1}x");
}

static double Time<T>(T[] data, T[] work, int n, SortSpan<T> sort)
{
    data.CopyTo(work, 0);
    long start = Stopwatch.GetTimestamp();
    for (int i = 0; i < work.Length; i += n) sort(work.AsSpan(i, n));
    return Stopwatch.GetElapsedTime(start).TotalMicroseconds;
}

delegate void SortSpan<T>(Span<T> span);
