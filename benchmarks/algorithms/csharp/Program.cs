using System.Diagnostics;

// Algoritma, ukuran data, dan checksum sama persis di semua bahasa. Lihat run.ps1.
if (args.Length < 1) return;
long budgetMs = long.Parse(args[0]);

uint seed = 2463534242;
int Next()
{
    seed ^= seed << 13;
    seed ^= seed >> 17;
    seed ^= seed << 5;
    return (int)(seed >> 1);
}
int[] Fill(int n)
{
    var a = new int[n];
    for (int i = 0; i < n; i++) a[i] = Next();
    return a;
}

int[] keys = Fill(300_000), probes = Fill(300_000), data = Fill(500_000);
int[] mapKeys = Fill(1_000_000), mapProbes = Fill(1_000_000);
int[] s1 = Fill(2000), s2 = Fill(2000), cells = Fill(300 * 300);

Run("bst", () => Algo.Bst(keys, probes));
Run("quicksort", () => Algo.QuickSort(data));
Run("sort-lib", () => Algo.SortLib(data));
Run("sort-cure", () => Algo.SortCure(data)); // hanya C#: Cure.App.targets menyertakan CureSort
Run("hashmap", () => Algo.HashMap(mapKeys, mapProbes));
Run("dijkstra", () => Algo.Dijkstra(cells, 300));
Run("matmul", () => Algo.MatMul(200));
Run("sieve", () => Algo.Sieve(5_000_000));
Run("lcs", () => Algo.Lcs(s1, s2));
Run("fib", () => Algo.Fib(32));

void Run(string name, Func<uint> f)
{
    var times = new List<long>();
    uint sum = 0;
    var total = Stopwatch.StartNew();
    while (times.Count < 3 || total.ElapsedMilliseconds < budgetMs)
    {
        long t = Stopwatch.GetTimestamp();
        uint r = f();
        times.Add((long)Stopwatch.GetElapsedTime(t).TotalNanoseconds);
        if (times.Count > 1 && r != sum) throw new InvalidOperationException(name);
        sum = r;
    }
    long first = times[0];
    times.Sort();
    Console.WriteLine($"{name} {sum} {times[0]} {times[times.Count / 2]} {first} {times.Count}");
}

sealed class Node(int key)
{
    public readonly int Key = key;
    public Node? Left, Right;
}

static class Algo
{
    static Node Insert(Node? root, int key)
    {
        if (root is null) return new Node(key);
        var n = root;
        while (true)
        {
            if (key == n.Key) return root;
            if (key < n.Key)
            {
                if (n.Left is null) { n.Left = new Node(key); return root; }
                n = n.Left;
            }
            else
            {
                if (n.Right is null) { n.Right = new Node(key); return root; }
                n = n.Right;
            }
        }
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

    static uint Walk(Node? n, uint h)
    {
        if (n is null) return h;
        h = Walk(n.Left, h);
        h = h * 31 + (uint)n.Key;
        return Walk(n.Right, h);
    }

    public static uint Bst(int[] keys, int[] probes)
    {
        Node? root = null;
        foreach (int k in keys) root = Insert(root, k);
        uint hits = 0;
        foreach (int k in keys) if (Contains(root, k)) hits++;
        foreach (int k in probes) if (Contains(root, k)) hits++;
        return Walk(root, hits);
    }

    static void Quick(int[] a, int lo, int hi)
    {
        while (lo < hi)
        {
            int p = a[lo + (hi - lo) / 2], i = lo, j = hi;
            while (i <= j)
            {
                while (a[i] < p) i++;
                while (a[j] > p) j--;
                if (i <= j)
                {
                    (a[i], a[j]) = (a[j], a[i]);
                    i++;
                    j--;
                }
            }
            if (j - lo < hi - i) { Quick(a, lo, j); lo = i; }
            else { Quick(a, i, hi); hi = j; }
        }
    }

    static uint Digest(int[] a)
    {
        uint h = 0;
        for (int i = 0; i < a.Length; i += 100) h = h * 31 + (uint)a[i];
        return h;
    }

    public static uint QuickSort(int[] data)
    {
        var a = (int[])data.Clone();
        Quick(a, 0, a.Length - 1);
        return Digest(a);
    }

    public static uint SortLib(int[] data)
    {
        var a = (int[])data.Clone();
        Array.Sort(a);
        return Digest(a);
    }

    public static uint SortCure(int[] data)
    {
        var a = (int[])data.Clone();
        CureSort.Sort(a);
        return Digest(a);
    }

    public static uint HashMap(int[] keys, int[] probes)
    {
        var m = new Dictionary<int, int>();
        foreach (int k in keys)
        {
            int b = k & 0x3FFFF;
            m.TryGetValue(b, out int c);
            m[b] = c + 1;
        }
        uint sum = (uint)m.Count;
        foreach (int k in probes)
            if (m.TryGetValue(k & 0x7FFFF, out int c)) sum += (uint)c;
        return sum;
    }

    public static uint Dijkstra(int[] cells, int side)
    {
        int n = side * side, size = 0;
        var dist = new int[n];
        Array.Fill(dist, int.MaxValue);
        var heap = new long[n * 4 + 1];
        dist[0] = 0;
        heap[size++] = 0;
        while (size > 0)
        {
            long top = heap[0];
            long last = heap[--size];
            int i = 0;
            while (true)
            {
                int c = 2 * i + 1;
                if (c >= size) break;
                if (c + 1 < size && heap[c + 1] < heap[c]) c++;
                if (heap[c] >= last) break;
                heap[i] = heap[c];
                i = c;
            }
            heap[i] = last;
            int d = (int)(top >> 32), u = (int)(top & 0xFFFFFFFF);
            if (d > dist[u]) continue;
            int x = u % side, y = u / side;
            for (int k = 0; k < 4; k++)
            {
                int v;
                if (k == 0) { if (x == 0) continue; v = u - 1; }
                else if (k == 1) { if (x == side - 1) continue; v = u + 1; }
                else if (k == 2) { if (y == 0) continue; v = u - side; }
                else { if (y == side - 1) continue; v = u + side; }
                int nd = d + cells[v] % 100 + 1;
                if (nd >= dist[v]) continue;
                dist[v] = nd;
                long item = ((long)nd << 32) | (long)v;
                int j = size++;
                while (j > 0)
                {
                    int p = (j - 1) / 2;
                    if (heap[p] <= item) break;
                    heap[j] = heap[p];
                    j = p;
                }
                heap[j] = item;
            }
        }
        uint sum = 0;
        foreach (int d in dist) sum += (uint)d;
        return sum;
    }

    public static uint MatMul(int n)
    {
        var a = new double[n * n];
        var b = new double[n * n];
        var c = new double[n * n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                a[i * n + j] = (i * j + i) % 7 + 1;
                b[i * n + j] = (i * j + j) % 5 + 1;
            }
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

    public static uint Sieve(int n)
    {
        var composite = new bool[n + 1];
        for (int i = 2; i * i <= n; i++)
            if (!composite[i])
                for (int j = i * i; j <= n; j += i) composite[j] = true;
        uint count = 0;
        for (int i = 2; i <= n; i++) if (!composite[i]) count++;
        return count;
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

    public static uint Fib(int n) => n < 2 ? (uint)n : Fib(n - 1) + Fib(n - 2);
}
