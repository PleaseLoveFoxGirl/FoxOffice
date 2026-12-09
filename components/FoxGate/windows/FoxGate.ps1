#Requires -Version 5.1
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'High')]
param(
    [Parameter(Mandatory = $true)][ValidateSet('Install', 'Remove', 'Status')][string]$Action,
    [Parameter(Mandatory = $true)][string]$Program
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$fullPath = [IO.Path]::GetFullPath($Program)
if ([IO.Path]::GetExtension($fullPath) -ine '.exe') { throw 'Program must identify an .exe file.' }
if ($Action -eq 'Install' -and -not [IO.File]::Exists($fullPath)) { throw "Program not found: $fullPath" }
$normalized = $fullPath.ToUpperInvariant()
$sha = [Security.Cryptography.SHA256]::Create()
try { $id = ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($normalized)))).Replace('-', '').Substring(0, 24) } finally { $sha.Dispose() }
$prefix = "FoxGate-$id"
$names = @("$prefix-Inbound", "$prefix-Outbound")
function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run FoxGate from an elevated Administrator PowerShell.' }
}
function Get-Rules { @(Get-NetFirewallRule -DisplayName $names -ErrorAction SilentlyContinue) }
if ($Action -eq 'Status') {
    $rules = Get-Rules
    if ($rules.Count -eq 0) { [pscustomobject]@{ Program = $fullPath; Isolated = $false; Rules = @() }; exit 0 }
    $result = foreach ($rule in $rules) { $app = Get-NetFirewallApplicationFilter -AssociatedNetFirewallRule $rule; [pscustomobject]@{ Name = $rule.DisplayName; Enabled = [bool]$rule.Enabled; Direction = [string]$rule.Direction; Action = [string]$rule.Action; Profile = [string]$rule.Profile; Program = $app.Program } }
    [pscustomobject]@{ Program = $fullPath; Isolated = ($rules.Count -eq 2); Rules = @($result) }; exit 0
}
Assert-Administrator
Import-Module NetSecurity
if ($Action -eq 'Remove') {
    foreach ($rule in Get-Rules) { if ($PSCmdlet.ShouldProcess($rule.DisplayName, 'Remove FoxGate firewall rule')) { Remove-NetFirewallRule -DisplayName $rule.DisplayName -Confirm:$false } }
    exit 0
}
foreach ($direction in @('Inbound', 'Outbound')) {
    $display = "$prefix-$direction"
    $existing = @(Get-NetFirewallRule -DisplayName $display -ErrorAction SilentlyContinue)
    if ($existing.Count -gt 0) {
        if ($PSCmdlet.ShouldProcess($display, "Enable persistent $direction block")) { $existing | Set-NetFirewallRule -Enabled True -Action Block -Profile Any }
    } elseif ($PSCmdlet.ShouldProcess($display, "Create persistent $direction block for $normalized")) {
        New-NetFirewallRule -DisplayName $display -Group 'FoxGate' -Description "FoxGate application isolation for $normalized" -Program $normalized -Direction $direction -Action Block -Enabled True -Profile Any -Protocol Any -InterfaceType Any -LocalAddress Any -RemoteAddress Any -Confirm:$false | Out-Null
    }
}
$rules = Get-Rules
if ($rules.Count -ne 2 -or @($rules | Where-Object { -not [bool]$_.Enabled -or $_.Action -ne 'Block' }).Count -ne 0) { throw 'FoxGate verification failed: expected two enabled block rules.' }
[pscustomobject]@{ Program = $fullPath; Isolated = $true; Rules = @($rules.DisplayName) }
