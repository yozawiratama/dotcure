"""CPython murni, tanpa NumPy: yang diukur bahasanya, bukan pustaka C."""
import sys
from time import perf_counter_ns

M = 0xFFFFFFFF
seed = 2463534242


def fill(n):
    global seed
    s, a = seed, []
    for _ in range(n):
        s ^= (s << 13) & M
        s ^= s >> 17
        s ^= (s << 5) & M
        a.append(s >> 1)
    seed = s
    return a


class Node:
    __slots__ = ("key", "left", "right")

    def __init__(self, key):
        self.key = key
        self.left = None
        self.right = None


def insert(root, key):
    if root is None:
        return Node(key)
    n = root
    while True:
        k = n.key
        if key == k:
            return root
        if key < k:
            if n.left is None:
                n.left = Node(key)
                return root
            n = n.left
        else:
            if n.right is None:
                n.right = Node(key)
                return root
            n = n.right


def contains(n, key):
    while n is not None:
        k = n.key
        if key == k:
            return True
        n = n.left if key < k else n.right
    return False


def walk(n, h):
    if n is None:
        return h
    h = walk(n.left, h)
    h = (h * 31 + n.key) & M
    return walk(n.right, h)


def bst(keys, probes):
    root = None
    for k in keys:
        root = insert(root, k)
    hits = 0
    for k in keys:
        if contains(root, k):
            hits += 1
    for k in probes:
        if contains(root, k):
            hits += 1
    return walk(root, hits)


def quick(a, lo, hi):
    while lo < hi:
        p = a[lo + (hi - lo) // 2]
        i, j = lo, hi
        while i <= j:
            while a[i] < p:
                i += 1
            while a[j] > p:
                j -= 1
            if i <= j:
                a[i], a[j] = a[j], a[i]
                i += 1
                j -= 1
        if j - lo < hi - i:
            quick(a, lo, j)
            lo = i
        else:
            quick(a, i, hi)
            hi = j


def digest(a):
    h = 0
    for v in a[::100]:
        h = (h * 31 + v) & M
    return h


def quick_sort(data):
    a = data[:]
    quick(a, 0, len(a) - 1)
    return digest(a)


def sort_lib(data):
    a = data[:]
    a.sort()
    return digest(a)


def hash_map(keys, probes):
    m = {}
    for k in keys:
        k &= 0x3FFFF
        m[k] = m.get(k, 0) + 1
    total = len(m)
    for k in probes:
        c = m.get(k & 0x7FFFF)
        if c is not None:
            total += c
    return total & M


def dijkstra(cells, side):
    n = side * side
    dist = [0x7FFFFFFF] * n
    heap = [0] * (n * 4 + 1)
    dist[0] = 0
    size = 1
    while size > 0:
        top = heap[0]
        size -= 1
        last = heap[size]
        i = 0
        while True:
            c = 2 * i + 1
            if c >= size:
                break
            if c + 1 < size and heap[c + 1] < heap[c]:
                c += 1
            if heap[c] >= last:
                break
            heap[i] = heap[c]
            i = c
        heap[i] = last
        d, u = top >> 32, top & M
        if d > dist[u]:
            continue
        x, y = u % side, u // side
        for k in range(4):
            if k == 0:
                if x == 0:
                    continue
                v = u - 1
            elif k == 1:
                if x == side - 1:
                    continue
                v = u + 1
            elif k == 2:
                if y == 0:
                    continue
                v = u - side
            else:
                if y == side - 1:
                    continue
                v = u + side
            nd = d + cells[v] % 100 + 1
            if nd >= dist[v]:
                continue
            dist[v] = nd
            item = nd << 32 | v
            j = size
            size += 1
            while j > 0:
                p = (j - 1) // 2
                if heap[p] <= item:
                    break
                heap[j] = heap[p]
                j = p
            heap[j] = item
    return sum(dist) & M


def mat_mul(n):
    a, b, c = [0.0] * (n * n), [0.0] * (n * n), [0.0] * (n * n)
    for i in range(n):
        for j in range(n):
            a[i * n + j] = float((i * j + i) % 7 + 1)
            b[i * n + j] = float((i * j + j) % 5 + 1)
    for i in range(n):
        r = i * n
        for k in range(n):
            t = a[r + k]
            s = k * n
            for j in range(n):
                c[r + j] += t * b[s + j]
    return int(sum(c)) & M


def sieve(n):
    composite = bytearray(n + 1)
    i = 2
    while i * i <= n:
        if not composite[i]:
            for j in range(i * i, n + 1, i):
                composite[j] = 1
        i += 1
    count = 0
    for i in range(2, n + 1):
        if not composite[i]:
            count += 1
    return count


def lcs(a, b):
    m = len(b)
    prev, cur = [0] * (m + 1), [0] * (m + 1)
    for raw in a:
        x = raw & 3
        for j in range(1, m + 1):
            if x == b[j - 1] & 3:
                cur[j] = prev[j - 1] + 1
            else:
                p, q = prev[j], cur[j - 1]
                cur[j] = p if p > q else q
        prev, cur = cur, prev
    return prev[m]


def fib(n):
    return n if n < 2 else fib(n - 1) + fib(n - 2)


def run(budget_ns, name, f):
    times, total, result = [], perf_counter_ns(), None
    while len(times) < 3 or perf_counter_ns() - total < budget_ns:
        t = perf_counter_ns()
        r = f()
        times.append(perf_counter_ns() - t)
        assert result is None or r == result, name
        result = r
    first = times[0]
    times.sort()
    print(name, result, times[0], times[len(times) // 2], first, len(times), flush=True)


def main():
    if len(sys.argv) < 2:
        return
    t = int(sys.argv[1]) * 1_000_000
    keys, probes, data = fill(300_000), fill(300_000), fill(500_000)
    map_keys, map_probes = fill(1_000_000), fill(1_000_000)
    s1, s2, cells = fill(2000), fill(2000), fill(300 * 300)
    run(t, "bst", lambda: bst(keys, probes))
    run(t, "quicksort", lambda: quick_sort(data))
    run(t, "sort-lib", lambda: sort_lib(data))
    run(t, "hashmap", lambda: hash_map(map_keys, map_probes))
    run(t, "dijkstra", lambda: dijkstra(cells, 300))
    run(t, "matmul", lambda: mat_mul(200))
    run(t, "sieve", lambda: sieve(5_000_000))
    run(t, "lcs", lambda: lcs(s1, s2))
    run(t, "fib", lambda: fib(32))


main()
