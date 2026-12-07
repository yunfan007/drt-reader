#requires -Version 5.1
<#
.SYNOPSIS
    Build the PSS 12.2 malware-scan scope list and report skeleton.

.DESCRIPTION
    PSS 12.2 requires (all of them, else compliance condition 12.1 #8 fails):
      * scan target = the full release payload (installer and/or release archive),
        with hashes matching the published package;
      * at least 2 mutually independent engines (different vendors, different
        signature databases, independent development, separately re-scannable offline);
      * signatures current on the scan day; report carries object hash + engine name
        and version + database version + scan time + conclusion;
      * conclusion = 0 malicious objects; "suspicious/adware/riskware" hits must be
        explained item by item with remediation evidence;
      * scan date within 30 days of the publication date; disagreements must be
        explained and the more conservative conclusion wins.

    This script does two things only: compute hashes and emit a report skeleton.
    It does NOT scan. Scanning must be done by external qualified engines; this
    repository must not self-certify (12.1 #8). See docs/安全合规自评.md.

    NOTE: this file is deliberately ASCII-only, so that Windows PowerShell 5.1
    parses it correctly regardless of the file's encoding.

.PARAMETER Root
    Release payload root (default: publish).

.PARAMETER Out
    Output file (default: scan-scope.txt in the current directory).
#>
[CmdletBinding()]
param(
    [string]$Root = 'publish',
    [string]$Out = 'scan-scope.txt'
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Root)) {
    throw "Release payload directory not found: $Root (run .\build.ps1 -Task publish first)"
}

$rootItem = Get-Item -LiteralPath $Root
$files = Get-ChildItem -LiteralPath $Root -Recurse -File | Sort-Object FullName
if ($files.Count -eq 0) {
    throw "Release payload directory is empty: $Root"
}

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('# PSS 12.2 external malware scan: scope list and report skeleton')
$lines.Add('')
$lines.Add("generated: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')")
$lines.Add("root: $($rootItem.FullName)")
$lines.Add("files: $($files.Count)")
$lines.Add('')
$lines.Add('## 1. Files to scan (full release payload)')
$lines.Add('')
$lines.Add('| # | relative path | bytes | SHA-256 |')
$lines.Add('| --- | --- | --- | --- |')

$index = 0
$total = 0L
foreach ($file in $files) {
    $index++
    $total += $file.Length
    $relative = $file.FullName.Substring($rootItem.FullName.Length).TrimStart('\', '/')
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $lines.Add("| $index | $relative | $($file.Length) | $hash |")
}

$lines.Add('')
$lines.Add("total bytes: $total")
$lines.Add('')
$lines.Add('## 2. Package hashes (compare with the published values)')
$lines.Add('')
foreach ($file in $files | Where-Object { $_.Extension -in '.zip', '.exe', '.msi' }) {
    $relative = $file.FullName.Substring($rootItem.FullName.Length).TrimStart('\', '/')
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $lines.Add("- $relative : SHA-256 $hash")
}

$lines.Add('')
$lines.Add('## 3. Report skeleton (one per engine)')
$lines.Add('')
$lines.Add('```')
$lines.Add('PSS 12.2 external malware scan report')
$lines.Add('scan target: <package file name from section 2>')
$lines.Add('object hash: <SHA-256, must equal section 2>')
$lines.Add('engine: <vendor + product>')
$lines.Add('engine version: <version>')
$lines.Add('signature database: <version + date, current on scan day>')
$lines.Add('scan time: <yyyy-MM-dd HH:mm:ss +offset>')
$lines.Add('mode: offline (12.2 requires offline scan and offline re-scan)')
$lines.Add('conclusion: <0 malicious objects / otherwise list each with remediation>')
$lines.Add('suspicious or riskware: <explain each, or "none">')
$lines.Add('report id: <id or link>')
$lines.Add('```')
$lines.Add('')
$lines.Add('## 4. Engine independence self-check (12.2: all four must hold)')
$lines.Add('')
$lines.Add('| # | criterion | how to verify | engine A | engine B |')
$lines.Add('| --- | --- | --- | --- | --- |')
$lines.Add('| 1 | different operators (not same legal entity / parent / group brand) | public registry or company info | | |')
$lines.Add('| 2 | different signature databases (no shared DB, no OEM / rebrand) | engine + DB version in report, public product docs | | |')
$lines.Add('| 3 | independent development (DB updates maintained separately) | each vendor public update records | | |')
$lines.Add('| 4 | conclusions separately reproducible (third party can re-scan offline) | 12.2 offline re-scan requirement | | |')
$lines.Add('')
$lines.Add('## 5. After the scan')
$lines.Add('')
$lines.Add('Feed the two conclusions back into tools/runtime-evidence.json item ')
$lines.Add('"恶意软件扫描结果" (Malware scan result):')
$lines.Add('  * two engines, 0 malicious objects, complete report fields -> "defect": 0 (full 10 points, S_run 100)')
$lines.Add('  * report missing / fewer than two engines / non-zero conclusion -> "defect": 3 (0 points, and')
$lines.Add('    compliance condition 12.1 #8 is not met)')
$lines.Add('')
$lines.Add('Automated check of the two reports (hash match, fields, age, conclusion):')
$lines.Add('  powershell -NoProfile -ExecutionPolicy Bypass -File tools\scan-verify.ps1 -ReportA a.json -ReportB b.json')
$lines.Add('')
$lines.Add('Recompute the dimension:')
$lines.Add('  python tools\selfscore.py --warnings 0 --runtime-evidence tools\runtime-evidence.json --use-score A-')

$lines | Set-Content -LiteralPath $Out -Encoding UTF8
Write-Host "written: $((Resolve-Path -LiteralPath $Out).Path)"
Write-Host "files: $($files.Count), total bytes: $total"
Write-Host "next: hand this file to two mutually independent engines for offline scanning, then fill section 3."
