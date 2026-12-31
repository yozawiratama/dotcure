# Menjalankan hasil build.ps1: varian bergantian, urutan digeser tiap putaran, hanya di inti cepat.
# Checksum yang berbeda antarbahasa menghentikan skrip. Contoh: pwsh run.ps1 C:\temp\algo hasil.json
param([Parameter(Mandatory)][string]$Out, [Parameter(Mandatory)][string]$Json,
      [int]$Rounds = 3, [int]$BudgetMs = 600, [int]$Affinity = 0x0F, [string]$Python = 'python', [string[]]$Skip = @())
$ErrorActionPreference = 'Stop'
$Out = (Resolve-Path $Out).Path
[Diagnostics.Process]::GetCurrentProcess().ProcessorAffinity = $Affinity   # diwarisi proses anak
$variants = [ordered]@{
    'cure-size'  = @((Get-ChildItem "$Out\cure-size" -Recurse -Filter CureBench.exe)[0].FullName)
    'cure-speed' = @((Get-ChildItem "$Out\cure-speed" -Recurse -Filter CureBench.exe)[0].FullName)
    'dotnet'     = @("$Out\dotnet\Algorithms.exe")
    'go'         = @("$Out\go\algo.exe")
    'rust'       = @("$Out\rust\algo.exe")
    'java'       = @((Get-Command java).Source, '-cp', "$Out\java", 'Main')
    'python'     = @($Python, "$PSScriptRoot\python\main.py")
}
foreach ($s in $Skip) { $variants.Remove($s) }
function Invoke-Variant([string[]]$Cmd, [string[]]$Extra) {
    $psi = [Diagnostics.ProcessStartInfo]::new($Cmd[0])
    $psi.RedirectStandardOutput = $true; $psi.UseShellExecute = $false
    foreach ($a in @($Cmd | Select-Object -Skip 1) + $Extra) { if ($a) { $psi.ArgumentList.Add($a) } }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = [Diagnostics.Process]::Start($psi)
    try { $p.PriorityClass = 'High' } catch {}   # program lain di laptop yang sama tidak menyela pengukuran
    $read = $p.StandardOutput.ReadToEndAsync()
    $peak = 0
    if ($Extra) { while (-not $p.WaitForExit(50)) { $p.Refresh(); try { $peak = [math]::Max($peak, $p.PeakWorkingSet64) } catch {} } }
    $p.WaitForExit(); $ms = $sw.Elapsed.TotalMilliseconds
    if ($p.ExitCode) { throw "$($Cmd[0]) keluar $($p.ExitCode)" }
    @{ ms = $ms; peakMB = $peak / 1MB; out = $read.Result }
}
$rows = [Collections.Generic.List[object]]::new(); $start = @{}; $peaks = @{}; $sums = @{}; $load = @()
$names = @($variants.Keys)
foreach ($r in 0..($Rounds - 1)) {
    $load += (Get-CimInstance Win32_Processor).LoadPercentage
    foreach ($k in 0..($names.Count - 1)) {
        $v = $names[($k + $r * 2) % $names.Count]
        $start[$v] += @(1..7 | ForEach-Object { (Invoke-Variant $variants[$v] @()).ms })
        $res = Invoke-Variant $variants[$v] @("$BudgetMs")
        $peaks[$v] += @($res.peakMB)
        foreach ($line in $res.out.Trim() -split "`r?`n") {
            $f = $line -split ' '
            if (-not $sums[$f[0]]) { $sums[$f[0]] = $f[1] }
            if ($sums[$f[0]] -ne $f[1]) { throw "checksum $($f[0]) berbeda di ${v}: $($f[1]) vs $($sums[$f[0]])" }
            $rows.Add([pscustomobject]@{ round = $r; variant = $v; algo = $f[0]; minMs = $f[2] / 1e6; medianMs = $f[3] / 1e6; firstMs = $f[4] / 1e6; iters = [int]$f[5] })
        }
    }
}
$summary = foreach ($g in $rows | Group-Object algo, variant) {
    $m = @($g.Group.minMs | Sort-Object)
    [pscustomobject]@{ algo = $g.Group[0].algo; variant = $g.Group[0].variant; bestMs = [math]::Round($m[0], 3)
        spreadPct = [math]::Round(($m[-1] / $m[0] - 1) * 100); medianMs = [math]::Round((@($g.Group.medianMs | Sort-Object)[0]), 3)
        firstMs = [math]::Round((@($g.Group.firstMs | Sort-Object)[0]), 3) }
}
$proc = foreach ($v in $names) {
    [pscustomobject]@{ variant = $v; startMs = [math]::Round((@($start[$v] | Sort-Object)[0]), 1); peakMB = [math]::Round((@($peaks[$v] | Sort-Object)[0]), 0) }
}
@{ date = (Get-Date -Format o); rounds = $Rounds; budgetMs = $BudgetMs; affinity = $Affinity; loadPercentPerRound = $load; checksums = $sums; process = $proc; summary = $summary; raw = $rows } |
    ConvertTo-Json -Depth 5 | Out-File -Encoding utf8 $Json
"beban CPU tiap putaran: $($load -join ', ')%"
foreach ($field in 'bestMs', 'spreadPct', 'medianMs', 'firstMs') {
    "`n$field"
    $summary | Group-Object algo | ForEach-Object {
        $o = [ordered]@{ algo = $_.Name }; foreach ($v in $names) { $o[$v] = ($_.Group | Where-Object variant -eq $v).$field }; [pscustomobject]$o
    } | Format-Table | Out-String -Width 200
}
$proc | Format-Table
