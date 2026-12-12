# Kiri 3ds Universal Translator, creado originalmente por KiriLUL (GPL-3.0, ver ..\LICENSE).
# Builds everything into the dist folder and makes the zip to share.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$repo = Split-Path $PSScriptRoot -Parent
$root = Join-Path $repo 'dist'
$app = Join-Path $root 'bin\Kiri'
if (Test-Path $app) { Remove-Item -Recurse -Force $app }
New-Item -ItemType Directory -Force $app | Out-Null
dotnet publish App\Kiri.csproj -c Release -p:KiriPublish=true -o $app
if ($LASTEXITCODE -ne 0) { exit 1 }
dotnet run --project Tools\CompatCheck -c Release -- (Join-Path $PSScriptRoot 'Tests\compat')
if ($LASTEXITCODE -ne 0) { Write-Error 'La prueba de retrocompatibilidad ha fallado: no se empaqueta.'; exit 1 }
Get-ChildItem $app -Filter *.pdb | Remove-Item -Force
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:App\app.ico "/out:$root\Kiri.exe" Launcher\Launcher.cs
if ($LASTEXITCODE -ne 0) { exit 1 }
foreach ($d in 'Decrypted games', 'output\Translated games', 'output\Projects', 'bin\licenses') { New-Item -ItemType Directory -Force (Join-Path $root $d) | Out-Null }
Copy-Item (Join-Path $repo 'LICENSE'), (Join-Path $repo 'THIRD-PARTY-NOTICES.md') $root -Force
$readme = (Get-Content (Join-Path $repo 'README.md') -Raw -Encoding UTF8) -replace 'src/package/banner-opensource.png', 'bin/banner.png'
[IO.File]::WriteAllText((Join-Path $root 'README.md'), $readme)
Copy-Item package\LEEME.txt (Join-Path $root 'bin') -Force
Copy-Item package\banner-opensource.png (Join-Path $root 'bin\banner.png') -Force
Copy-Item (Join-Path $repo 'licenses\*') (Join-Path $root 'bin\licenses') -Force
$rulesOut = Join-Path $root 'bin\Data\formatos'
if (Test-Path $rulesOut) { Remove-Item -Recurse -Force $rulesOut }
New-Item -ItemType Directory -Force $rulesOut | Out-Null
Copy-Item Data\formatos\*.json $rulesOut -Force
$pub = $root
$stage = Join-Path $pub 'paquete\Kiri 3ds Universal Translator'
if (Test-Path (Join-Path $pub 'paquete')) { Remove-Item -Recurse -Force (Join-Path $pub 'paquete') }
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item "$root\Kiri.exe", "$root\README.md", "$root\LICENSE", "$root\THIRD-PARTY-NOTICES.md" $stage
foreach ($d in 'Decrypted games', 'output\Translated games', 'output\Projects', 'bin\licenses') { New-Item -ItemType Directory -Force (Join-Path $stage $d) | Out-Null }
Copy-Item $app (Join-Path $stage 'bin\Kiri') -Recurse
Copy-Item package\LEEME.txt (Join-Path $stage 'bin')
Copy-Item package\banner-opensource.png (Join-Path $stage 'bin\banner.png')
Copy-Item (Join-Path $repo 'licenses\*') (Join-Path $stage 'bin\licenses')
New-Item -ItemType Directory -Force (Join-Path $stage 'bin\Data\formatos') | Out-Null
Copy-Item Data\formatos\*.json (Join-Path $stage 'bin\Data\formatos')
$zip = Join-Path $pub 'Kiri-1.1.6.zip'
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory((Split-Path $stage), $zip, 'Optimal', $false)
"Listo: $root\Kiri.exe  y  $zip"
