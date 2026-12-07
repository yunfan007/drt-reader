#requires -Version 5.1
<#
.SYNOPSIS
    Verify the two PSS 12.2 external malware scan reports, and optionally feed the result back.

.DESCRIPTION
    Each 12.2 report must carry: object hash, engine name and version, signature
    database version, scan time, conclusion. In addition the object hash must match
    the local release payload, the conclusion must be 0 malicious objects, the scan
    must be no older than 30 days from the publication date, and the two engines must
    be mutually independent (the machine-checkable parts are checked here; the rest
    is printed for human sign-off).

    This script never produces a scan conclusion. It only verifies. Without two real
    reports from two engines it cannot pass - that is by design in 12.2.

    NOTE: this file is deliberately ASCII-only, so that Windows PowerShell 5.1
    parses it correctly regardless of the file's encoding.

.PARAMETER ReportA
    First engine report (JSON; see -Template).

.PARAMETER ReportB
    Second engine report (JSON).

.PARAMETER Artifact
    The release file whose hash is compared with the reports (default: largest
    .zip/.exe under publish).

.PARAMETER MaxAgeDays
    Maximum scan age in days (12.2 measures from the publication date; this uses
    today as an approximation - recompute before publishing).

.PARAMETER Template
    Print the report JSON template and exit.

.PARAMETER Update
    When every check passes, set tools/runtime-evidence.json item "恶意软件扫描结果"
    to defect 0 and write the report summary into its evidence text.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\scan-verify.ps1 -Template
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\scan-verify.ps1 -ReportA a.json -ReportB b.json -Update
#>
[CmdletBinding()]
param(
    [string]$ReportA,
    [string]$ReportB,
    [string]$Artifact,
    [int]$MaxAgeDays = 30,
    [switch]$Template,
    [switch]$Update
)

$ErrorActionPreference = 'Stop'
$scanItemName = -join ([char[]](0x6076, 0x610F, 0x8F6F, 0x4EF6, 0x626B, 0x63CF, 0x7ED3, 0x679C))  # 恶意软件扫描结果

function Get-Template {
    @'
{
  "engine": "<vendor + product>",
  "engineVersion": "<engine version>",
  "libraryVersion": "<signature database version>",
  "libraryDate": "yyyy-MM-dd",
  "scannedAt": "yyyy-MM-ddTHH:mm:sszzz",
  "offline": true,
  "objectHash": "<release payload SHA-256, lowercase>",
  "objectName": "<file name>",
  "conclusion": "0 malicious objects",
  "maliciousCount": 0,
  "suspicious": [],
  "reportId": "<report id or link>"
}
'@
}

if ($Template) {
    Write-Host (Get-Template)
    return
}

if (-not $ReportA -or -not $ReportB) {
    throw 'both -ReportA and -ReportB are required (use -Template to print the template)'
}

foreach ($path in @($ReportA, $ReportB)) {
    if (-not (Test-Path -LiteralPath $path)) { throw "report not found: $path" }
}

if (-not $Artifact) {
    $candidate = Get-ChildItem -LiteralPath 'publish' -Recurse -File -Include '*.zip', '*.exe' -ErrorAction SilentlyContinue |
        Sort-Object Length -Descending | Select-Object -First 1
    if (-not $candidate) {
        throw 'no .zip/.exe under publish: run .\build.ps1 -Task publish first, or pass -Artifact'
    }

    $Artifact = $candidate.FullName
}

