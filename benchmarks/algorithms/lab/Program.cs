using System.Buffers;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;

int rounds = int.Parse(args[0]);
string filter = args.Length > 1 ? args[1] : "";
Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High;
if (args.Length > 2) Process.GetCurrentProcess().ProcessorAffinity = (IntPtr)Convert.ToInt32(args[2], 16);

uint seed = 2463534242;
int[] Fill(int n)
{
    var a = new int[n];
    for (int i = 0; i < n; i++) { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; a[i] = (int)(seed >> 1); }
    return a;
}
int[] keys = Fill(300_000), probes = Fill(300_000), data = Fill(500_000);
Fill(2_000_000);
int[] s1 = Fill(2000), s2 = Fill(2000);

var tests = new List<(string, Func<uint>)>
{
    ("sort.array", () => { var a = (int[])data.Clone(); Array.Sort(a); return Lab.Digest(a); }),
    ("sort.span", () => { var a = (int[])data.Clone(); a.AsSpan().Sort(); return Lab.Digest(a); }),
    ("sort.direct", () => { var a = (int[])data.Clone(); Lab.Intro(a, 0, a.Length - 1); return Lab.Digest(a); }),
    ("sort.radix", () => { var a = (int[])data.Clone(); Lab.Radix(a); return Lab.Digest(a); }),
    ("lcs.base", () => Lab.Lcs(s1, s2)),
    ("lcs.carry", () => Lab.LcsCarry(s1, s2)),
    ("lcs.branchless", () => Lab.LcsBranchless(s1, s2)),
    ("bst.class", () => Lab.Bst(keys, probes)),
    ("bst.arena", () => Lab.BstArena(keys, probes)),
    ("fib.base", () => Lab.Fib(32)),
    ("fib.aggressive", () => Lab.FibAo(32)),
    ("matmul.base", () => Lab.MatMul(200)),
    ("matmul.vector", () => Lab.MatMulVector(200)),
};
tests.RemoveAll(t => !t.Item1.StartsWith(filter));
if (filter == "who") { Console.WriteLine(Lab.WhoSorts()); return; }
var best = new long[tests.Count];
var sums = new uint[tests.Count];
Array.Fill(best, long.MaxValue);
for (int r = 0; r < rounds; r++)
    for (int i = 0; i < tests.Count; i++)
    {
        long t = Stopwatch.GetTimestamp();
        sums[i] = tests[i].Item2();
        best[i] = Math.Min(best[i], Stopwatch.GetTimestamp() - t);
    }
for (int i = 0; i < tests.Count; i++)
    Console.WriteLine($"{tests[i].Item1} {best[i] * 1000.0 / Stopwatch.Frequency:F2} {sums[i]}");

struct Probe : IComparable<Probe>
{
    public int V;
    public static string? Trace;
    public int CompareTo(Probe o) { Trace ??= Environment.StackTrace; return V.CompareTo(o.V); }
}

sealed class Node(int key) { public readonly int Key = key; public Node? Left, Right; }
struct Slot { public int Key, Left, Right; }

static class Lab
{
    public static string WhoSorts()
    {
        var a = new Probe[40];
        for (int i = 0; i < a.Length; i++) a[i].V = (i * 7919) % 41;
        Array.Sort(a);
        return Probe.Trace!;
    }

    public static uint Digest(int[] a)
    {
        uint h = 0;
        for (int i = 0; i < a.Length; i += 100) h = h * 31 + (uint)a[i];
        return h;
    }

