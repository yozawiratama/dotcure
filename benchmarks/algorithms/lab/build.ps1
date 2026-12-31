# Lab sebab-akibat: lima konfigurasi (jit, aot-size, aot-balanced, aot-speed, aot-speed-v3). Jalankan: <keluaran>\<konfigurasi>\Lab.exe 5 "" 4
param([Parameter(Mandatory)][string]$root)   # folder keluaran, di luar repo
$env:PATH += ";C:\Program Files (x86)\Microsoft Visual Studio\Installer"
${env:ProgramFiles(x86)} = "C:\Program Files (x86)"
$cfg = [ordered]@{ jit = @(); 'aot-size' = '-p:PublishAot=true','-p:OptimizationPreference=Size'; 'aot-balanced' = @('-p:PublishAot=true')
  'aot-speed' = '-p:PublishAot=true','-p:OptimizationPreference=Speed'; 'aot-speed-v3' = '-p:PublishAot=true','-p:OptimizationPreference=Speed','-p:IlcInstructionSet=x86-64-v3' }
$jobs = foreach ($k in $cfg.Keys) { Start-ThreadJob -Name $k { $a = $using:cfg; dotnet publish "$using:PSScriptRoot\Lab.csproj" -c Release -r win-x64 --self-contained ($using:k -ne 'jit') --artifacts-path "$using:root\obj-$using:k" "-p:PublishDir=$using:root\$using:k\" @($a[$using:k]) -v q 2>&1 | Select-Object -Last 4; "exit $LASTEXITCODE" } }
foreach ($j in $jobs) { "== $($j.Name)"; Receive-Job $j -Wait }