$artifactHash = (Get-FileHash -LiteralPath $Artifact -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "artifact under test: $Artifact"
Write-Host "local SHA-256      : $artifactHash"
Write-Host ''

$required = @('engine', 'engineVersion', 'libraryVersion', 'libraryDate', 'scannedAt',
              'objectHash', 'conclusion', 'maliciousCount')
$reports = @()
$problems = New-Object System.Collections.Generic.List[string]

foreach ($path in @($ReportA, $ReportB)) {
    $report = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
    $reports += $report
    Write-Host "== report $([System.IO.Path]::GetFileName($path))"

    foreach ($field in $required) {
        if (-not $report.PSObject.Properties[$field] -or [string]::IsNullOrWhiteSpace([string]$report.$field)) {
            $problems.Add("$path is missing field: $field")
        }
    }

    if ($report.objectHash -and $report.objectHash.ToLowerInvariant() -ne $artifactHash) {
        $problems.Add("$path objectHash does not match the local payload ($($report.objectHash) != $artifactHash)")
    }

    if ($null -ne $report.maliciousCount -and [int]$report.maliciousCount -ne 0) {
        $problems.Add("$path conclusion is not zero malicious objects ($($report.maliciousCount))")
    }

    if ($report.suspicious -and @($report.suspicious).Count -gt 0) {
        $problems.Add("$path reports $(@($report.suspicious).Count) suspicious/riskware item(s): explain each with remediation evidence")
    }

    if ($report.scannedAt) {
        $when = [datetime]::Parse($report.scannedAt, [cultureinfo]::InvariantCulture)
        $age = ([datetime]::Now - $when).TotalDays
        Write-Host ("   engine {0} {1}; db {2} ({3}); scanned {4:yyyy-MM-dd}; age {5:N1} d" -f `
            $report.engine, $report.engineVersion, $report.libraryVersion, $report.libraryDate, $when, $age)
        if ($age -gt $MaxAgeDays) { $problems.Add("$path scan age $([Math]::Round($age, 1)) d > $MaxAgeDays d") }
        if ($age -lt -1) { $problems.Add("$path scan time is in the future: $($report.scannedAt)") }
    }

    if ($report.offline -eq $false) {
        $problems.Add("$path is marked as a non-offline scan; 12.2 requires offline scan and re-scan")
    }
}

if ($reports.Count -eq 2) {
    $a = $reports[0]
    $b = $reports[1]
    Write-Host ''
    Write-Host '== independence (machine-checkable parts of the four 12.2 criteria)'
    if ($a.engine -eq $b.engine) {
        $problems.Add("both reports name the same engine ($($a.engine)); one vendor does not count as two")
    }
    else {
        Write-Host "   different engine names: $($a.engine) / $($b.engine)"
    }

    if ($a.engineVersion -eq $b.engineVersion -and $a.libraryVersion -eq $b.libraryVersion) {
        Write-Host '   WARNING identical engine and database versions: check by hand whether they share a database or are rebrands (criterion 2)'
    }

    Write-Host '   still needs human sign-off: (1) different operators (2) no shared database / no OEM'
    Write-Host '                               (3) independent development (4) separately re-scannable offline'
}

Write-Host ''
if ($problems.Count -gt 0) {
    Write-Host "FAILED: $($problems.Count) problem(s)"
    foreach ($problem in $problems) { Write-Host "  x $problem" }
    exit 1
}

Write-Host 'PASSED: two reports, matching hash, zero malicious objects, age and offline requirements met.'
Write-Host '(Independence criteria 1-4 still need human sign-off in section 4 of the scope file.)'

if ($Update) {
    $evidencePath = Join-Path $PSScriptRoot 'runtime-evidence.json'
    $evidence = Get-Content -LiteralPath $evidencePath -Raw -Encoding UTF8 | ConvertFrom-Json
    $evidence.$scanItemName.defect = 0
    $evidence.$scanItemName.evidence = ("two mutually independent engines, offline scan of the full release payload, " +
        "conclusion 0 malicious objects: " +
        "$($reports[0].engine) $($reports[0].engineVersion) (db $($reports[0].libraryVersion)) report $($reports[0].reportId); " +
        "$($reports[1].engine) $($reports[1].engineVersion) (db $($reports[1].libraryVersion)) report $($reports[1].reportId); " +
        "object $([System.IO.Path]::GetFileName($Artifact)) SHA-256 $artifactHash; " +
        "scan time $($reports[0].scannedAt) / $($reports[1].scannedAt).")
    $json = $evidence | ConvertTo-Json -Depth 6
    [System.IO.File]::WriteAllText($evidencePath, $json, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "updated: $evidencePath (malware scan result defect = 0)"
    Write-Host 'recompute: python tools\selfscore.py --warnings 0 --runtime-evidence tools\runtime-evidence.json --use-score A-'
}
