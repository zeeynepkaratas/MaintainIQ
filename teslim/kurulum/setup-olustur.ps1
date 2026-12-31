<#
.SYNOPSIS
  MaintainIQ-Setup-1.0.0.exe dosyasını üretir.
.DESCRIPTION
  DevExpress deneme sürümüyle derlenen dosyalar dağıtılamaz. Derleme DX1000 uyarısı verirse betik durur.
  -Deneme, kurulum betiğini yalnızca bu bilgisayarda sınamak içindir; çıkan dosya teslim edilmez.
#>
[CmdletBinding()]
param([switch]$Deneme, [string]$Iscc)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$output = Join-Path $root 'artifacts\setup'
$publish = Join-Path $output 'yayin'

if (-not $Iscc) {
    $Iscc = @("$env:ProgramFiles\Inno Setup 7\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Iscc -or -not (Test-Path $Iscc)) { throw 'Inno Setup bulunamadı: https://jrsoftware.org/isinfo.php' }

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
# --no-incremental: lisans uyarısı önbellekten dolayı atlanmasın.
$log = dotnet build (Join-Path $root 'src\MaintainIQ.UI\MaintainIQ.UI.csproj') -c Release -r win-x64 --self-contained true --no-incremental
if ($LASTEXITCODE -ne 0) { $log; throw 'Derleme başarısız.' }
if (($log -match 'DX1000') -and -not $Deneme) {
    throw 'DevExpress lisansı geçerli değil (DX1000). Deneme sürümüyle üretilen kurulum dosyası dağıtılamaz. Lisansı kaydedip yeniden deneyin.'
}
dotnet publish (Join-Path $root 'src\MaintainIQ.UI\MaintainIQ.UI.csproj') -c Release -r win-x64 --self-contained true --no-build -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Yayın başarısız.' }

$arguments = @("/DYayin=$publish", "/O$output", '/Q')
if ($Deneme) { $arguments += '/DDeneme'; $arguments += '/FDENEME-DAGITMAYIN' }
& $Iscc @arguments (Join-Path $PSScriptRoot 'MaintainIQ.iss')
if ($LASTEXITCODE -ne 0) { throw 'Kurulum dosyası derlenemedi.' }
Get-ChildItem $output -Filter *.exe | ForEach-Object { '{0}  {1:N1} MB' -f $_.FullName, ($_.Length / 1MB) }
