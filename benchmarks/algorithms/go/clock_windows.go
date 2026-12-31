package main

import (
	"syscall"
	"unsafe"
)

// time.Now di Windows berlangkah kasar (sampai ~0,5 ms atau lebih): algoritma singkat terukur 0.
// QueryPerformanceCounter adalah jam yang juga dipakai runtime lain di benchmark ini.
var (
	kernel32 = syscall.NewLazyDLL("kernel32.dll")
	counter  = kernel32.NewProc("QueryPerformanceCounter")
	perSec   = func() float64 {
		var f int64
		kernel32.NewProc("QueryPerformanceFrequency").Call(uintptr(unsafe.Pointer(&f)))
		return float64(f)
	}()
)

func nanos() int64 {
	var c int64
	counter.Call(uintptr(unsafe.Pointer(&c)))
	return int64(float64(c) / perSec * 1e9)
}
