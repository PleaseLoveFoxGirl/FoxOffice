param(
    [Parameter(Mandatory = $true)][string]$OutputDir,
    [string]$Runtime = 'win-x64'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$version = '0.6.0'
$output = [IO.Path]::GetFullPath($OutputDir)
$archive = $output + '.zip'
$hashFile = $archive + '.sha256'
if ($output -eq $root -or $output -eq [IO.Path]::GetPathRoot($output)) { throw 'Refusing unsafe output path.' }
if ((Test-Path -LiteralPath $output) -or (Test-Path -LiteralPath $archive) -or (Test-Path -LiteralPath $hashFile)) { throw 'Output directory, archive or hash file already exists.' }
foreach ($name in 'lifox.dll', 'foxentropy.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $root "tools/$name") -PathType Leaf)) { throw "Missing tools/$name; run scripts/build-native.ps1 first." }
}
$parent = Split-Path -Parent $output
New-Item -ItemType Directory -Force -Path $parent | Out-Null
New-Item -ItemType Directory -Path $output | Out-Null
$completed = $false
$smoke = Join-Path ([IO.Path]::GetTempPath()) ('FoxSuite-package-smoke-' + [Guid]::NewGuid().ToString('N'))
try {
    & dotnet publish (Join-Path $root 'src/FoxSuite.App/FoxSuite.App.csproj') -c Release -r $Runtime --self-contained true -o $output -p:DebugType=None -p:DebugSymbols=false --nologo
    if ($LASTEXITCODE) { throw "Application publish failed: $LASTEXITCODE" }
    $cli = Join-Path $output 'cli'
    & dotnet publish (Join-Path $root 'src/FoxOffice.Cli/FoxOffice.Cli.csproj') -c Release -r $Runtime --self-contained true -o $cli -p:DebugType=None -p:DebugSymbols=false --nologo
    if ($LASTEXITCODE) { throw "CLI publish failed: $LASTEXITCODE" }
    foreach ($tools in (Join-Path $output 'tools'), (Join-Path $cli 'tools')) {
        New-Item -ItemType Directory -Force -Path $tools | Out-Null
        Copy-Item -LiteralPath (Join-Path $root 'tools/lifox.dll'), (Join-Path $root 'tools/foxentropy.dll') -Destination $tools -Force
    }
    @('@echo off', 'setlocal', '"%~dp0cli\foxoffice.exe" %*', 'exit /b %ERRORLEVEL%') | Set-Content -LiteralPath (Join-Path $output 'foxoffice.cmd') -Encoding Ascii
    Copy-Item -LiteralPath (Join-Path $root 'README.md'), (Join-Path $root 'CHANGELOG.md'), (Join-Path $root 'SECURITY.md'), (Join-Path $root 'THIRD_PARTY_NOTICES.md'), (Join-Path $root 'LICENSE') -Destination $output
    Copy-Item -LiteralPath (Join-Path $root 'licenses') -Destination $output -Recurse

    $wrapper = Join-Path $output 'foxoffice.cmd'
    $reported = (& $wrapper --version | Out-String).Trim()
    if ($LASTEXITCODE -or $reported -ne $version) { throw "CLI version smoke failed: $reported" }
    $random = (& $wrapper random --bytes 32 --encoding base64 | Out-String).Trim()
    if ($LASTEXITCODE -or [Convert]::FromBase64String($random).Length -ne 32) { throw 'CLI random smoke failed.' }
    & $wrapper scan-xyz (Join-Path $output 'FoxSuite.exe') | Out-Null
    if ($LASTEXITCODE) { throw "CLI XYZ smoke failed: $LASTEXITCODE" }

    New-Item -ItemType Directory -Path $smoke | Out-Null
    $plain = Join-Path $smoke 'plain.bin'; $encrypted = Join-Path $smoke 'data.foxenc2'; $decrypted = Join-Path $smoke 'decrypted.bin'
    [IO.File]::WriteAllBytes($plain, [byte[]](0..255))
    'correct horse battery staple' | & $wrapper encrypt --input $plain --output $encrypted --chunk 65536 --password-stdin | Out-Null
    if ($LASTEXITCODE) { throw "CLI encryption smoke failed: $LASTEXITCODE" }
    'correct horse battery staple' | & $wrapper decrypt --input $encrypted --output $decrypted --password-stdin | Out-Null
    if ($LASTEXITCODE) { throw "CLI decryption smoke failed: $LASTEXITCODE" }
    if ((Get-FileHash -LiteralPath $plain -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $decrypted -Algorithm SHA256).Hash) { throw 'CLI round-trip hash mismatch.' }

    Compress-Archive -LiteralPath $output -DestinationPath $archive -CompressionLevel Optimal
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath $hashFile -Value ($hash + '  ' + [IO.Path]::GetFileName($archive)) -Encoding Ascii
    $completed = $true
    Write-Output "Package: $output"
    Write-Output "Archive: $archive"
    Write-Output "SHA256: $hash"
}
finally {
    if (Test-Path -LiteralPath $smoke) { Remove-Item -LiteralPath $smoke -Recurse -Force -ErrorAction SilentlyContinue }
    if (!$completed) {
        if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force -ErrorAction SilentlyContinue }
        Remove-Item -LiteralPath $archive, $hashFile -Force -ErrorAction SilentlyContinue
    }
}
