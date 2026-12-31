# Membangun semua varian ke folder keluaran, di luar repo. Contoh: pwsh build.ps1 C:\temp\algo
param([Parameter(Mandatory)][string]$Out, [string]$Cure = 'cure')   # -Cure: CLI lain, mis. hasil build repo ini
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$jobs = @(
    foreach ($opt in 'size', 'speed') {
        Start-ThreadJob -Name "cure-$opt" {
            $dir = "$using:Out\src-$using:opt\CureBench"
            if (-not (Test-Path $dir)) { & $using:Cure new console CureBench --output $dir }
            Copy-Item "$using:here\csharp\Program.cs" "$dir\Program.cs" -Force
            & $using:Cure publish --target win-x64 --opt $using:opt --project "$dir\CureBench.csproj" --output "$using:Out\cure-$using:opt"
            "exit $LASTEXITCODE"
        }
    }
    Start-ThreadJob -Name dotnet { dotnet publish "$using:here\csharp\Algorithms.csproj" -c Release --artifacts-path "$using:Out\obj-dotnet" "-p:PublishDir=$using:Out\dotnet\" -v q; "exit $LASTEXITCODE" }
    Start-ThreadJob -Name go { Set-Location "$using:here\go"; go build -o "$using:Out\go\algo.exe" .; "exit $LASTEXITCODE" }
    Start-ThreadJob -Name rust {
        New-Item -ItemType Directory -Force "$using:Out\rust" | Out-Null
        rustc --edition 2021 -C opt-level=3 -C lto=fat -C codegen-units=1 -o "$using:Out\rust\algo.exe" "$using:here\rust\main.rs"; "exit $LASTEXITCODE"
    }
    Start-ThreadJob -Name java { javac -d "$using:Out\java" "$using:here\java\Main.java"; "exit $LASTEXITCODE" }
)
foreach ($j in $jobs) { "== $($j.Name)"; Receive-Job $j -Wait -ErrorAction Continue 2>&1 }
