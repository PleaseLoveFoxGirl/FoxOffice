param([string]$Gcc = (Get-Command gcc -ErrorAction Stop).Source, [string]$OutputDir = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (!$OutputDir) { $OutputDir = Join-Path $root 'tools' }
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$math = Join-Path $root 'components/VeraCryFox/math/lifox'
$security = Join-Path $root 'components/VeraCryFox/security/lifox'
$common = @('-O2','-std=c11','-Wall','-Wextra','-shared',"-I$math","-I$security")
& $Gcc @common (Join-Path $math 'lifox_math.c') (Join-Path $security 'lifox_security.c') (Join-Path $security 'lifox_capi.c') -o (Join-Path $OutputDir 'lifox.dll') -ladvapi32
if ($LASTEXITCODE) { throw "Lifox build failed: $LASTEXITCODE" }
& $Gcc -O2 -std=c11 -Wall -Wextra -Werror -shared (Join-Path $root 'components/FoxEntropy/fox_entropy.c') -o (Join-Path $OutputDir 'foxentropy.dll') -lbcrypt
if ($LASTEXITCODE) { throw "FoxEntropy build failed: $LASTEXITCODE" }
Get-Item (Join-Path $OutputDir 'lifox.dll'),(Join-Path $OutputDir 'foxentropy.dll') | Select-Object FullName,Length
