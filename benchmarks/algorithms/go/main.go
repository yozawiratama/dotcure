package main

import (
	"fmt"
	"math"
	"os"
	"slices"
	"strconv"
	"time"
)

var seed uint32 = 2463534242

func fill(n int) []int32 {
	a := make([]int32, n)
	for i := range a {
		seed ^= seed << 13
		seed ^= seed >> 17
		seed ^= seed << 5
		a[i] = int32(seed >> 1)
	}
	return a
}

type node struct {
	key         int32
	left, right *node
}

func insert(root *node, key int32) *node {
	if root == nil {
		return &node{key: key}
	}
	n := root
	for {
		if key == n.key {
			return root
		}
		if key < n.key {
			if n.left == nil {
				n.left = &node{key: key}
				return root
			}
			n = n.left
		} else {
			if n.right == nil {
				n.right = &node{key: key}
				return root
			}
			n = n.right
		}
	}
}

func contains(n *node, key int32) bool {
	for n != nil {
		if key == n.key {
			return true
		}
		if key < n.key {
			n = n.left
		} else {
			n = n.right
		}
	}
	return false
}

func walk(n *node, h uint32) uint32 {
	if n == nil {
		return h
	}
	h = walk(n.left, h)
	h = h*31 + uint32(n.key)
	return walk(n.right, h)
}

func bst(keys, probes []int32) uint32 {
	var root *node
	for _, k := range keys {
		root = insert(root, k)
	}
	var hits uint32
	for _, k := range keys {
		if contains(root, k) {
			hits++
		}
	}
	for _, k := range probes {
		if contains(root, k) {
			hits++
		}
	}
	return walk(root, hits)
}

func quick(a []int32, lo, hi int) {
	for lo < hi {
		p, i, j := a[lo+(hi-lo)/2], lo, hi
		for i <= j {
			for a[i] < p {
				i++
			}
			for a[j] > p {
				j--
			}
			if i <= j {
				a[i], a[j] = a[j], a[i]
				i++
				j--
			}
		}
		if j-lo < hi-i {
			quick(a, lo, j)
			lo = i
		} else {
			quick(a, i, hi)
			hi = j
		}
	}
}

func digest(a []int32) uint32 {
	var h uint32
	for i := 0; i < len(a); i += 100 {
		h = h*31 + uint32(a[i])
	}
	return h
}

func quickSort(data []int32) uint32 {
	a := slices.Clone(data)
	quick(a, 0, len(a)-1)
	return digest(a)
}

func sortLib(data []int32) uint32 {
	a := slices.Clone(data)
	slices.Sort(a)
	return digest(a)
}

func hashMap(keys, probes []int32) uint32 {
	m := map[int32]int32{}
	for _, k := range keys {
		m[k&0x3FFFF]++
	}
	sum := uint32(len(m))
	for _, k := range probes {
		if c, ok := m[k&0x7FFFF]; ok {
			sum += uint32(c)
		}
	}
	return sum
}

func dijkstra(cells []int32, side int) uint32 {
	n, size := side*side, 0
	dist := make([]int32, n)
	for i := range dist {
		dist[i] = math.MaxInt32
	}
	heap := make([]int64, n*4+1)
	dist[0] = 0
	size = 1
	for size > 0 {
		top := heap[0]
		size--
		last := heap[size]
		i := 0
		for {
			c := 2*i + 1
			if c >= size {
				break
			}
			if c+1 < size && heap[c+1] < heap[c] {
				c++
			}
			if heap[c] >= last {
				break
			}
			heap[i] = heap[c]
			i = c
		}
		heap[i] = last
		d, u := int32(top>>32), int(top&0xFFFFFFFF)
		if d > dist[u] {
			continue
		}
		x, y := u%side, u/side
		for k := 0; k < 4; k++ {
			var v int
			if k == 0 {
				if x == 0 {
					continue
				}
				v = u - 1
			} else if k == 1 {
				if x == side-1 {
					continue
				}
				v = u + 1
			} else if k == 2 {
				if y == 0 {
					continue
				}
				v = u - side
			} else {
				if y == side-1 {
					continue
				}
				v = u + side
			}
			nd := d + cells[v]%100 + 1
			if nd >= dist[v] {
				continue
			}
			dist[v] = nd
			item := int64(nd)<<32 | int64(v)
			j := size
			size++
			for j > 0 {
				p := (j - 1) / 2
				if heap[p] <= item {
					break
				}
				heap[j] = heap[p]
				j = p
			}
			heap[j] = item
		}
	}
	var sum uint32
	for _, d := range dist {
		sum += uint32(d)
	}
	return sum
}