    // Quicksort median-of-three + insertion sort, perbandingan langsung (tanpa comparer).
    public static void Intro(int[] a, int lo, int hi)
    {
        while (hi - lo > 16)
        {
            int mid = lo + (hi - lo) / 2;
            if (a[mid] < a[lo]) (a[mid], a[lo]) = (a[lo], a[mid]);
            if (a[hi] < a[lo]) (a[hi], a[lo]) = (a[lo], a[hi]);
            if (a[hi] < a[mid]) (a[hi], a[mid]) = (a[mid], a[hi]);
            int p = a[mid], i = lo, j = hi;
            while (i <= j)
            {
                while (a[i] < p) i++;
                while (a[j] > p) j--;
                if (i <= j) { (a[i], a[j]) = (a[j], a[i]); i++; j--; }
            }
            if (j - lo < hi - i) { Intro(a, lo, j); lo = i; }
            else { Intro(a, i, hi); hi = j; }
        }
        for (int i = lo + 1; i <= hi; i++)
        {
            int v = a[i], j = i - 1;
            while (j >= lo && a[j] > v) { a[j + 1] = a[j]; j--; }
            a[j + 1] = v;
        }
    }

    // LSD radix 11+11+10 bit; bit tanda dibalik supaya negatif terurut benar.
    public static void Radix(int[] a)
    {
        int n = a.Length;
        int[] tmp = ArrayPool<int>.Shared.Rent(n);
        Span<int> c0 = stackalloc int[2048], c1 = stackalloc int[2048], c2 = stackalloc int[1024];
        c0.Clear(); c1.Clear(); c2.Clear();
        foreach (int v in a)
        {
            uint u = (uint)v ^ 0x80000000;
            c0[(int)(u & 2047)]++; c1[(int)((u >> 11) & 2047)]++; c2[(int)(u >> 22)]++;
        }
        int s0 = 0, s1 = 0, s2 = 0;
        for (int i = 0; i < 2048; i++) { int t = c0[i]; c0[i] = s0; s0 += t; t = c1[i]; c1[i] = s1; s1 += t; }
        for (int i = 0; i < 1024; i++) { int t = c2[i]; c2[i] = s2; s2 += t; }
        Span<int> x = a, y = tmp.AsSpan(0, n);
        foreach (int v in x) y[c0[(int)(((uint)v ^ 0x80000000) & 2047)]++] = v;
        foreach (int v in y) x[c1[(int)((((uint)v ^ 0x80000000) >> 11) & 2047)]++] = v;
        foreach (int v in x) y[c2[(int)(((uint)v ^ 0x80000000) >> 22)]++] = v;
        y.CopyTo(x);
        ArrayPool<int>.Shared.Return(tmp);
    }

    public static uint Lcs(int[] a, int[] b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        foreach (int raw in a)
        {
            int x = raw & 3;
            for (int j = 1; j <= b.Length; j++)
                cur[j] = x == (b[j - 1] & 3) ? prev[j - 1] + 1 : Math.Max(prev[j], cur[j - 1]);
            (prev, cur) = (cur, prev);
        }
        return (uint)prev[b.Length];
    }

    public static uint LcsCarry(int[] a, int[] b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        foreach (int raw in a)
        {
            int x = raw & 3, diag = prev[0], left = 0;
            for (int j = 0; j < b.Length; j++)
            {
                int up = prev[j + 1];
                int v = x == (b[j] & 3) ? diag + 1 : Math.Max(up, left);
                cur[j + 1] = v; left = v; diag = up;
            }
            (prev, cur) = (cur, prev);
        }
        return (uint)prev[b.Length];
    }

    public static uint LcsBranchless(int[] a, int[] b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        foreach (int raw in a)
        {
            int x = raw & 3, diag = prev[0], left = 0;
            for (int j = 0; j < b.Length; j++)
            {
                int up = prev[j + 1];
                int eq = ((x ^ (b[j] & 3)) - 1) >> 31;          // -1 bila sama, 0 bila beda
                int gt = (left - up) >> 31;                      // -1 bila up > left
                int max = (up & gt) | (left & ~gt);
                int v = ((diag + 1) & eq) | (max & ~eq);
                cur[j + 1] = v; left = v; diag = up;
            }
            (prev, cur) = (cur, prev);
        }
        return (uint)prev[b.Length];
    }

    static uint Walk(Node? n, uint h)
    {
        if (n is null) return h;
        h = Walk(n.Left, h);
        h = h * 31 + (uint)n.Key;
        return Walk(n.Right, h);
    }

