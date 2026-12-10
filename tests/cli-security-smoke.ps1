param(
    [Parameter(Mandatory = $true)][string]$PackagePath,
    [Parameter(Mandatory = $true)][string]$ReportPath
)
$ErrorActionPreference = 'Stop'
$passed = @()
$failure = ''
$dir = Join-Path ([IO.Path]::GetTempPath()) ('FoxSuite-cli-smoke-' + [Guid]::NewGuid().ToString('N'))
try {
    $cli = Join-Path ([IO.Path]::GetFullPath($PackagePath)) 'foxoffice.cmd'
    New-Item -ItemType Directory -Path $dir | Out-Null
    if ((& $cli --version | Out-String).Trim() -ne '0.6.0' -or $LASTEXITCODE) { throw 'version' }; $passed += 'version'
    $b32 = (& $cli random --bytes 32 --encoding base32 | Out-String).Trim(); if ($LASTEXITCODE -or $b32 -notmatch '^[A-Z2-7=]{56}$') { throw 'base32' }; $passed += 'base32'
    $b64 = (& $cli random --bytes 32 --encoding base64 | Out-String).Trim(); if ($LASTEXITCODE -or [Convert]::FromBase64String($b64).Length -ne 32) { throw 'base64' }; $passed += 'base64'
    $b128 = (& $cli random --bytes 32 --encoding base128 | Out-String).Trim(); if ($LASTEXITCODE -or $b128 -notmatch '^[0-9A-F]{74}$') { throw 'base128' }; $passed += 'base128'
    $uuid = (& $cli uuid | Out-String).Trim(); $null = [Guid]::Parse($uuid); if ($LASTEXITCODE -or $uuid.Replace('-', '').Substring(12, 1) -ne '4') { throw 'uuid' }; $passed += 'uuid'
    $digits = (& $cli password --length 32 --profile digits | Out-String).Trim(); if ($LASTEXITCODE -or $digits -notmatch '^[0-9]{32}$') { throw 'password' }; $passed += 'password'

    $input = Join-Path $dir 'data.txt'; $prefix = Join-Path $dir 'ed'; $sig = Join-Path $dir 'data.sig'
    [IO.File]::WriteAllText($input, 'CLI signed content', [Text.Encoding]::ASCII)
    'correct horse battery staple' | & $cli key-generate --output-prefix $prefix --algorithm ed25519 --password-stdin | Out-Null
    if ($LASTEXITCODE) { throw 'key-generate' }; $passed += 'key-generate'
    'correct horse battery staple' | & $cli sign --input $input --private-key ($prefix + '.private.foxkey') --output $sig --password-stdin | Out-Null
    if ($LASTEXITCODE) { throw 'sign' }; $passed += 'sign'
    & $cli verify --input $input --public-key ($prefix + '.public.pem') --signature $sig --algorithm ed25519 | Out-Null
    if ($LASTEXITCODE) { throw 'verify' }; $passed += 'verify'
    [IO.File]::AppendAllText($input, 'changed')
    & $cli verify --input $input --public-key ($prefix + '.public.pem') --signature $sig --algorithm ed25519 | Out-Null
    if ($LASTEXITCODE -ne 3) { throw 'negative verify' }; $passed += 'negative-verify'
    $scan = (& $cli scan-xyz $input | Out-String); if ($LASTEXITCODE) { throw 'scan-xyz' }
    $report = $scan | ConvertFrom-Json; if ($null -eq $report.Findings) { throw 'scan report' }; $passed += 'scan-xyz'

    $plain = Join-Path $dir 'plain.bin'; $encrypted = Join-Path $dir 'data.foxenc2'; $decrypted = Join-Path $dir 'decrypted.bin'
    [IO.File]::WriteAllBytes($plain, [byte[]](0..255))
    'correct horse battery staple' | & $cli encrypt --input $plain --output $encrypted --chunk 65536 --password-stdin | Out-Null
    if ($LASTEXITCODE) { throw 'encrypt' }; $passed += 'encrypt'
    'correct horse battery staple' | & $cli decrypt --input $encrypted --output $decrypted --password-stdin | Out-Null
    if ($LASTEXITCODE) { throw 'decrypt' }
    if ((Get-FileHash $plain -Algorithm SHA256).Hash -ne (Get-FileHash $decrypted -Algorithm SHA256).Hash) { throw 'round-trip hash' }; $passed += 'decrypt'
}
catch { $failure = $_.Exception.Message }
finally { if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue } }
[pscustomobject]@{ Success = ($failure.Length -eq 0); Passed = $passed; Error = $failure } | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $ReportPath -Encoding UTF8
if ($failure.Length -ne 0) { exit 1 }
