param(
    [Parameter(Mandatory = $true)][string]$PackagePath,
    [Parameter(Mandatory = $true)][string]$ReportPath
)
$ErrorActionPreference = 'Stop'
$visited = @()
$failure = ''
$p = $null
try {
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    $exe = Join-Path ([IO.Path]::GetFullPath($PackagePath)) 'FoxSuite.exe'
    $p = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -PassThru
    for ($i = 0; $i -lt 40 -and $p.MainWindowHandle -eq 0; $i++) { Start-Sleep -Milliseconds 500; $p.Refresh() }
    if ($p.MainWindowHandle -eq 0) { throw 'Main window was not created.' }
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
    if ($null -eq $root) { throw 'UI Automation root unavailable.' }
    $titles = @('工作台', '文档与表格', 'PDF 工作室', '加密容器', 'VeraCryFox', '流式加解密', '随机与密钥', '系统字体', 'PQSeal', '签名与校验', '二进制 XYZ', '审计账本', '隐私与历史', '网络边界')
    foreach ($title in $titles) {
        $condition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $title)
        $elements = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
        $button = $null
        foreach ($element in $elements) { if ($element.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button) { $button = $element; break } }
        if ($null -eq $button) { throw "Navigation button not found: $title" }
        $invoke = $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
        $invoke.Invoke(); Start-Sleep -Milliseconds 450; $p.Refresh()
        if ($p.HasExited) { throw "Application exited on page: $title" }
        if (!$p.Responding) { throw "Application stopped responding on page: $title" }
        $visited += $title
    }
}
catch { $failure = $_.Exception.Message }
finally {
    if ($null -ne $p -and !$p.HasExited) {
        $null = $p.CloseMainWindow()
        if (!$p.WaitForExit(5000)) { $p.Kill(); $p.WaitForExit() }
    }
}
[pscustomobject]@{ Success = ($failure.Length -eq 0 -and $visited.Count -eq 14); Visited = $visited; Error = $failure } | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $ReportPath -Encoding UTF8
if ($failure.Length -ne 0 -or $visited.Count -ne 14) { exit 1 }
