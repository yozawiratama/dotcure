import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.function.IntSupplier;

public final class Main {
    static int seed = (int) 2463534242L;

    static int[] fill(int n) {
        int[] a = new int[n];
        for (int i = 0; i < n; i++) {
            seed ^= seed << 13;
            seed ^= seed >>> 17;
            seed ^= seed << 5;
            a[i] = seed >>> 1;
        }
        return a;
    }

    static final class Node {
        final int key;
        Node left, right;
        Node(int key) { this.key = key; }
    }

    static Node insert(Node root, int key) {
        if (root == null) return new Node(key);
        Node n = root;
        while (true) {
            if (key == n.key) return root;
            if (key < n.key) {
                if (n.left == null) { n.left = new Node(key); return root; }
                n = n.left;
            } else {
                if (n.right == null) { n.right = new Node(key); return root; }
                n = n.right;
            }
        }
    }

    static boolean contains(Node n, int key) {
        while (n != null) {
            if (key == n.key) return true;
            n = key < n.key ? n.left : n.right;
        }
        return false;
    }

    static int walk(Node n, int h) {
        if (n == null) return h;
        h = walk(n.left, h);
        h = h * 31 + n.key;
        return walk(n.right, h);
    }

    static int bst(int[] keys, int[] probes) {
        Node root = null;
        for (int k : keys) root = insert(root, k);
        int hits = 0;
        for (int k : keys) if (contains(root, k)) hits++;
        for (int k : probes) if (contains(root, k)) hits++;
        return walk(root, hits);
    }

    static void quick(int[] a, int lo, int hi) {
        while (lo < hi) {
            int p = a[lo + (hi - lo) / 2], i = lo, j = hi;
            while (i <= j) {
                while (a[i] < p) i++;
                while (a[j] > p) j--;
                if (i <= j) {
                    int t = a[i];
                    a[i] = a[j];
                    a[j] = t;
                    i++;
                    j--;
                }
            }
            if (j - lo < hi - i) { quick(a, lo, j); lo = i; }
            else { quick(a, i, hi); hi = j; }
        }
    }

    static int digest(int[] a) {
        int h = 0;
        for (int i = 0; i < a.length; i += 100) h = h * 31 + a[i];
        return h;
    }

    static int quickSort(int[] data) {
        int[] a = data.clone();
        quick(a, 0, a.length - 1);
        return digest(a);
    }

    static int sortLib(int[] data) {
        int[] a = data.clone();
        Arrays.sort(a);
        return digest(a);
    }

    static int hashMap(int[] keys, int[] probes) {
        HashMap<Integer, Integer> m = new HashMap<>();
        for (int k : keys) m.merge(k & 0x3FFFF, 1, Integer::sum);
        int sum = m.size();
        for (int k : probes) {
            Integer c = m.get(k & 0x7FFFF);
            if (c != null) sum += c;
        }
        return sum;
    }

    static int dijkstra(int[] cells, int side) {
        int n = side * side, size = 0;
        int[] dist = new int[n];
        Arrays.fill(dist, Integer.MAX_VALUE);
        long[] heap = new long[n * 4 + 1];
        dist[0] = 0;
        heap[size++] = 0;
        while (size > 0) {
            long top = heap[0];
            long last = heap[--size];
            int i = 0;
            while (true) {
                int c = 2 * i + 1;
                if (c >= size) break;
                if (c + 1 < size && heap[c + 1] < heap[c]) c++;
                if (heap[c] >= last) break;
                heap[i] = heap[c];
                i = c;
            }
            heap[i] = last;
            int d = (int) (top >> 32), u = (int) top;
            if (d > dist[u]) continue;
            int x = u % side, y = u / side;
            for (int k = 0; k < 4; k++) {
                int v;
                if (k == 0) { if (x == 0) continue; v = u - 1; }
                else if (k == 1) { if (x == side - 1) continue; v = u + 1; }
                else if (k == 2) { if (y == 0) continue; v = u - side; }
                else { if (y == side - 1) continue; v = u + side; }
                int nd = d + cells[v] % 100 + 1;
                if (nd >= dist[v]) continue;
                dist[v] = nd;
                long item = ((long) nd << 32) | v;
                int j = size++;
                while (j > 0) {
                    int p = (j - 1) / 2;
                    if (heap[p] <= item) break;
                    heap[j] = heap[p];
                    j = p;
                }
                heap[j] = item;
            }
        }
        int sum = 0;
        for (int d : dist) sum += d;
        return sum;
    }

    static int matMul(int n) {
        double[] a = new double[n * n], b = new double[n * n], c = new double[n * n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++) {
                a[i * n + j] = (i * j + i) % 7 + 1;
                b[i * n + j] = (i * j + j) % 5 + 1;
            }
        for (int i = 0; i < n; i++)
            for (int k = 0; k < n; k++) {
                double t = a[i * n + k];
                for (int j = 0; j < n; j++) c[i * n + j] += t * b[k * n + j];
            }
        double sum = 0;
        for (double v : c) sum += v;
        return (int) (long) sum;
    }

    static int sieve(int n) {
        boolean[] composite = new boolean[n + 1];
        for (int i = 2; i * i <= n; i++)
            if (!composite[i])
                for (int j = i * i; j <= n; j += i) composite[j] = true;
        int count = 0;
        for (int i = 2; i <= n; i++) if (!composite[i]) count++;
        return count;
    }

    static int lcs(int[] a, int[] b) {
        int[] prev = new int[b.length + 1], cur = new int[b.length + 1];
        for (int raw : a) {
            int x = raw & 3;
            for (int j = 1; j <= b.length; j++)
                cur[j] = x == (b[j - 1] & 3) ? prev[j - 1] + 1 : Math.max(prev[j], cur[j - 1]);
            int[] t = prev;
            prev = cur;
            cur = t;
        }
        return prev[b.length];
    }

    static int fib(int n) { return n < 2 ? n : fib(n - 1) + fib(n - 2); }

    static void run(long budgetNs, String name, IntSupplier f) {
        ArrayList<Long> times = new ArrayList<>();
        int sum = 0;
        long total = System.nanoTime();
        while (times.size() < 3 || System.nanoTime() - total < budgetNs) {
            long t = System.nanoTime();
            int r = f.getAsInt();
            times.add(System.nanoTime() - t);
            if (times.size() > 1 && r != sum) throw new IllegalStateException(name);
            sum = r;
        }
        long first = times.get(0);
        Collections.sort(times);
        System.out.println(name + " " + Integer.toUnsignedString(sum) + " " + times.get(0) + " "
            + times.get(times.size() / 2) + " " + first + " " + times.size());
    }

    public static void main(String[] args) {
        if (args.length < 1) return;
        long t = Long.parseLong(args[0]) * 1_000_000L;
        int[] keys = fill(300_000), probes = fill(300_000), data = fill(500_000);
        int[] mapKeys = fill(1_000_000), mapProbes = fill(1_000_000);
        int[] s1 = fill(2000), s2 = fill(2000), cells = fill(300 * 300);
        run(t, "bst", () -> bst(keys, probes));
        run(t, "quicksort", () -> quickSort(data));
        run(t, "sort-lib", () -> sortLib(data));
        run(t, "hashmap", () -> hashMap(mapKeys, mapProbes));
        run(t, "dijkstra", () -> dijkstra(cells, 300));
        run(t, "matmul", () -> matMul(200));
        run(t, "sieve", () -> sieve(5_000_000));
        run(t, "lcs", () -> lcs(s1, s2));
        run(t, "fib", () -> fib(32));
    }
}
