use std::collections::HashMap;
use std::hint::black_box;
use std::time::{Duration, Instant};

struct Rng(u32);
impl Rng {
    fn fill(&mut self, n: usize) -> Vec<i32> {
        (0..n)
            .map(|_| {
                self.0 ^= self.0 << 13;
                self.0 ^= self.0 >> 17;
                self.0 ^= self.0 << 5;
                (self.0 >> 1) as i32
            })
            .collect()
    }
}

struct Node {
    key: i32,
    left: Option<Box<Node>>,
    right: Option<Box<Node>>,
}

fn insert(root: &mut Option<Box<Node>>, key: i32) {
    let mut cur = root;
    while let Some(n) = cur {
        if key == n.key {
            return;
        }
        cur = if key < n.key { &mut n.left } else { &mut n.right };
    }
    *cur = Some(Box::new(Node { key, left: None, right: None }));
}

fn contains(root: &Option<Box<Node>>, key: i32) -> bool {
    let mut cur = root;
    while let Some(n) = cur {
        if key == n.key {
            return true;
        }
        cur = if key < n.key { &n.left } else { &n.right };
    }
    false
}

fn walk(n: &Option<Box<Node>>, h: u32) -> u32 {
    let Some(n) = n else { return h };
    let h = walk(&n.left, h).wrapping_mul(31).wrapping_add(n.key as u32);
    walk(&n.right, h)
}

// Pohon dibebaskan di dalam pengukuran (tidak ada GC yang menundanya).
fn bst(keys: &[i32], probes: &[i32]) -> u32 {
    let mut root = None;
    for &k in keys {
        insert(&mut root, k);
    }
    let mut hits = 0;
    for &k in keys {
        if contains(&root, k) {
            hits += 1;
        }
    }
    for &k in probes {
        if contains(&root, k) {
            hits += 1;
        }
    }
    walk(&root, hits)
}

fn quick(a: &mut [i32], mut lo: isize, mut hi: isize) {
    while lo < hi {
        let p = a[(lo + (hi - lo) / 2) as usize];
        let (mut i, mut j) = (lo, hi);
        while i <= j {
            while a[i as usize] < p {
                i += 1;
            }
            while a[j as usize] > p {
                j -= 1;
            }
            if i <= j {
                a.swap(i as usize, j as usize);
                i += 1;
                j -= 1;
            }
        }
        if j - lo < hi - i {
            quick(a, lo, j);
            lo = i;
        } else {
            quick(a, i, hi);
            hi = j;
        }
    }
}

fn digest(a: &[i32]) -> u32 {
    a.iter().step_by(100).fold(0u32, |h, &v| h.wrapping_mul(31).wrapping_add(v as u32))
}

fn quick_sort(data: &[i32]) -> u32 {
    let mut a = data.to_vec();
    let hi = a.len() as isize - 1;
    quick(&mut a, 0, hi);
    digest(&a)
}

fn sort_lib(data: &[i32]) -> u32 {
    let mut a = data.to_vec();
    a.sort_unstable();
    digest(&a)
}

fn hash_map(keys: &[i32], probes: &[i32]) -> u32 {
    let mut m: HashMap<i32, i32> = HashMap::new();
    for &k in keys {
        *m.entry(k & 0x3FFFF).or_insert(0) += 1;
    }
    let mut sum = m.len() as u32;
    for &k in probes {
        if let Some(&c) = m.get(&(k & 0x7FFFF)) {
            sum = sum.wrapping_add(c as u32);
        }
    }
    sum
}

