# 组装发行物：便携包目录 + 便携 zip + 安装包改名 + 标准文本 + 校验和。
# 版本号单一来源为安装器工程文件，避免多处手写版本号漂移。
# 只读用 publish\ 下已产出的东西，不重新编译；重复执行会整目录重建便携包。
$ErrorActionPreference = 'Stop'
# 从 PowerShell 7 派生调用 Windows PowerShell 5.1 时，继承的 PSModulePath 可能缺少 5.1 自带模块目录，
# 导致 Get-FileHash 等内置命令无法自动加载；进入主流程前补齐系统模块路径。
if ($PSVersionTable.PSEdition -eq 'Desktop') {
    $baseModulePath = Join-Path $PSHOME 'Modules'
    if (-not $env:PSModulePath.StartsWith($baseModulePath + ';', [System.StringComparison]::OrdinalIgnoreCase)) {
        $env:PSModulePath = $baseModulePath + ';' + $env:PSModulePath
    }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root    = Split-Path -Parent $PSScriptRoot
$versionSource = Join-Path $root 'src\Prt.Installer\Prt.Installer.csproj'
$versionMatch = Select-String -LiteralPath $versionSource -Pattern '<Version>([^<]+)</Version>' | Select-Object -First 1
if ($null -eq $versionMatch) { throw ('无法从安装器工程读取版本号：' + $versionSource) }
$version = $versionMatch.Matches[0].Groups[1].Value.Trim()
$portableDir = Join-Path $root ('publish\portable\DRT-Reader-' + $version)
$releaseDir  = Join-Path $root 'publish\release'

if (Test-Path -LiteralPath $portableDir) { Remove-Item -LiteralPath $portableDir -Recurse -Force }
New-Item -ItemType Directory -Path $portableDir | Out-Null
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

Copy-Item -LiteralPath (Join-Path $root 'publish\framework-dependent\阅读器') -Destination (Join-Path $portableDir 'App') -Recurse
[System.IO.Compression.ZipFile]::ExtractToDirectory(
    (Join-Path $root 'src\Prt.Installer\content\runtime.zip'), (Join-Path $portableDir 'runtime'))

$standardDir = Join-Path $portableDir 'standard'
New-Item -ItemType Directory -Path $standardDir | Out-Null
# 规范正文取自源码树的 standard\，不再依赖构建阶段另产出一份中文名副本。
Copy-Item -LiteralPath (Join-Path $root 'standard\DRT-标准.md') -Destination (Join-Path $standardDir 'DRT-标准-v6.2.md')
Copy-Item -LiteralPath (Join-Path $root 'standard\PSS标准.md')  -Destination (Join-Path $standardDir 'PSS标准-v3.0.md')
Copy-Item -LiteralPath (Join-Path $root 'standard\README.md')   -Destination $standardDir
Copy-Item -LiteralPath (Join-Path $root 'LICENSE.md') -Destination $portableDir
Copy-Item -LiteralPath (Join-Path $root 'README.md')  -Destination $portableDir

$readme = @"
DRT Reader $version 便携版
=======================

双击 Start DRT Reader.cmd 即可运行，不需要另装 .NET。
包里自带 .NET 8.0 运行时（runtime\ 目录），启动脚本只对本次进程指过去，不改系统环境。

第一次打开建议：
  1. 文件 → 打开示例文档（自带 sample.prt）
  2. 按 F1 打开内置教程（13 课）
  3. 想看更完整的写法：App\docs\教程-从零开始.md

目录说明：
  App\                    程序本体（唯一可双击的入口：App\Perisc.Safety.SafeGuard.exe）
  runtime\                随包 .NET 8.0 运行时
  standard\               两份正式规范（DRT v6.2 / PSS v3.0）
  App\docs\               使用指南、教程、标准对照表、部署文档等
  README.md               项目说明
  LICENSE.md              许可（DOCA 1.0）

注意：程序目录必须可写（设置、会话、授权都落在程序目录），请勿放到 Program Files 下运行。
卸载：直接删掉整个文件夹即可；本便携版不写注册表、不写 %APPDATA%。
"@
Set-Content -LiteralPath (Join-Path $portableDir '如何运行.txt') -Value $readme -Encoding UTF8

$start = @'
@echo off
setlocal
cd /d "%~dp0"
set "DOTNET_ROOT=%~dp0runtime"
set "DOTNET_HOST_PATH=%~dp0runtime\dotnet.exe"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"
start "" "%~dp0App\Perisc.Safety.SafeGuard.exe"
endlocal
'@
Set-Content -LiteralPath (Join-Path $portableDir 'Start DRT Reader.cmd') -Value $start -Encoding OEM

$zipPath = Join-Path $releaseDir ('DRT-Reader-' + $version + '-win-x64-portable.zip')
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $portableDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $true)

# 旧名发行物一律清掉，避免两种名字同时出现在 release 目录。
Get-ChildItem -LiteralPath $releaseDir -Filter 'PRT-*' -File | Remove-Item -Force
Copy-Item -LiteralPath (Join-Path $root 'publish\installer\DRT-Installer.exe') `
          -Destination (Join-Path $releaseDir ('DRT-Reader-' + $version + '-setup.exe')) -Force
# 发行附件名一律 ASCII：GitHub 会把附件名里的非 ASCII 字符抹掉（DRT-标准 → DRT-.-），
# 上传后的名字与校验和里的名字对不上。文档本身仍是中文，只有附件名换写法。
$docMap = @{
    'standard\DRT-标准.md'   = 'DRT-standard-v6.2.md'
    'standard\PSS标准.md'    = 'PSS-standard-v3.0.md'
    'docs\教程-从零开始.md'  = 'DRT-tutorial-from-scratch.md'
    'DRT-Free-Keys.md'       = 'DRT-Free-Keys.md'
}
foreach ($src in $docMap.Keys) {
    $from = Join-Path $root $src
    if (-not (Test-Path -LiteralPath $from)) { throw ('缺少发行文档：' + $src) }
    Copy-Item -LiteralPath $from -Destination (Join-Path $releaseDir $docMap[$src]) -Force
}
# 上一轮留下的中文名附件连同旧名一起清掉，发行目录只留本轮该有的文件。
Get-ChildItem -LiteralPath $releaseDir -File | Where-Object {
    $_.Name -like 'PRT-*' -or $_.Name -in @('DRT-标准-v6.2.md', 'PSS标准-v3.0.md', '从零开始写DRT.md')
} | Remove-Item -Force

$sums = foreach ($f in (Get-ChildItem -LiteralPath $releaseDir -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | Sort-Object Name)) {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLower(), $f.Name
}
# 校验和必须是 LF 行尾：GNU sha256sum / macOS shasum 都把 CR 当成文件名的一部分，
# CRLF 会让 ``sha256sum -c`` 报「格式不符」。这里显式写 LF，不用 Set-Content。
[IO.File]::WriteAllText((Join-Path $releaseDir 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))

Get-ChildItem -LiteralPath $releaseDir -File | ForEach-Object {
    '{0,-46} {1,12:N0}' -f $_.Name, $_.Length
}