func matMul(n int) uint32 {
	a, b, c := make([]float64, n*n), make([]float64, n*n), make([]float64, n*n)
	for i := 0; i < n; i++ {
		for j := 0; j < n; j++ {
			a[i*n+j] = float64((i*j+i)%7 + 1)
			b[i*n+j] = float64((i*j+j)%5 + 1)
		}
	}
	for i := 0; i < n; i++ {
		for k := 0; k < n; k++ {
			t := a[i*n+k]
			for j := 0; j < n; j++ {
				c[i*n+j] += t * b[k*n+j]
			}
		}
	}
	sum := 0.0
	for _, v := range c {
		sum += v
	}
	return uint32(int64(sum))
}

func sieve(n int) uint32 {
	composite := make([]bool, n+1)
	for i := 2; i*i <= n; i++ {
		if !composite[i] {
			for j := i * i; j <= n; j += i {
				composite[j] = true
			}
		}
	}
	var count uint32
	for i := 2; i <= n; i++ {
		if !composite[i] {
			count++
		}
	}
	return count
}

func lcs(a, b []int32) uint32 {
	prev, cur := make([]int32, len(b)+1), make([]int32, len(b)+1)
	for _, raw := range a {
		x := raw & 3
		for j := 1; j <= len(b); j++ {
			if x == b[j-1]&3 {
				cur[j] = prev[j-1] + 1
			} else {
				cur[j] = max(prev[j], cur[j-1])
			}
		}
		prev, cur = cur, prev
	}
	return uint32(prev[len(b)])
}

func fib(n int32) uint32 {
	if n < 2 {
		return uint32(n)
	}
	return fib(n-1) + fib(n-2)
}

func main() {
	if len(os.Args) < 2 {
		return
	}
	ms, _ := strconv.Atoi(os.Args[1])
	budget := time.Duration(ms) * time.Millisecond

	keys, probes, data := fill(300_000), fill(300_000), fill(500_000)
	mapKeys, mapProbes := fill(1_000_000), fill(1_000_000)
	s1, s2, cells := fill(2000), fill(2000), fill(300*300)

	run := func(name string, f func() uint32) {
		var times []int64
		var sum uint32
		total := time.Now()
		for len(times) < 3 || time.Since(total) < budget {
			t := nanos()
			r := f()
			times = append(times, nanos()-t)
			if len(times) > 1 && r != sum {
				panic(name)
			}
			sum = r
		}
		first := times[0]
		slices.Sort(times)
		fmt.Println(name, sum, times[0], times[len(times)/2], first, len(times))
	}
	run("bst", func() uint32 { return bst(keys, probes) })
	run("quicksort", func() uint32 { return quickSort(data) })
	run("sort-lib", func() uint32 { return sortLib(data) })
	run("hashmap", func() uint32 { return hashMap(mapKeys, mapProbes) })
	run("dijkstra", func() uint32 { return dijkstra(cells, 300) })
	run("matmul", func() uint32 { return matMul(200) })
	run("sieve", func() uint32 { return sieve(5_000_000) })
	run("lcs", func() uint32 { return lcs(s1, s2) })
	run("fib", func() uint32 { return fib(32) })
}