    static bool Contains(Node? n, int key)
    {
        while (n is not null)
        {
            if (key == n.Key) return true;
            n = key < n.Key ? n.Left : n.Right;
        }
        return false;
    }

    public static uint Bst(int[] keys, int[] probes)
    {
        Node? root = null;
        foreach (int key in keys)
        {
            if (root is null) { root = new Node(key); continue; }
            var n = root;
            while (true)
            {
                if (key == n.Key) break;
                if (key < n.Key) { if (n.Left is null) { n.Left = new Node(key); break; } n = n.Left; }
                else { if (n.Right is null) { n.Right = new Node(key); break; } n = n.Right; }
            }
        }
        uint hits = 0;
        foreach (int k in keys) if (Contains(root, k)) hits++;
        foreach (int k in probes) if (Contains(root, k)) hits++;
        return Walk(root, hits);
    }

    static uint WalkArena(Slot[] s, int n, uint h)
    {
        if (n == 0) return h;
        h = WalkArena(s, s[n].Left, h);
        h = h * 31 + (uint)s[n].Key;
        return WalkArena(s, s[n].Right, h);
    }

    static bool ContainsArena(Slot[] s, int key)
    {
        int n = 1;
        while (n != 0)
        {
            ref Slot c = ref s[n];
            if (key == c.Key) return true;
            n = key < c.Key ? c.Left : c.Right;
        }
        return false;
    }

    // Simpul = struct 12 byte dalam satu array, tautan = indeks (0 = kosong).
    public static uint BstArena(int[] keys, int[] probes)
    {
        var s = new Slot[keys.Length + 1];
        int count = 1;
        s[1].Key = keys[0];
        foreach (int key in keys)
        {
            int n = 1;
            while (true)
            {
                ref Slot c = ref s[n];
                if (key == c.Key) break;
                ref int next = ref key < c.Key ? ref c.Left : ref c.Right;
                if (next == 0) { next = ++count; s[count].Key = key; break; }
                n = next;
            }
        }
        uint hits = 0;
        foreach (int k in keys) if (ContainsArena(s, k)) hits++;
        foreach (int k in probes) if (ContainsArena(s, k)) hits++;
        return WalkArena(s, 1, hits);
    }

    public static uint Fib(int n) => n < 2 ? (uint)n : Fib(n - 1) + Fib(n - 2);

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static uint FibAo(int n) => n < 2 ? (uint)n : FibAo(n - 1) + FibAo(n - 2);

    static void Init(double[] a, double[] b, int n)
    {
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++) { a[i * n + j] = (i * j + i) % 7 + 1; b[i * n + j] = (i * j + j) % 5 + 1; }
    }

    public static uint MatMul(int n)
    {
        double[] a = new double[n * n], b = new double[n * n], c = new double[n * n];
        Init(a, b, n);
        for (int i = 0; i < n; i++)
            for (int k = 0; k < n; k++)
            {
                double t = a[i * n + k];
                for (int j = 0; j < n; j++) c[i * n + j] += t * b[k * n + j];
            }
        double sum = 0;
        foreach (double v in c) sum += v;
        return (uint)(long)sum;
    }

    public static uint MatMulVector(int n)
    {
        double[] a = new double[n * n], b = new double[n * n], c = new double[n * n];
        Init(a, b, n);
        int w = Vector<double>.Count;
        for (int i = 0; i < n; i++)
        {
            Span<double> row = c.AsSpan(i * n, n);
            for (int k = 0; k < n; k++)
            {
                double t = a[i * n + k];
                ReadOnlySpan<double> src = b.AsSpan(k * n, n);
                var vt = new Vector<double>(t);
                int j = 0;
                for (; j <= n - w; j += w)
                    (new Vector<double>(row.Slice(j)) + vt * new Vector<double>(src.Slice(j))).CopyTo(row.Slice(j));
                for (; j < n; j++) row[j] += t * src[j];
            }
        }
        double sum = 0;
        foreach (double v in c) sum += v;
        return (uint)(long)sum;
    }
}