fn dijkstra(cells: &[i32], side: usize) -> u32 {
    let n = side * side;
    let mut dist = vec![i32::MAX; n];
    let mut heap = vec![0i64; n * 4 + 1];
    dist[0] = 0;
    let mut size = 1;
    while size > 0 {
        let top = heap[0];
        size -= 1;
        let last = heap[size];
        let mut i = 0;
        loop {
            let mut c = 2 * i + 1;
            if c >= size {
                break;
            }
            if c + 1 < size && heap[c + 1] < heap[c] {
                c += 1;
            }
            if heap[c] >= last {
                break;
            }
            heap[i] = heap[c];
            i = c;
        }
        heap[i] = last;
        let (d, u) = ((top >> 32) as i32, (top & 0xFFFF_FFFF) as usize);
        if d > dist[u] {
            continue;
        }
        let (x, y) = (u % side, u / side);
        for k in 0..4 {
            let v = if k == 0 {
                if x == 0 {
                    continue;
                }
                u - 1
            } else if k == 1 {
                if x == side - 1 {
                    continue;
                }
                u + 1
            } else if k == 2 {
                if y == 0 {
                    continue;
                }
                u - side
            } else {
                if y == side - 1 {
                    continue;
                }
                u + side
            };
            let nd = d + cells[v] % 100 + 1;
            if nd >= dist[v] {
                continue;
            }
            dist[v] = nd;
            let item = (nd as i64) << 32 | v as i64;
            let mut j = size;
            size += 1;
            while j > 0 {
                let p = (j - 1) / 2;
                if heap[p] <= item {
                    break;
                }
                heap[j] = heap[p];
                j = p;
            }
            heap[j] = item;
        }
    }
    dist.iter().fold(0u32, |s, &d| s.wrapping_add(d as u32))
}

fn mat_mul(n: usize) -> u32 {
    let (mut a, mut b, mut c) = (vec![0f64; n * n], vec![0f64; n * n], vec![0f64; n * n]);
    for i in 0..n {
        for j in 0..n {
            a[i * n + j] = ((i * j + i) % 7 + 1) as f64;
            b[i * n + j] = ((i * j + j) % 5 + 1) as f64;
        }
    }
    for i in 0..n {
        for k in 0..n {
            let t = a[i * n + k];
            for j in 0..n {
                c[i * n + j] += t * b[k * n + j];
            }
        }
    }
    c.iter().sum::<f64>() as i64 as u32
}

fn sieve(n: usize) -> u32 {
    let mut composite = vec![false; n + 1];
    let mut i = 2;
    while i * i <= n {
        if !composite[i] {
            let mut j = i * i;
            while j <= n {
                composite[j] = true;
                j += i;
            }
        }
        i += 1;
    }
    let mut count = 0;
    for i in 2..=n {
        if !composite[i] {
            count += 1;
        }
    }
    count
}

fn lcs(a: &[i32], b: &[i32]) -> u32 {
    let mut prev = vec![0i32; b.len() + 1];
    let mut cur = vec![0i32; b.len() + 1];
    for &raw in a {
        let x = raw & 3;
        for j in 1..=b.len() {
            cur[j] = if x == b[j - 1] & 3 { prev[j - 1] + 1 } else { prev[j].max(cur[j - 1]) };
        }
        std::mem::swap(&mut prev, &mut cur);
    }
    prev[b.len()] as u32
}

fn fib(n: i32) -> u32 {
    if n < 2 { n as u32 } else { fib(n - 1) + fib(n - 2) }
}

fn run(budget: Duration, name: &str, f: impl Fn() -> u32) {
    let mut times: Vec<u128> = Vec::new();
    let mut sum = 0;
    let total = Instant::now();
    while times.len() < 3 || total.elapsed() < budget {
        let t = Instant::now();
        let r = black_box(f());
        times.push(t.elapsed().as_nanos());
        assert!(times.len() == 1 || r == sum, "{name}");
        sum = r;
    }
    let first = times[0];
    times.sort();
    println!("{name} {sum} {} {} {first} {}", times[0], times[times.len() / 2], times.len());
}

fn main() {
    let Some(ms) = std::env::args().nth(1) else { return };
    let t = Duration::from_millis(ms.parse().unwrap());
    let mut rng = Rng(2463534242);
    let (keys, probes, data) = (rng.fill(300_000), rng.fill(300_000), rng.fill(500_000));
    let (map_keys, map_probes) = (rng.fill(1_000_000), rng.fill(1_000_000));
    let (s1, s2, cells) = (rng.fill(2000), rng.fill(2000), rng.fill(300 * 300));

    run(t, "bst", || bst(black_box(&keys), &probes));
    run(t, "quicksort", || quick_sort(black_box(&data)));
    run(t, "sort-lib", || sort_lib(black_box(&data)));
    run(t, "hashmap", || hash_map(black_box(&map_keys), &map_probes));
    run(t, "dijkstra", || dijkstra(black_box(&cells), black_box(300)));
    run(t, "matmul", || mat_mul(black_box(200)));
    run(t, "sieve", || sieve(black_box(5_000_000)));
    run(t, "lcs", || lcs(black_box(&s1), &s2));
    run(t, "fib", || fib(black_box(32)));
}
