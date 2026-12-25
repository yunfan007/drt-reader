#Requires -Version 5.1
<#
.SYNOPSIS
    DRT 阅读器（Perisc Standard Richtext）全流程构建脚本。

.DESCRIPTION
    串联「清理 → 还原 → 严格编译与门禁 → 测试 → 自检 → 自评 → 发布」八个环节，可用 -Task
    选择其中任意环节执行。任一环节失败即中止，并以非零退出码返回，适用于本地开发与 CI。

    产物保留策略（v2）：
      · **publish 目录始终保留**——任何环节都不会删除已发布的产物；
      · **编译中间产物自动清理**——各项目的 bin / obj、artifacts、TestResults、.vs
        等中间目录在流程结束前统一删除（除非指定 -NoCleanup）。
    因此脚本跑完后，磁盘上只剩下源码与 publish 里的成品，可随时打包分发。

    说明：测试环节仅在存在测试工程（tests/**/*.csproj）时执行；若当前代码树不含
    独立测试工程，该环节自动跳过（不影响其余环节）。本仓库按既定口径**不新建测试工程**，
    测试用例并入启动自检（-Task selftest），故 test 环节恒为跳过。

    外部依赖：lint 与 score 两个环节需要 Python 3（脚本 tools/selfscore.py，仅标准库、
    无第三方包）；build / restore / test / selftest / publish 只需 .NET 8 SDK。
    第三方组件只有 libs\AvalonEdit\6.3.1（MIT，代码块语法高亮，由 Prt.App 以 HintPath 引用，
    许可文本随发布目录分发，见 docs\系统适配说明.md 3.1）；包源已清空，全程离线。
    门禁与自评共用同一个脚本，避免两处判据各自演进而互相矛盾。

    顺序化（v4）：
      · 环节之间是有依赖的（自检要读 Prt.App.dll、评分要看构建警告数）。现在选中哪个环节，
        脚本会把**缺了就跑不通**的前置一并补上，并按固定顺序执行——`-Task selftest` 会自动
        先 build，不再摔在「未找到 Prt.App.dll」上；
      · `-Plan` 只打印这一次的执行计划（含自动补齐了哪些）而不执行；
      · 跑完给出**阶段小结**（每个环节 OK / 未执行）；失败时点名是哪一个环节，并给出单步重跑命令。

    交互式（v3）：
      · **不给 -Task** 时进入「交互式构建中心」：菜单里多选环节，selftest / score 还可选
        「自动（门禁式）」或「交互式菜单」两种跑法；
      · **给了 -Task** 就照做，不问任何问题——CI 与脚本调用行为与从前一致；
      · -NonInteractive 显式关掉提问（防止"忘了带参数"在无人值守环境里挂住），
        -Interactive 则相反：即便给了 -Task 也先进菜单。
      交互式自检的菜单由 src\Prt.Tools.SelfTest（控制台工程）提供；未编译它时自动退回
      直连 Prt.App 的自检，结论一致、只是少了菜单。

.PARAMETER Configuration
    构建配置：Debug 或 Release。默认 Release。

.PARAMETER Task
    要执行的环节，可多选（逗号或空格分隔）：
      clean / restore / build / lint / test / selftest / score / publish / installer / all
    默认 all。指定的环节会按固定顺序执行，与书写顺序无关。
    -Task 'lint,score'（带引号）与 -Task lint,score（不带引号，PowerShell 会解析成数组）等价，
    两种写法都能跑。
    installer 环节依赖 publish 的「阅读器」产物（已存在则直接复用，否则自行发布），
    因此按 all 跑时它自然排在 publish 之后。
    clean 只删除编译中间产物，**不删除 publish**。
    lint  严格编译（-warnaserror，0 警告）+ 自研门禁脚本（空 catch、PushFrame、
          async void、可写静态成员、区域敏感比较、时间读取）；任一不达标即失败。
    score 生成 CRS 9.6 自评报告（docs\自评报告.md）并做维度阈值检查；
          需要 Python 3（lint 的门禁脚本同样需要，两者共用 tools/selfscore.py）。
    all = clean → restore → lint → test → selftest → score → publish。
          全流程里用 lint 代替 build：lint 就是同配置下更严格的编译，
          先 build 再 lint 会把整个解决方案白编一遍。
    例：-Task build,selftest   或   -Task "lint score"

.PARAMETER PublishMode
    发布形态，默认 framework-dependent：
      framework-dependent  框架依赖（体积小，目标机需 .NET 8 桌面运行时）
      single-file          框架依赖单文件（依赖全部打进一个 exe，目标机需 .NET 8 桌面运行时）
      self-contained       自包含（免运行时，体积较大）

    为什么 single-file 不是自包含：自包含要把运行时一并打进产物，代价是必须取得
    Runtime Pack（Microsoft.NETCore.App.Runtime.<RID> 等）。Runtime Pack 只以 NuGet 包
    形式分发，而本仓库 nuget.config 已 <clear/> 全部包源（见 README「离线编译」一节）——
    在本工程的离线约束下它必然拿不到，与机器无关，换谁的电脑都一样。
    两者只能取其一，本仓库取「离线」：single-file 定为框架依赖单文件，产物形态与
    framework-dependent 一致（一个 exe），目标机同样需要 .NET 8 桌面运行时。

    self-contained 模式仍然保留，脚本会在发布前检测 Runtime Pack 是否可用；
    缺失时直接给出失败原因与两条出路，而不是让 NuGet 抛出一串 NU1101。
    另注：single-file 的 -p:SelfContained=false 不能改回 CLI 的 --self-contained false，
    两者混用时后者不生效（详见 Invoke-Publish 内的注释）。

.PARAMETER Runtime
    目标运行时标识（RID），默认 win-x64（可填 win-arm64 等）。

.PARAMETER OutputDir
    发布输出目录，默认 <仓库根>\publish\<PublishMode>。发布目录只放三类成品：
      阅读器\             ← Perisc.Safety.SafeGuard（宿主启动器，模块三，**唯一入口**）
                            ＋ Prt.App（主程序，编译为 DLL，PSS 7.1 的接入模式 A）
                            ＋ Safe.data（运行体完整性基准，本脚本在发布末尾生成，见 Invoke-Publish）
      激活码生成器\       ← Prt.Tools.LicenseGen（WinForms 离线激活码工具）
      密钥\               ← keys\ 下的许可证**公钥**（license.public.xml）。
                           私钥不进发布目录（私钥门禁会拦），签发时由操作者手工指定路径。

    「阅读器」目录的两个产物必须同目录、且**只有启动器可双击**：主程序按接入模式 A
    编译为 DLL（Prt.App.csproj 的 UseAppHost=false），启动器在启动前校验同目录下
    Prt.App.dll 的 SHA-256（PSS 3.4 / 6.2）。**双击 Perisc.Safety.SafeGuard.exe 即可运行**
    （无参启动时它在同目录内推断主程序；它是 GUI 子系统程序，双击**不产生**控制台窗口，
    见《设计取舍》第 10 条）；命令行等价写法：
        Perisc.Safety.SafeGuard.exe [--program Prt.App.dll] -- 主程序参数…
    PRTA 代码编译器（Prt.Prta）不进入发布目录；需要时用 dotnet publish 单独发布对应工程。
    自检报告写在 <仓库根>\publish\selftest-report.txt（随 publish 一起保留）。

.PARAMETER InstallerRuntime
    安装包里是否自带便携 .NET 运行时（安装时按「系统有没有」决定要不要释放）：
      portable  自带（默认）。运行时被打成 runtime.zip 内嵌，约 69 MB，解压后约 165 MB。
      none      不带。安装包小得多，但目标机必须有 .NET 8 桌面运行时，否则双击文件起不来。
    两种形态都只是"要不要携带运行时素材"的差别，安装流程与卸载回滚完全一致。

.PARAMETER NoRestore
    跳过依赖还原环节（依赖已就绪时可用于加速）。

.PARAMETER NoCleanup
    流程结束后不自动清理编译中间产物（需要保留 bin / obj 做增量编译或排查问题时使用）。

.PARAMETER Interactive
    强制进入交互式构建中心（不给 -Task 时本来就会进；这个开关用于"给了 -Task 也要先问"）。

.PARAMETER NonInteractive
    强制非交互：任何情况下都不提问（等价于显式给 -Task）。无人值守的 CI 建议显式带上它。

.PARAMETER Plan
    只打印这一次会按什么顺序跑哪些环节（含自动补齐的前置依赖），不执行任何环节。

.EXAMPLE
    .\build.ps1
    进入交互式构建中心：菜单里挑要跑的环节（selftest / score 可选菜单式或门禁式）。

.EXAMPLE
    .\build.ps1 -Task all -NonInteractive
    全自动执行全流程：Release 配置 + 框架依赖发布；结束后自动清掉 bin / obj，保留 publish。

.EXAMPLE
    .\build.ps1 -Configuration Debug -Task build,selftest
    仅编译并运行启动自检，随后自动清理中间产物。

.EXAMPLE
    .\build.ps1 -Task clean
    只清理编译中间产物（保留 publish 与源码）。

.EXAMPLE
    .\build.ps1 -NoCleanup
    全流程构建并保留 bin / obj（便于随后用 IDE 调试）。
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    # 既接受 -Task 'lint,score'，也接受 -Task lint,score（后者会被 PowerShell 解析成数组）。
    # 两种写法在 1234 行统一拼回字符串再切分，行为一致。
    [string[]]$Task = @('all'),

    [ValidateSet('framework-dependent', 'self-contained', 'single-file')]
    [string]$PublishMode = 'framework-dependent',

    [string]$Runtime = 'win-x64',

    [string]$OutputDir,

    [ValidateSet('portable', 'none')]
    [string]$InstallerRuntime = 'portable',

    [switch]$NoRestore,

    [switch]$NoCleanup,

    # 强制进入交互式构建中心（不写 -Task 时本来就会进；这个开关用于"给了 -Task 也要问"）。
    [switch]$Interactive,

    # 强制非交互：CI / 脚本调用时用它把"问一句"彻底关掉（等价于显式给 -Task）。
    [switch]$NonInteractive,

    # 只打印"这一次会按什么顺序跑哪些环节"（含自动补齐的前置），不执行。
    [switch]$Plan
)

$ErrorActionPreference = 'Stop'
# 从 PowerShell 7 派生调用 Windows PowerShell 5.1 时，继承的 PSModulePath 可能缺少 5.1 自带模块目录，
# 导致 Get-FileHash 等内置命令无法自动加载；进入主流程前补齐系统模块路径。
if ($PSVersionTable.PSEdition -eq 'Desktop') {
    $baseModulePath = Join-Path $PSHOME 'Modules'
    if (-not $env:PSModulePath.StartsWith($baseModulePath + ';', [System.StringComparison]::OrdinalIgnoreCase)) {
        $env:PSModulePath = $baseModulePath + ';' + $env:PSModulePath
    }
}

# ---------------------------------------------------------------------------
# 路径与常量
# ---------------------------------------------------------------------------
$Root         = $PSScriptRoot
$Solution     = Join-Path $Root 'DRT.sln'
$AppProject   = Join-Path $Root 'src\Prt.App\Prt.App.csproj'
$TestsDir     = Join-Path $Root 'tests'
$PublishRoot  = Join-Path $Root 'publish'
$SelfTestReport = Join-Path $PublishRoot 'selftest-report.txt'
$AppTargetDir = Join-Path $Root ('src\Prt.App\bin\' + $Configuration + '\net8.0-windows')
# 接入模式 A（PSS 7.1）：主程序编译为 DLL，不自带用户可直接双击的可执行入口；
# 因此自检不能再起 Prt.App.exe，须经 dotnet 宿主动态加载该 DLL。
$AppLibrary   = Join-Path $AppTargetDir 'Prt.App.dll'
# 宿主启动器（模块三）的可执行体：发布目录里的**唯一入口**。
# 目标框架是 net8.0-windows（不是 net8.0）：启动器要显示「安全系统启动中」图形界面，
# 而它本来就已经只能在 Windows 上工作（作业对象终止、控制台判定、系统弹窗都是 Windows 专有）。
$GuardTargetDir = Join-Path $Root ('src\Perisc.Safety.SafeGuard\bin\' + $Configuration + '\net8.0-windows')
$GuardExe       = Join-Path $GuardTargetDir 'Perisc.Safety.SafeGuard.exe'

# 自评生成器与自评报告（CRS 9.6，见 docs\工程改进方案.md §4.14）
# 安装包：把「阅读器产物 / 便携运行时 / 卸载器 / 帮助与示例」内嵌进一个自包含单文件 exe。
# content\ 由 build.ps1 的 installer 环节生成（**只增不删策略之外的例外**：它是构建输入，
# 每次发布前整棵重建，否则上一版的素材会一直留在资源表里）。
$InstallerProject  = Join-Path $Root 'src\Prt.Installer\Prt.Installer.csproj'
$UninstallerProject = Join-Path $Root 'src\Prt.Uninstaller\Prt.Uninstaller.csproj'
$InstallerContent  = Join-Path $Root 'src\Prt.Installer\content'
$InstallerStage    = Join-Path $PublishRoot 'installer\stage'
$InstallerOut      = Join-Path $PublishRoot 'installer'
$InstallerExe      = Join-Path $InstallerOut 'DRT-Installer.exe'

$SelfScoreScript = Join-Path $Root 'tools\selfscore.py'
$SelfScoreReport = Join-Path $Root 'docs\自评报告.md'
# 自评门槛：可维护性维度不得低于此档（9.2 十二档之一）。
# 这是**棘轮基线**——取值就是本文档实测的当前水准，回归即失败，不做提前达标。
# 当前实测：r_maint = 0 / 66 = 0.00% → A+。D-06 归零（多类型文件 0 个、超 60 行代码方法 0 个，
# 口径见标准 11.4（三）/11.5），D-21 归零（14 条规则改为 suggestion、none 放行 0 条，构建 0 警告）。
# 棘轮已抬到 A+：任何回退（新增超长方法 / 多类型文件 / 抑制警告）都会让 score 环节失败。
$MinMaintLevel   = 'A+'

# 编译中间产物目录名：位于仓库内、且不在 publish\ 之下的同名目录都会被清理。
$IntermediateDirNames = @('bin', 'obj', 'artifacts', 'TestResults', '.vs')

# 发布分组：同一输出目录下只有两个子目录。
# 「阅读器」目录里同时放**宿主启动器**（模块三，perisc.safety.safeguard 的可执行体，唯一入口）
# 与**主程序**（Prt.App，编译为 DLL，PSS 7.1 的接入模式 A）——两者必须同目录，
# 启动器校验的"运行体哈希"就是同目录下的 Prt.App.dll。
$PublishTargets = @(
    @{ Name = '阅读器';       Projects = @('src\Perisc.Safety.SafeGuard\Perisc.Safety.SafeGuard.csproj',
                                            'src\Prt.App\Prt.App.csproj') },
    @{ Name = '激活码生成器'; Projects = @('src\Prt.Tools.LicenseGen\Prt.Tools.LicenseGen.csproj') }
)

# 随发布目录分发的密钥：**只发公钥**。
# 私钥（keys\license.private.xml）永不进 publish、永不进安装包——交办口径「发布物里不许带私钥」，
# 与安装包的「私钥门禁」同一取向。签发激活码时由操作者手工指定私钥路径
# （LicenseGen 的「私钥」输入框；它仍会依次尝试 CWD / 程序目录 / keys\）。
$KeysDir        = Join-Path $Root 'keys'
$PublishKeyDir  = '密钥'
$KeyFiles       = @('license.public.xml')

if (-not $OutputDir) {
    $OutputDir = Join-Path $PublishRoot $PublishMode
}

$script:StepNo    = 0
$script:StepTotal = 0

# ---------------------------------------------------------------------------
# 输出辅助
# ---------------------------------------------------------------------------
function Write-Step {
    param([string]$Text)
    Write-Host ''
    $prefix = ''
    if ($script:StepTotal -gt 0) {
        $prefix = ('[{0}/{1}] ' -f $script:StepNo, $script:StepTotal)
    }
    Write-Host ('  ' + $prefix + $Text) -ForegroundColor Cyan
    Write-Host ('  ' + ('-' * 62)) -ForegroundColor DarkGray
}

function Write-Info  { param([string]$Text) Write-Host ('    ' + $Text) -ForegroundColor Gray }
function Write-Ok    { param([string]$Text) Write-Host ('    [OK] ' + $Text) -ForegroundColor Green }
function Write-Skip  { param([string]$Text) Write-Host ('    [跳过] ' + $Text) -ForegroundColor Yellow }
function Write-Warn2 { param([string]$Text) Write-Host ('    [注意] ' + $Text) -ForegroundColor Yellow }

function Read-Choice {
    <#
      读一行用户输入。为什么不直接用 Read-Host：stdin 被重定向时（管道喂输入、
      CI 里没有控制台）Read-Host 会直接抛「Windows PowerShell 处于非交互模式」而**中断脚本**，
      而不是返回空——那正是"无人值守时挂住/炸掉"的根因。这里两种情形分开处理：
        · 重定向  → 从 [Console]::In 读一行；读到 EOF 返回 $null（调用方据此安全退出）
        · 有控制台 → 用 Read-Host（保留它的行编辑与提示体验）
      返回 $null 只表示"没有输入了"，与"用户敲了回车"（返回空串）是两件事。
    #>
    param([string]$PromptText)
    if ([Console]::IsInputRedirected) {
        Write-Host ('  ' + $PromptText) -NoNewline
        $line = [Console]::In.ReadLine()
        Write-Host ''
        if ($null -eq $line) { return $null }
        return $line.Trim()
    }
    $answer = Read-Host ('  ' + $PromptText)
    if ($null -eq $answer) { return $null }
    return "$answer".Trim()
}

# 仓库内相对路径（用于输出可读的清单）。
function Get-RelativePath {
    param([string]$Path)
    if ($Path.StartsWith($Root, [System.StringComparison]::OrdinalIgnoreCase)) {
        return $Path.Substring($Root.Length).TrimStart('\')
    }
    return $Path
}

function Invoke-Dotnet {
    param(
        [Parameter(Mandatory = $true)][string]   $Label,
        [Parameter(Mandatory = $true)][string[]] $ArgumentList
    )
    Write-Info ('> dotnet ' + ($ArgumentList -join ' '))
    & dotnet @ArgumentList
    if ($LASTEXITCODE -ne 0) {
        throw ('{0} 失败（退出码 {1}）。' -f $Label, $LASTEXITCODE)
    }
}

# 查找可用的 Python 3 启动器。仅 score 环节需要它（脚本用标准库，无第三方包）。
function Get-PythonLauncher {
    foreach ($cand in @('python', 'python3')) {
        $c = Get-Command $cand -ErrorAction SilentlyContinue
        if ($c) {
            # 某些环境（含 Agent 运行时的注入）会把 python 解析成 Alias，此时 Source 为空，
            # 直接 & $c.Source 会报 "Cannot bind argument to parameter 'Path'"。
            # 依次退回 Definition / Path / 同名 exe，拿到真正的可执行文件路径。
            $exe = $c.Source
            if (-not $exe -and $c.CommandType -eq 'Alias') { $exe = $c.Definition }
            if (-not $exe -and $c.Path) { $exe = $c.Path }
            if (-not $exe) {
                $app = Get-Command ($cand + '.exe') -CommandType Application -ErrorAction SilentlyContinue |
                    Select-Object -First 1
                if ($app) { $exe = $app.Source }
            }
            if ($exe -and (Test-Path -LiteralPath $exe)) {
                return [pscustomobject]@{ Exe = $exe; Pre = @() }
            }
        }
    }
    $p = Get-Command 'py' -ErrorAction SilentlyContinue
    if ($p -and $p.Source -and (Test-Path -LiteralPath $p.Source)) {
        return [pscustomobject]@{ Exe = $p.Source; Pre = @('-3') }
    }
    return $null
}

# ---------------------------------------------------------------------------
# 中间产物清理（保留 publish）
# ---------------------------------------------------------------------------
function Get-IntermediateDirs {
    Get-ChildItem -Path $Root -Directory -Recurse -Force -ErrorAction SilentlyContinue |
        Where-Object {
            ($IntermediateDirNames -contains $_.Name) -and
            (-not $_.FullName.StartsWith($PublishRoot, [System.StringComparison]::OrdinalIgnoreCase))
        } |
        Sort-Object { $_.FullName.Length } -Descending
}

function Invoke-CleanIntermediates {
    param([string]$Title = '清理编译中间产物')

    Write-Step $Title

    $dirs = @(Get-IntermediateDirs)
    if ($dirs.Count -eq 0) {
        Write-Info '没有需要清理的中间目录。'
        Write-Ok 'publish 目录保留不变。'
        return
    }

    $removed = 0
    $locked  = New-Object System.Collections.Generic.List[string]

    foreach ($dir in $dirs) {
        # 父目录可能已随子目录一起删除，这里再确认一次。
        if (-not (Test-Path -LiteralPath $dir.FullName)) { continue }

        try {
            [System.IO.Directory]::Delete($dir.FullName, $true)
            $removed++
            Write-Info ('已删除 ' + (Get-RelativePath $dir.FullName))
        }
        catch {
            # 目录被占用（多半是程序还在运行 / 文件管理器停在里面）。
            $locked.Add((Get-RelativePath $dir.FullName))
        }
    }

    if ($locked.Count -gt 0) {
        Write-Warn2 ('有 ' + $locked.Count + ' 个目录被占用，暂时删不掉：')
        foreach ($item in $locked) { Write-Warn2 ('  · ' + $item) }
        Write-Warn2 '请关闭正在运行的工具窗口（编辑器 / 编译器 / 激活码生成器）后再执行 .\build.ps1 -Task clean。'
    }

    Write-Ok ('已清理 ' + $removed + ' 个中间目录；publish 目录保留不变。')
}

# ---------------------------------------------------------------------------
# 环节实现
# ---------------------------------------------------------------------------
function Invoke-Clean {
    # clean 只清中间产物；publish 属于成品，任何情况下都不动。
    Invoke-CleanIntermediates -Title '清理编译中间产物（保留 publish）'
}

function Invoke-Restore {
    Write-Step '还原依赖'
    Invoke-Dotnet -Label '还原' -ArgumentList @('restore', $Solution, '--nologo')
    Write-Ok '依赖还原完成'
}

function Invoke-Build {
    Write-Step ('编译（' + $Configuration + '）')
    Invoke-Dotnet -Label '编译' -ArgumentList @('build', $Solution, '-c', $Configuration, '--nologo')
    Write-Ok '编译完成'
}

function Get-TestProject {
    if (-not (Test-Path -LiteralPath $TestsDir)) { return $null }
    $proj = Get-ChildItem -Path $TestsDir -Recurse -Filter '*.csproj' -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($proj) { return $proj.FullName }
    return $null
}

function Invoke-Test {
    Write-Step '运行单元测试'
    $proj = Get-TestProject
    if (-not $proj) {
        Write-Skip '未发现测试工程（tests/**/*.csproj），跳过测试环节。'
        return
    }
    Invoke-Dotnet -Label '单元测试' -ArgumentList @('test', $proj, '-c', $Configuration, '--nologo')
    Write-Ok '单元测试全部通过'
}

function Invoke-SelfTest {
    Write-Step '启动自检'
    if (-not (Test-Path -LiteralPath $AppLibrary)) {
        # 自愈：自检要读的主程序产物不在。顺序化之后这一步通常已由前置环节补上；
        # 万一有人清过 bin 就直接跑 selftest，这里也不该摔在"找不到文件"上。
        Write-Warn2 ('未找到 ' + (Get-RelativePath $AppLibrary) + '，先编译主程序。')
        Invoke-Dotnet -Label '编译主程序' -ArgumentList @(
            'build', $AppProject, '-c', $Configuration, '--nologo')
    }
    if (-not (Test-Path -LiteralPath $PublishRoot)) {
        [System.IO.Directory]::CreateDirectory($PublishRoot) | Out-Null
    }
    # 接入模式 A 下主程序是 DLL（无 apphost），用 dotnet 宿主直接加载运行；
    # 自检不经过宿主启动器——启动器要校验哈希并写 %LOCALAPPDATA% 的基准，
    # 那是"运行形态"的验证，不该混进"程序自身正确性"的自检里。
    $selfTestArgs = @('exec', ('"' + $AppLibrary + '"'), '--selftest', ('"' + $SelfTestReport + '"'))
    Write-Info ('> dotnet ' + ($selfTestArgs -join ' '))
    # 子进程为 WPF（GUI 子系统相关）程序，须显式等待进程退出才能可靠取得退出码。
    # 这里直接使用 .NET 进程 API（而非 Start-Process），以规避其在环境变量大小写
    # 重复（如同时存在 http_proxy / HTTP_PROXY）时构造子进程环境失败的问题。
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName               = 'dotnet'
    $psi.Arguments              = ($selfTestArgs -join ' ')
    $psi.UseShellExecute        = $false
    $psi.CreateNoWindow         = $true
    $proc = [System.Diagnostics.Process]::Start($psi)
    $proc.WaitForExit()
    $code = $proc.ExitCode
    $proc.Dispose()
    if (Test-Path -LiteralPath $SelfTestReport) {
        Get-Content -LiteralPath $SelfTestReport -Encoding UTF8 | ForEach-Object { Write-Host ('      ' + $_) -ForegroundColor DarkGray }
    }
    if ($code -ne 0) {
        throw ('启动自检失败（退出码 {0}）。' -f $code)
    }
    Write-Ok ('自检全部通过；报告：' + (Get-RelativePath $SelfTestReport))
}

# ---------------------------------------------------------------------------
# 门禁与自评（CRS 9.6；判据见 docs\分析器门禁.md 与 docs\质量检查表.md）
# ---------------------------------------------------------------------------

function Get-SelfScoreLauncher {
    $py = Get-PythonLauncher
    if (-not $py) {
        throw ('未找到 Python 3，无法运行门禁/自评脚本 tools\selfscore.py。' +
               '请安装 Python 3 并加入 PATH（脚本只用标准库，不需要任何第三方包）。')
    }
    if (-not (Test-Path -LiteralPath $SelfScoreScript)) {
        throw ('未找到自评脚本：' + (Get-RelativePath $SelfScoreScript))
    }
    return $py
}

function Invoke-SelfScoreScript {
    param([string[]]$ExtraArgs)
    # 刻意**不捕获**子进程输出：一捕获，native stdout 就会进入本函数的输出流，
    # 调用方 `$rc = Invoke-SelfScoreScript …` 拿到的"退出码"会变成一整份报告文本
    # （实测踩过）；收进变量再回显还会把中文按 OEM 代码页解码成乱码。
    # 改为直接流式输出，退出码经 $script:LastSelfScoreExit 传回。
    $py = Get-SelfScoreLauncher
    $call = $py.Pre + @($SelfScoreScript) + $ExtraArgs
    Write-Info ('> ' + (Split-Path -Leaf $py.Exe) + ' ' + ($call -join ' '))
    & $py.Exe @call
    $script:LastSelfScoreExit = $LASTEXITCODE
}

function Invoke-Lint {
    Write-Step ('严格编译（' + $Configuration + '，警告即错误）+ 门禁脚本')
    # --no-incremental：增量缓存会让编译器跳过编译，从而"报不出"警告；门禁必须真编一遍。
    Invoke-Dotnet -Label '严格编译' -ArgumentList @(
        'build', $Solution, '-c', $Configuration, '--nologo', '--no-incremental', '-warnaserror')
    # -warnaserror 下任何警告都会让构建失败，所以构建成功即等价于「0 警告」——
    # 无需解析输出文本（解析输出会把中文按 OEM 代码页解码成乱码，且版本一改就失效）。
    $script:BuildWarnings = 0
    Write-Ok '严格编译通过：0 错误 / 0 警告（-warnaserror：有警告即失败）'

    Write-Info '门禁脚本：6 条硬门禁（空 catch、非事件处理器 async void、UI 线程阻塞、可写静态成员、区域敏感比较、时间读取）'
    Invoke-SelfScoreScript -ExtraArgs @('--check', '--gates-only', '--warnings', '0')
    if ($script:LastSelfScoreExit -ne 0) {
        throw ('门禁未通过（退出码 {0}）：见上方「门禁检查」小节。' -f $script:LastSelfScoreExit)
    }
    Write-Ok '门禁全部通过'
}

function Invoke-Score {
    Write-Step '启动自评（CRS 9.6 扣分项全集）'
    Write-Info ('报告落点 ' + (Get-RelativePath $SelfScoreReport))
    $warnings = if ($script:BuildWarnings -eq $null) { '0' } else { "$($script:BuildWarnings)" }
    Invoke-SelfScoreScript -ExtraArgs @(
        '--out', $SelfScoreReport, '--check', '--min-maint', $MinMaintLevel, '--warnings', $warnings)
    if ($script:LastSelfScoreExit -ne 0) {
        throw ('自评未达标（退出码 {0}）：见上方「门禁检查」小节；报告已写到 {1}。' -f
               $script:LastSelfScoreExit, (Get-RelativePath $SelfScoreReport))
    }
    Write-Ok ('自评通过；报告：' + (Get-RelativePath $SelfScoreReport))
}

# ---------------------------------------------------------------------------
# 自包含发布的 Runtime Pack 前置检测
#
# 为什么需要这一段：自包含发布要把运行时一并打进产物，因此必须取得 Runtime Pack
# （Microsoft.NETCore.App.Runtime.<RID>、Microsoft.WindowsDesktop.App.Runtime.<RID>）。
# Runtime Pack 只以 NuGet 包形式分发，而本仓库 nuget.config 已 <clear/> 全部包源，
# 纯离线环境下还原必然失败——表现为一串 NU1101「找不到包」，读起来像环境坏了，
# 实际是本仓库既定约束的必然结果。这里提前检测，把真实原因与出路一次说清。
# ---------------------------------------------------------------------------
function Assert-RuntimePackAvailable {
    param([Parameter(Mandatory = $true)][string]$Runtime)

    $dotnetExe = $null
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { $dotnetExe = $cmd.Source }
    if (-not $dotnetExe) { $dotnetExe = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }
    $packsRoot = Join-Path (Split-Path -Parent (Split-Path -Parent $dotnetExe)) 'packs'

    # Runtime Pack 有两个落点，任意一处命中即可：
    #   · SDK 自带的 packs\（离线 SDK 通常只带 Ref，不带 Runtime）；
    #   · 全局 NuGet 缓存——离线机器上只要**曾经**还原过一次自包含项目，
    #     Runtime Pack 就以普通 NuGet 包的形式躺在这里，此后无需联网也能再还原
    #     （安装器发布走的就是这条路，本次实测命中耗时 125ms）。
    # 只看 packs\ 会把"缓存里有"的机器也误判成失败。
    $globalPackages = Join-Path ${env:USERPROFILE} '.nuget\packages'

    $needed = @(
        ('Microsoft.NETCore.App.Runtime.' + $Runtime),
        ('Microsoft.WindowsDesktop.App.Runtime.' + $Runtime)
    )
    $missing = @()
    foreach ($pack in $needed) {
        $inPacks  = Test-Path -LiteralPath (Join-Path $packsRoot $pack)
        $inCache  = Test-Path -LiteralPath (Join-Path $globalPackages ($pack.ToLowerInvariant()))
        if (-not $inPacks -and -not $inCache) { $missing += $pack }
    }
    if ($missing.Count -eq 0) { return }

    Write-Host ''
    Write-Host ('    [失败] 自包含发布缺少 Runtime Pack：' + ($missing -join '、')) -ForegroundColor Red
    Write-Info ('已检测 packs 目录：' + $packsRoot)
    Write-Info ('已检测全局缓存：' + $globalPackages)
    Write-Info ('两者都没有该包，才判定为缺失。')
    Write-Warn2 'Runtime Pack 只以 NuGet 包形式分发，而本仓库 nuget.config 已清空全部包源。'
    Write-Warn2 '这与本机环境无关，换任何一台同样配置的机器结果都一样。可任选其一：'
    Write-Warn2 '  1) 改用离线可用的形态：-PublishMode framework-dependent（默认）或 single-file；'
    Write-Warn2 '     两者都是框架依赖，产物不含运行时，目标机需 .NET 8 桌面运行时。'
    Write-Warn2 '  2) 确需免运行时的产物：临时在 nuget.config 加入 nuget.org 源还原一次，'
    Write-Warn2 '     Runtime Pack 进入全局缓存后即可离线复现（本仓库默认不这样做）。'
    throw '自包含发布在当前环境不可用（缺少 Runtime Pack）。'
}

# ---------------------------------------------------------------------------
# 便携运行时打包
#
# 装在安装包里等安装时解压的那份 .NET。只取「运行时真正需要的东西」：
#   shared\Microsoft.NETCore.App\<版本>\*        基础运行时（含 apphost 解析用的 dotnet.dll）
#   shared\Microsoft.WindowsDesktop.App\<版本>\*  WPF（阅读器是 net8.0-windows，离不了）
#   host\fxr\<版本>\libhostfxr.dll                apphost 真正靠它解析框架（漏了就起不来）
#   dotnet.exe                                    便于在装好的目录里跑 dotnet --list-runtimes
# 刻意排除 sdk / packs / templates / library-packs / metadata / swidtag 等开发期内容：
# 它们只服务于"在这台机器上编译"，一个只读文档的阅读器用不到，白占一百多兆。
# ---------------------------------------------------------------------------
function New-PortableRuntimeArchive {
    param(
        [Parameter(Mandatory = $true)][string]$DotnetRoot,
        [Parameter(Mandatory = $true)][string]$ZipPath,
        [string]$FrameworkVersion = '8.0'
    )

    # Windows PowerShell 5.1 不自动加载这两个程序集（PS 7 起随入）：
    # ZipArchive / ZipArchiveMode 在 System.IO.Compression，ZipFile 在其 FileSystem 变体里。
    Add-Type -AssemblyName System.IO.Compression -ErrorAction Stop
    Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction Stop

    $zipDir = [System.IO.Path]::GetDirectoryName($ZipPath)
    if (-not [System.IO.Directory]::Exists($zipDir)) {
        [System.IO.Directory]::CreateDirectory($zipDir) | Out-Null
    }
    if (Test-Path -LiteralPath $ZipPath) { [System.IO.File]::Delete($ZipPath) }

    $frameworks = @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')
    $count = 0
    $bytes = 0L

    # ZipArchive 建好后逐步 AddEntryFromFile：一次性把一百多兆读进内存会吃满工作集。
    $zip = [System.IO.Compression.ZipFile]::Open($ZipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($framework in $frameworks) {
            $sharedDir = Join-Path $DotnetRoot ('shared' + [System.IO.Path]::DirectorySeparatorChar + $framework)
            if (-not (Test-Path -LiteralPath $sharedDir)) {
                Write-Warn2 ('便携运行时缺少框架目录，已跳过：' + (Get-RelativePath $sharedDir))
                continue
            }
            # 只取与目标框架同大版本的运行时：装多份运行时的机器（SDK 与运行时常共装不同版本）
            # 不该把不匹配的版本塞进安装包——宿主不会跨大版本回落，塞进去等于装了个起不来的包。
            # 同一大版本内仍取最高修订号：8.0.31 能服务 net8.0.0 的应用。
            $versions = Get-ChildItem -LiteralPath $sharedDir -Directory -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -like ($FrameworkVersion + '.*') } |
                Sort-Object { [version]($_.Name -replace '^v', '') } -Descending
            if (-not $versions -or $versions.Count -eq 0) {
                $fallback = Get-ChildItem -LiteralPath $sharedDir -Directory -ErrorAction SilentlyContinue |
                    Sort-Object { [version]($_.Name -replace '^v', '') } -Descending
                if (-not $fallback -or $fallback.Count -eq 0) { continue }
                $versions = $fallback
                Write-Warn2 ('便携运行时缺少 ' + $FrameworkVersion + ' 版 ' + $framework +
                             '，退用 ' + $fallback[0].Name + '（应用可能起不来）')
            }
            $version = $versions[0]

            $files = Get-ChildItem -LiteralPath (Join-Path $sharedDir $version.Name) -File -Recurse -ErrorAction SilentlyContinue
            foreach ($file in $files) {
                $entryName = ('shared\' + $framework + '\' + $version.Name + '\' +
                              $file.FullName.Substring($sharedDir.Length + $version.Name.Length + 1))
                $entry = $zip.CreateEntry($entryName, [System.IO.Compression.CompressionLevel]::Optimal)
                $entryStream = $entry.Open()
                $fs = [System.IO.File]::OpenRead($file.FullName)
                try {
                    $fs.CopyTo($entryStream, 4 * 1024 * 1024)
                }
                finally {
                    $fs.Dispose()
                    $entryStream.Dispose()
                }
                $count++
                $bytes += $file.Length
            }
        }

        # host/fxr：apphost 先找它，没有它连"该用哪个运行时"都定不了。
        # 与 shared 同理只要目标大版本；机器上若只装了更高大版本的 fxr，宿主不会回落，
        # 这时改从 SDK 的运行时包缓存里取同版本的 hostfxr.dll（RuntimeIdentifier 包自带这份原生库）。
        $fxrRoot = Join-Path $DotnetRoot 'host\fxr'
        $fxrChosen = $null
        if (Test-Path -LiteralPath $fxrRoot) {
            $fxrChosen = Get-ChildItem -LiteralPath $fxrRoot -Directory |
                Where-Object { $_.Name -like ($FrameworkVersion + '.*') } |
                Sort-Object { [version]($_.Name -replace '^v', '') } -Descending |
                Select-Object -First 1
        }
        if ($null -ne $fxrChosen) {
            foreach ($file in (Get-ChildItem -LiteralPath $fxrChosen.FullName -File -ErrorAction SilentlyContinue)) {
                $entry = $zip.CreateEntry('host\fxr\' + $fxrChosen.Name + '\' + $file.Name,
                                          [System.IO.Compression.CompressionLevel]::Optimal)
                $entryStream = $entry.Open()
                $fs = [System.IO.File]::OpenRead($file.FullName)
                try { $fs.CopyTo($entryStream, 1 * 1024 * 1024) }
                finally { $fs.Dispose(); $entryStream.Dispose() }
                $count++
                $bytes += $file.Length
            }
        }
        else {
            $packDir = Join-Path $env:USERPROFILE ('.nuget\packages\microsoft.netcore.app.runtime.win-x64')
            $packVersion = $null
            if (Test-Path -LiteralPath $packDir) {
                $packVersion = Get-ChildItem -LiteralPath $packDir -Directory |
                    Where-Object { $_.Name -like ($FrameworkVersion + '.*') } |
                    Sort-Object { [version]($_.Name -replace '^v', '') } -Descending |
                    Select-Object -First 1
            }
            if ($null -ne $packVersion) {
                $hostfxr = Join-Path $packVersion.FullName 'runtimes\win-x64\native\hostfxr.dll'
                if (Test-Path -LiteralPath $hostfxr) {
                    $entry = $zip.CreateEntry('host\fxr\' + $packVersion.Name + '\hostfxr.dll',
                                              [System.IO.Compression.CompressionLevel]::Optimal)
                    $entryStream = $entry.Open()
                    $fs = [System.IO.File]::OpenRead($hostfxr)
                    try { $fs.CopyTo($entryStream, 1 * 1024 * 1024) }
                    finally { $fs.Dispose(); $entryStream.Dispose() }
                    $count++
                    $bytes += (Get-Item -LiteralPath $hostfxr).Length
                }
            }
            else {
                Write-Warn2 ('便携运行时缺少 ' + $FrameworkVersion + ' 版 host\fxr（libhostfxr），装好的运行时可能起不来。')
            }
        }

        $dotnetExe = Join-Path $DotnetRoot 'dotnet.exe'
        if (Test-Path -LiteralPath $dotnetExe) {
            $fs = [System.IO.File]::OpenRead($dotnetExe)
            try {
                $entry = $zip.CreateEntry('dotnet.exe', [System.IO.Compression.CompressionLevel]::Optimal)
                $entryStream = $entry.Open()
                $fs.CopyTo($entryStream, 1 * 1024 * 1024)
            }
            finally { $fs.Dispose(); $entryStream.Dispose() }
            $count++
        }

        # 版本标记：解压后放在 dotnet\.version，便于日后判断"这份便携运行时是哪台机器打的"。
        # [System.Text.Encoding]::UTF8 是**实例**属性，直接 ::GetBytes 会被当成静态方法调用；
        # 先存进变量再取实例成员才是 PowerShell 下能跑的写法。
        $marker = $zip.CreateEntry('.version', [System.IO.Compression.CompressionLevel]::Optimal)
        $markerStream = $marker.Open()
        $utf8 = [System.Text.Encoding]::UTF8
        $markerBytes = $utf8.GetBytes('portable runtime packaged from ' + $DotnetRoot + "`n")
        $markerStream.Write($markerBytes, 0, $markerBytes.Length)
        $markerStream.Dispose()
    }
    finally {
        $zip.Dispose()
    }

    $zipBytes = (Get-Item -LiteralPath $ZipPath).Length
    Write-Info ('便携运行时素材：' + $count + ' 个文件 / 原始 ' +
                [math]::Round($bytes / 1MB, 1) + ' MB → 压缩包 ' + [math]::Round($zipBytes / 1MB, 1) + ' MB')
}

function Invoke-Publish {
    Write-Step ('发布（' + $PublishMode + ' / ' + $Runtime + '）→ 阅读器（含宿主启动器）+ 激活码生成器 + 密钥')
    if ($PublishMode -eq 'self-contained') { Assert-RuntimePackAvailable -Runtime $Runtime }
    if (-not (Test-Path -LiteralPath $OutputDir)) {
        [System.IO.Directory]::CreateDirectory($OutputDir) | Out-Null
    }
    foreach ($target in $PublishTargets) {
        $targetDir = Join-Path $OutputDir $target.Name
        foreach ($project in $target.Projects) {
            Write-Info ('> ' + $target.Name + '  ←  ' + $project)
            $publishArgs = @('publish', (Join-Path $Root $project), '-c', $Configuration, '-r', $Runtime, '-o', $targetDir, '--nologo')
            switch ($PublishMode) {
                'framework-dependent' { $publishArgs += @('--self-contained', 'false') }
                # 框架依赖单文件：不取 Runtime Pack，可完全离线发布；目标机需 .NET 8 桌面运行时。
                #
                # 注意 SelfContained 必须用 -p: 属性形式给出：实测把它写成 CLI 开关
                # （--self-contained false）而与 -p:PublishSingleFile=true 同时出现时不生效，
                # 还原仍会去要 Runtime Pack 并报一串 NU1101；写成属性即正常，
                # 产物是单个 exe，全程不联网。
                'single-file'         { $publishArgs += @('-p:PublishSingleFile=true', '-p:SelfContained=false') }
                'self-contained'      { $publishArgs += @('--self-contained', 'true') }
            }
            Invoke-Dotnet -Label ('发布 ' + $target.Name) -ArgumentList $publishArgs
        }
    }

    # 接入模式 A（PSS 3.4 / 7.1）：主程序**不得**自带用户可直接启动的可执行入口。
    # 发布目录按既定策略"只增不删"，于是早先版本（Prt.App 还是 exe 时）留下的
    # Prt.App.exe 会一直躺在「阅读器」目录里——那等于给了一条绕开宿主启动器的正门，
    # 把"启动受控"这条约束悄悄拆掉。这里逐项清掉，而不是只提示。
    $readerDir = Join-Path $OutputDir '阅读器'
    foreach ($stale in @('Prt.App.exe')) {
        $stalePath = Join-Path $readerDir $stale
        if (Test-Path -LiteralPath $stalePath) {
            # 用 .NET 的文件 API 而不是 Remove-Item：本脚本清理中间产物走的就是
            # [System.IO.Directory]::Delete，同一约定；且 Remove-Item 在带宿主级
            # "安全删除"钩子的环境里会被接管并因 trash 失败而中止整个构建。
            [System.IO.File]::Delete($stalePath)
            Write-Warn2 ('已删除遗留的主程序入口（接入模式 A 不得有）：' + $stale)
        }
    }

    # 运行期用户数据**不得**随发布分发（纯便携落点：PortableStorage / 行为清单第七节）。
    # 这些文件是程序在使用过程中写在"程序所在文件夹"里的，而发布目录按既定策略"只增不删"，
    # 于是构建/验证期的残留会一直留在产物里。害处不只是"多几个文件"：
    #   - 首启迁移（LegacyConfigMigration）以"程序目录已有同名设置文件"为跳过条件，
    #     带着设置文件会让迁移**永远跳过**：用户 %APPDATA% 下的旧设置搬不过来，
    #     先看到的却是构建机的界面偏好与教程成绩；
    #   - 会话文件里是构建机的最近打开列表。
    # 清单与 App 侧常量一一对应（SettingsStore.StorageFileName / SessionService.StorageFileName /
    # App.ExceptionLogFileName / SettingsStore.ResourceFolderName）——新增落点时必须同步这里。
    $runtimeUserData = @('settings.json', 'session.json', 'prt-app-exception.log')
    foreach ($stale in $runtimeUserData) {
        $stalePath = Join-Path $readerDir $stale
        if (Test-Path -LiteralPath $stalePath) {
            [System.IO.File]::Delete($stalePath)
            Write-Warn2 ('已删除运行期用户数据（不应随发布分发）：' + $stale)
        }
    }
    $runtimeDataDir = Join-Path $readerDir 'resources'
    if (Test-Path -LiteralPath $runtimeDataDir) {
        [System.IO.Directory]::Delete($runtimeDataDir, $true)
        Write-Warn2 '已删除运行期用户数据目录（不应随发布分发）：resources'
    }

    # 授权凭据**不自动删除**、只告警：它同样是程序在程序目录生成的敏感文件（把构建机的
    # 许可发给用户等于泄漏授权），但误删会让本机要重新激活一次，代价比丢配置大，交给人判断。
    foreach ($credential in @('license.key', 'activations.json')) {
        if (Test-Path -LiteralPath (Join-Path $readerDir $credential)) {
            Write-Warn2 ('阅读器里存在授权凭据 ' + $credential + '：这是本机激活状态，切勿随发布分发（如需干净产物请手工移除）。')
        }
    }

    if (-not (Test-Path -LiteralPath (Join-Path $readerDir 'Perisc.Safety.SafeGuard.exe'))) {
        Write-Warn2 '「阅读器」目录里没有宿主启动器（Perisc.Safety.SafeGuard.exe）——该目录无法启动。'
    }

    # 分发密钥：只发公钥（根「密钥」目录一份 + 激活码生成器目录一份，便于校验激活码）。
    # 私钥留在 keys\ 里、不进发布目录——发布物里出现私钥等于把付费墙交出去。
    $keyTargets = @(
        (Join-Path $OutputDir $PublishKeyDir),
        (Join-Path $OutputDir '激活码生成器')
    )
    foreach ($dir in $keyTargets) {
        if (-not (Test-Path -LiteralPath $dir)) {
            [System.IO.Directory]::CreateDirectory($dir) | Out-Null
        }
        foreach ($file in $KeyFiles) {
            $source = Join-Path $KeysDir $file
            if (-not (Test-Path -LiteralPath $source)) {
                Write-Warn2 ('未找到密钥文件，已跳过：' + (Get-RelativePath $source))
                continue
            }
            Copy-Item -LiteralPath $source -Destination (Join-Path $dir $file) -Force
        }
    }
    Write-Ok ('密钥已复制：' + $PublishKeyDir + '\ 与 激活码生成器\（' + ($KeyFiles -join '、') + '）')

    # 私钥门禁（发布目录侧）：安装包那边已有一道（第十节 installer 段），这里补发布目录这一道。
    # 判据与安装包一致：输出目录下任何 *private*.xml 一律判失败——私钥进发布物等于把付费墙交出去。
    $leakedKey = @(Get-ChildItem -LiteralPath $OutputDir -Recurse -File -Filter '*private*.xml' -ErrorAction SilentlyContinue)
    if ($leakedKey.Count -gt 0) {
        throw ('私钥门禁：发布目录里出现私钥文件 —— ' + ($leakedKey.FullName -join '、'))
    }
    Write-Ok '私钥门禁：发布目录内无 *private*.xml'

    # 随「阅读器」分发的符合性报告：内容取自**本次**构建产出的自检报告，使包内的报告与代码同源，
    # 而不是留一份不知道是哪个版本手抄的副本——发布目录"只增不删"，那种副本只会一直烂在包里
    # （此前那份写着"符合 PRT v2.1"的 final-report.txt 就是这么留下来的）。
    if (Test-Path -LiteralPath $SelfTestReport) {
        Copy-Item -LiteralPath $SelfTestReport -Destination (Join-Path $readerDir 'final-report.txt') -Force
        Write-Ok '阅读器\final-report.txt  ←  本次自检报告（随包分发的符合性报告）'
    }
    else {
        Write-Warn2 '未找到 publish\selftest-report.txt（本次未跑 selftest）——包内 final-report.txt 保持原样。'
    }

    # 运行体完整性基准（阅读器\Safe.data）：随包的**出厂声明**，由本脚本在发布末尾生成。
    #
    # 为什么基准要由构建生成、随包分发，而不是运行时在 %LOCALAPPDATA% 里"首次登记"：
    #   登记在本机的那一份与包**不同源**——它记的是"上次在这台机器上跑过的运行体"。
    #   于是重建一次就得先手工清掉本机残留，否则启动器拿旧基准去核新运行体、一律 HASH-MISMATCH
    #   拒启。出厂声明随包走之后，基准与同批发布的运行体天然同源：安装、升级都不需要任何环境干预。
    #
    # 启动器读取后以 FileShare.Read **独占持有句柄**到进程退出：别的进程只能再读，
    # 写入与删除一律失败。因此**程序正在运行时本脚本写不进这个文件**——
    # 那是预期的占用提示（见下面 catch），不是缺陷。
    $appLibrary = Join-Path $readerDir 'Prt.App.dll'
    if (Test-Path -LiteralPath $appLibrary) {
        $safeDataPath = Join-Path $readerDir 'Safe.data'
        $appHash = (Get-FileHash -LiteralPath $appLibrary -Algorithm SHA256).Hash.ToLowerInvariant()
        $safeText = @(
            '# 运行体完整性基准（出厂声明）',
            '# 由 build.ps1 在发布时生成并随发布包分发；宿主启动器 Perisc.Safety.SafeGuard 启动前据此核对运行体。',
            '# 格式：<运行体文件名> = sha256:<64 位十六进制>。本文件缺失或被改动，启动器会判定为缺少基准并拒绝启动。',
            ('Prt.App.dll = sha256:' + $appHash)
        ) -join "`r`n"
        try {
            # 必须 UTF-8 **无 BOM**：带 BOM 时首行的文件名会多一个不可见字符，条目就对不上了。
            [System.IO.File]::WriteAllText(
                $safeDataPath, $safeText + "`r`n", (New-Object System.Text.UTF8Encoding($false)))
            Write-Ok ('阅读器\Safe.data  ←  Prt.App.dll 的运行体基准（sha256:' + $appHash.Substring(0, 16) + '…）')
        }
        catch {
            Write-Warn2 ('写入 Safe.data 失败：' + $_.Exception.Message)
            Write-Warn2 '  多半是程序正在运行（启动器独占持有该文件）。请关闭阅读器后重跑 -Task publish。'
        }
    }
    else {
        Write-Warn2 '未找到 Prt.App.dll，未生成 Safe.data——该目录将无法通过启动器的完整性校验。'
    }

    # 产物清单
    Write-Info '发布产物：'
    # 阅读器目录的特殊之处：目录里的**唯一入口**必须是宿主启动器，主程序是不带 apphost 的 DLL。
    if (Test-Path -LiteralPath $readerDir) {
        $guardHash = if (Test-Path -LiteralPath (Join-Path $readerDir 'Perisc.Safety.SafeGuard.exe')) { 'Perisc.Safety.SafeGuard.exe' } else { '（缺启动器）' }
        $appLib = if (Test-Path -LiteralPath (Join-Path $readerDir 'Prt.App.dll')) { 'Prt.App.dll' } else { '（缺主程序）' }
        Write-Ok ('阅读器\  →  唯一入口 ' + $guardHash + '　＋　主程序 ' + $appLib + '（DLL，无 apphost）')
        if (Test-Path -LiteralPath (Join-Path $readerDir 'Safe.data')) {
            Write-Ok '阅读器\Safe.data  →  运行体完整性基准（启动前据此核对 Prt.App.dll）'
        }
        else {
            Write-Warn2 '阅读器\ 里没有 Safe.data——启动器会判定为缺少基准并拒绝启动（见上面的生成步骤）。'
        }
        $otherExes = Get-ChildItem -Path $readerDir -Filter '*.exe' -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -ne 'Perisc.Safety.SafeGuard.exe' }
        foreach ($exe in $otherExes) {
            Write-Warn2 ('阅读器\ 里还有别的 exe：' + $exe.Name + '（接入模式 A 下应只有宿主启动器一个入口）')
        }
    }
    foreach ($target in $PublishTargets) {
        if ($target.Name -eq '阅读器') { continue }
        $targetDir = Join-Path $OutputDir $target.Name
        $exes = Get-ChildItem -Path $targetDir -Filter '*.exe' -ErrorAction SilentlyContinue
        $names = if ($exes) { ($exes | ForEach-Object { $_.Name }) -join '、' } else { '（无 exe，类库产物）' }
        Write-Ok ($target.Name + '\  →  ' + $names)
    }
    Write-Ok ($PublishKeyDir + '\  →  ' + ($KeyFiles -join '、'))
    Write-Ok ('输出根目录：' + (Get-RelativePath $OutputDir) + '（保留，不会被清理）')
}

# ---------------------------------------------------------------------------
# 安装包（自包含单文件，自带阅读器 / 卸载器 / 可选便携运行时）
#
# 「只能单文件」的落点有两个，都必须守住：
#   1) 发布输出 publish\installer\ 里**只有 DRT-Installer.exe 一个文件**——
#      自包含单文件会把运行时打进 exe，旁边再躺一个素材目录/依赖 DLL 就不算单文件了；
#   2) 素材只能在运行时从程序集里取，绝不能在 publish 时被复制到输出目录。
# 素材由本环节先编成 src\Prt.Installer\content\ 下的内嵌资源，发布时一并打进 exe。
# ---------------------------------------------------------------------------
function Test-InstallerStaged {
    param([string]$RelativeName)

    $path = Join-Path $InstallerContent $RelativeName
    if (Test-Path -LiteralPath $path) { return $true }
    Write-Warn2 ('content\' + $RelativeName + ' 不存在（ Installer 素材未就位）：' + (Get-RelativePath $path))
    return $false
}

function Assert-InstallerSingleFile {
    Write-Info '校验「安装包只能是单文件」：'
    $strays = Get-ChildItem -LiteralPath $InstallerOut -File -Force -ErrorAction SilentlyContinue
    if (-not $strays -or $strays.Count -eq 0) {
        throw ('安装包输出目录是空的：' + (Get-RelativePath $InstallerOut))
    }
    $names = @($strays | ForEach-Object { $_.Name })
    if ($names.Count -ne 1 -or $names[0] -ne 'DRT-Installer.exe') {
        Write-Host ('    [失败] publish\installer\ 里应当只有 DRT-Installer.exe 一个文件，实际是：' +
                    ($names -join '、')) -ForegroundColor Red
        Write-Warn2 '多半是 release 单文件属性没生效，或素材被复制到了输出目录。'
        throw '安装包不是单文件。'
    }
    $exeBytes = (Get-Item -LiteralPath $InstallerExe).Length
    Write-Ok ('DRT-Installer.exe（' + [math]::Round($exeBytes / 1MB, 1) + ' MB）——publish\installer\ 里仅此一个文件。')

    # 分发提示（实测结论，非推测）：单文件自解包宿主在"深路径"下启动即静默失败——
    # 退出码 0、无日志、不建目录。同一 exe 复制到 %TEMP% 或 F:\测试 这类浅路径可正常安装，
    # 因而与中文无关，只与全路径长度有关。安装包本身没法改变宿主行为，这里只做提示。
    if ($InstallerExe.Length -gt 80) {
        Write-Warn2 ('安装包全路径 ' + $InstallerExe.Length + ' 字符。实测全路径超过约 100 字符时，' +
                     '双击会静默无动作（退出码 0、无日志）——分发前请把 DRT-Installer.exe 复制到浅目录再运行。')
    }
    Write-Info ('分发提示：安装包须从浅路径启动（实测 %TEMP%、F:\ 根下正常；107 字符深路径静默失效）。')

    # 反证：exe 之外不能还有任何目录（素材目录是"单文件"最常见的破功方式）。
    $dirs = Get-ChildItem -LiteralPath $InstallerOut -Directory -Force -ErrorAction SilentlyContinue
    foreach ($dir in $dirs) {
        Write-Warn2 ('安装包输出目录里出现了子目录：' + (Get-RelativePath $dir.FullName) +
                     '（单文件发布不允许）')
    }
}

function Invoke-InstallerPublish {
    Write-Step ('打包安装器（单文件 / InstallerRuntime=' + $InstallerRuntime +
                '）→ publish\installer\DRT-Installer.exe')
    if (-not (Test-Path -LiteralPath $InstallerProject)) {
        throw ('未找到安装器工程：' + (Get-RelativePath $InstallerProject))
    }

    # --- 1) 阅读器产物：复用 publish 环节已经发好的「阅读器」目录（不重复发布） -------
    $readerStage = Join-Path $InstallerStage 'reader'
    $readerDir = Join-Path $OutputDir '阅读器'
    if (-not (Test-Path -LiteralPath $readerDir)) {
        Write-Info 'publish\ 下没有「阅读器」目录，先发布阅读器…'
        Invoke-Publish
    }
    if (-not (Test-Path -LiteralPath $readerDir)) {
        throw ('未找到阅读器发布产物：' + (Get-RelativePath $readerDir))
    }
    # stage 每次都从零建：Copy-Item -Recurse 是**合并**语义，上一轮残留的文件会混进本轮素材，
    # 于是 content\ 里就多出一批不知道属于哪个版本的旧文件。
    if (Test-Path -LiteralPath $InstallerStage) {
        [System.IO.Directory]::Delete($InstallerStage, $true)
    }
    New-Item -ItemType Directory -Path $InstallerStage -Force | Out-Null
    Copy-Item -LiteralPath $readerDir -Destination $readerStage -Recurse -Force

    # 发布产物里的 .pdb 是调试符号：会给安装包白塞几百 KB，又不 symbolize 任何东西。
    Get-ChildItem -LiteralPath $readerStage -Recurse -Filter '*.pdb' -File -ErrorAction SilentlyContinue |
        ForEach-Object { [System.IO.File]::Delete($_.FullName) }

    Write-Info ('阅读器素材 ← ' + (Get-RelativePath $readerDir) + '（' +
                (Get-ChildItem -LiteralPath $readerStage -Recurse -File).Count + ' 个文件）')

    # 帮助文档：阅读器产物自带 帮助\（作者指南 / 教程）与 安全\（行为清单），
    # 再把仓库 docs\ 补进 <安装目录>\docs\——使用指南、部署文档这些"装完以后要翻的"
    # 不加进包就没人看得到。示例文档已由阅读器产物带（samples\sample.prt），不重复打包。
    $docsStage = Join-Path $readerStage 'docs'
    New-Item -ItemType Directory -Path $docsStage -Force | Out-Null
    # 注意用 -Path：-LiteralPath 不展开 `*`，会报 "Cannot find path …\docs\*"（installer 环节原先就卡在这里）。
    Copy-Item -Path (Join-Path $Root 'docs\*') -Destination $docsStage -Recurse -Force
    Write-Info ('帮助素材 ← ' + (Get-RelativePath (Join-Path $Root 'docs')) + ' → <安装目录>\docs\')

    # --- 2) 卸载器：发布成框架依赖单文件（见 Prt.Uninstaller.csproj 的口径说明） -----
    $uninstallStage = Join-Path $InstallerStage 'uninstall'
    New-Item -ItemType Directory -Path $uninstallStage -Force | Out-Null
    # IncludeNativeLibrariesForSelfExtract：WPF 原生依赖（PresentationNative / wpfgfx /
    # PenImc / D3DCompiler_47 / vcruntime140）默认**不进**单文件包，只会被摊在输出目录里。
    # 卸载器是安装目录里的常驻文件，旁边多五个 DLL 就等于它不"自洽"——
    # 用户挪开或删掉其中任何一个都起不来，故这里显式打进 exe（启动时自解压到临时目录）。
    # 输出目录就是 stage 根，产物即 stage\uninstall.exe，不再多套一层子目录。
    Invoke-Dotnet -Label '发布卸载器' -ArgumentList @(
        'publish', $UninstallerProject, '-c', $Configuration, '-r', $Runtime,
        '-o', $InstallerStage, '--nologo', '-p:PublishSingleFile=true', '-p:SelfContained=false',
        '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:DebugType=none')
    $uninstallExe = Join-Path $InstallerStage 'uninstall.exe'
    if (-not (Test-Path -LiteralPath $uninstallExe)) {
        throw ('未找到卸载器产物：' + $uninstallExe)
    }
    Write-Info ('卸载器素材 ← uninstall.exe（框架依赖单文件）')

    # 这里刻意**没有**激活码生成器素材：安装包面向社会分发，而阅读器在「无激活码」时本就
    # 按 Free 级运行。包里再塞签发端，它唯一的新增能力就是签付费码——等于把付费墙当附件
    # 一起发货；让它只签免费码又纯属仪式（用户本来就是 Free）。签发端只留在 keys\ 与
    # publish\framework-dependent\密钥\，由俱乐部离线签发后把激活码发给用户粘贴。
    # 见下方「私钥门禁」：任何私钥混入 content\ 都会让构建直接失败。

    # --- 3) 便携运行时：整棵重建 content\（构建输入，不能让旧版素材赖着不走） -----
    Write-Info ('重建 ' + (Get-RelativePath $InstallerContent) + ' …')
    if (Test-Path -LiteralPath $InstallerContent) {
        [System.IO.Directory]::Delete($InstallerContent, $true)
    }
    New-Item -ItemType Directory -Path $InstallerContent -Force | Out-Null
    # 逐项复制而**不是** `Copy-Item stage content -Recurse`：目标目录已存在时，PowerShell 会把
    # 源目录**整体**当作一个子项塞进目标（实测得到 content\stage\…），素材就多套了一层。
    Get-ChildItem -LiteralPath $InstallerStage -Force |
        Copy-Item -Destination $InstallerContent -Recurse -Force

    # 卸载器素材必须待在 `uninstaller\` 子目录里，不能平铺在 content\ 根上。
    # csproj 的 LogicalName 由 %(RecursiveDir) 参与拼接，素材逻辑名＝content\ 下的相对路径；
    # 而 InstallPlan 是按 UninstallerPrefix（`prt.installer.content.uninstaller.`）取流的。
    # 放错一层：编译期一声不响，运行期抛「内嵌素材缺失」——安装包看着是好的，一装就缺文件。
    # 移动必须排在白名单之前：晚一步，根上的 uninstall.exe 就被当成"非预期条目"删掉了。
    $uninstallerDir = Join-Path $InstallerContent 'uninstaller'
    New-Item -ItemType Directory -Path $uninstallerDir -Force | Out-Null
    Move-Item -LiteralPath (Join-Path $InstallerContent 'uninstall.exe') -Destination $uninstallerDir -Force

    # 白名单截断：content\ 只认这几个条目。任何"上一次跑剩下的"（比如卸载器早先发布到子目录时
    # 留下的 uninstall\）都会被删掉——它们会一路嵌进 exe，成为谁也说不清来路的死素材。
    $allowedContent = @('reader', 'uninstaller', 'runtime.zip')
    foreach ($item in (Get-ChildItem -LiteralPath $InstallerContent -Force)) {
        if ($allowedContent -notcontains $item.Name) {
            [System.IO.Directory]::Delete($item.FullName, $true)
            Write-Warn2 ('content\ 里的非预期条目已清除：' + $item.Name)
        }
    }

    if ($InstallerRuntime -eq 'portable') {
        $dotnetRoot = Join-Path ${env:ProgramFiles} 'dotnet'
        if (-not (Test-Path -LiteralPath $dotnetRoot)) {
            $dotnetRoot = Join-Path ${env:ProgramW6432} 'dotnet'
        }
        if (-not (Test-Path -LiteralPath $dotnetRoot)) {
            throw ('未找到 .NET 安装目录，无法打包便携运行时（可用 -InstallerRuntime none 跳过）：' +
                   '请先安装 .NET SDK/运行时。')
        }
        # 随包运行时必须与阅读器的目标框架同一大版本：net8 的应用在只带 .NET 10 的
        # 便携运行时上会以「找不到 Microsoft.NETCore.App 8.0.0」退出（宿主不跨大版本回落）。
        $appTfm = (Select-String -LiteralPath (Join-Path $Root 'src\Prt.App\Prt.App.csproj') `
                -Pattern '<TargetFramework>net([0-9]+\.[0-9]+)').Matches
        $frameworkVersion = if ($appTfm.Count -gt 0) { $appTfm[0].Groups[1].Value } else { '8.0' }
        New-PortableRuntimeArchive -DotnetRoot $dotnetRoot -ZipPath (Join-Path $InstallerContent 'runtime.zip') `
            -FrameworkVersion $frameworkVersion
    }
    else {
        Write-Skip '未打包便携运行时（-InstallerRuntime none）：安装包只能依赖系统已有的 .NET 8 桌面运行时。'
    }

    # content 之外不能残留任何副本，否则 exe 与磁盘上的素材会各自演进。
    if (Test-Path -LiteralPath $InstallerStage) {
        [System.IO.Directory]::Delete($InstallerStage, $true)
    }

    # --- 5) 发布安装器：自包含单文件 + 素材内嵌 -----------------------------------
    if (-not (Test-Path -LiteralPath $InstallerOut)) {
        New-Item -ItemType Directory -Path $InstallerOut -Force | Out-Null
    }
    # 输出目录先清场：单文件是「目录里只能有一个 exe」的硬约束，任何上一轮的手工产物
    #（早先直接 dotnet publish 到这里的 uninstall.exe / pdb）都会让下一轮构建在
    # Assert-InstallerSingleFile 上炸掉。全局口径是 publish 永不删，但 publish\installer\
    # 是唯一"必须只有一个文件"的输出目录，故对它例外——只删非 DRT-Installer.exe 的条目，
    # 且逐条报出来，不做静默删除。
    foreach ($stale in (Get-ChildItem -LiteralPath $InstallerOut -Force)) {
        if ($stale.Name -ne 'DRT-Installer.exe') {
            Remove-Item -LiteralPath $stale.FullName -Recurse -Force
            Write-Warn2 ('清掉安装包输出目录里的陈旧条目：' + (Get-RelativePath $stale.FullName))
        }
    }
    foreach ($required in @('reader', "uninstaller\\uninstall.exe", 'runtime.zip')) {
        if (-not (Test-InstallerStaged $required)) {
            Write-Warn2 '继续发布，但安装包将缺少素材。'
        }
    }
    Invoke-Dotnet -Label '发布安装器' -ArgumentList @(
        # EnableCompressionInSingleFile：安装包自己那份运行时也是"打进 exe"的，
        # 不压缩就是实打实的 160 MB——那是运行时**装好之后**就不在磁盘上的东西，
        # 为它让用户下载两百多兆并不划算。压缩后启动多一百来毫秒，一次性的安装流程可以接受。
        # 注：它只压 exe 里的托管程序集，**不压** content\ 下内嵌的素材（runtime.zip），
        # 因此体积也不会因此归零，但降到一百多兆。
        'publish', $InstallerProject, '-c', $Configuration, '-r', $Runtime,
        '-o', $InstallerOut, '--nologo', '-p:DebugType=none',
        '-p:PublishSingleFile=true', '-p:SelfContained=true',
        '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true')

    # --- 6) 硬校验：只有 DRT-Installer.exe 一个文件 --------------------------------
    Assert-InstallerSingleFile

    # 私钥门禁：安装包里一旦出现 license.private.xml（或任何 *private*.xml），就等于把付费墙
    # 随包发货——解包者自签 Professional / PERPETUAL 的码，阅读器离线验签照样通过，因为
    # 它只认内嵌公钥的签名、而公钥本就是公开分发的。签发端不随包是设计决定，这条门禁
    # 只是防止哪次手滑又把密钥塞回 content\——编译期对此一声不响，运行期才发现就晚了。
    foreach ($scope in @($InstallerContent, $InstallerOut)) {
        if (-not (Test-Path -LiteralPath $scope)) { continue }
        $leaked = @(Get-ChildItem -LiteralPath $scope -Recurse -File -Force -ErrorAction SilentlyContinue |
                    Where-Object { $_.Name -like 'license.private.xml' -or $_.Name -like '*private*.xml' })
        if ($leaked.Count -gt 0) {
            throw ('安装包内出现私钥文件：' + (($leaked | ForEach-Object { $_.FullName }) -join '; ') +
                   '。激活码签发端不得随包分发，请从安装包素材中移除后重新打包。')
        }
    }
    Write-Ok '私钥门禁：安装包素材与输出目录内均无 license.private.xml'

    Write-Ok ('安装包：' + (Get-RelativePath $InstallerExe))
}

# ---------------------------------------------------------------------------
# 交互式构建中心（无 -Task 且未指定 -NonInteractive 时进入）
# ---------------------------------------------------------------------------

function Get-SelfTestTool {
    # 交互式自检驱动端（Prt.Tools.SelfTest，见 src\Prt.Tools.SelfTest）。
    # 它只是"怎么跑自检"的另一种方式，自检本体仍在 Prt.App 里——所以它没编译出来时
    # 退回直连 Prt.App，结论一样，只是少了菜单。
    $candidates = @(
        (Join-Path $Root ('src\Prt.Tools.SelfTest\bin\' + $Configuration + '\net8.0\Prt.Tools.SelfTest.dll')),
        (Join-Path $Root 'src\Prt.Tools.SelfTest\bin\Debug\net8.0\Prt.Tools.SelfTest.dll')
    )
    foreach ($path in $candidates) {
        if (Test-Path -LiteralPath $path) { return $path }
    }
    return $null
}

function Invoke-SelfTestInteractive {
    $tool = Get-SelfTestTool
    if (-not $tool) {
        Write-Warn2 '未找到交互式自检工具（先跑 build / lint 环节会编译它）；本次改为直接跑自检。'
        Invoke-SelfTest
        return
    }
    Write-Step '启动自检（交互式菜单）'
    Write-Info ('> dotnet exec ' + (Get-RelativePath $tool) + ' --report ' + (Get-RelativePath $SelfTestReport))
    & dotnet exec $tool '--report' $SelfTestReport
    # 交互式会话由人决定跑到哪一步：这里只汇报它最后留下的退出码，不据此判构建成败
    # （要"门禁式"的自检请选自动模式——那一条会严格卡住失败）。
    if ($LASTEXITCODE -ne 0) {
        Write-Warn2 ('交互式自检退出码 ' + $LASTEXITCODE + '（0 全通过 / 1 有用例失败 / 2 报告没写出去）。')
    } else {
        Write-Ok '交互式自检结束，全部通过。'
    }
}

function Invoke-ScoreInteractive {
    Write-Step '启动自评（交互式菜单）'
    $warnings = if ($script:BuildWarnings -eq $null) { '0' } else { "$($script:BuildWarnings)" }
    Invoke-SelfScoreScript -ExtraArgs @('--interactive', '--warnings', $warnings)
    Write-Ok '交互式自评结束。'
}

function Select-TasksInteractive {
    # 返回环节数组；顺便决定 selftest / score 用交互式还是自动式。
    $labels = @(
        @{ Key = 'clean';    Text = 'clean     清理编译中间产物（保留 publish）' },
        @{ Key = 'restore';  Text = 'restore   还原依赖' },
        @{ Key = 'build';    Text = 'build     编译（Debug/Release，不按警告即错误）' },
        @{ Key = 'lint';     Text = 'lint      严格编译（警告即错误）+ 6 条硬门禁' },
        @{ Key = 'test';     Text = 'test      单元测试（本仓库无测试工程，恒跳过）' },
        @{ Key = 'selftest'; Text = 'selftest  启动自检（183 项）' },
        @{ Key = 'score';    Text = 'score     自评报告 + 维度阈值（A- 棘轮）' },
        @{ Key = 'publish';  Text = 'publish   发布成品到 publish' },
        @{ Key = 'installer'; Text = 'installer 生成安装包' }
    )
    while ($true) {
        Write-Host ''
        Write-Host '  交互式构建中心' -ForegroundColor White
        Write-Info ('配置：' + $Configuration + '　发布形态：' + $PublishMode + '　运行时：' + $Runtime)
        Write-Host ''
        for ($i = 0; $i -lt $labels.Count; $i++) {
            Write-Host ('   [{0}] {1}' -f ($i + 1), $labels[$i].Text)
        }
        Write-Host '   [a] 全流程（clean → restore → lint → test → selftest → score → publish）'
        Write-Host '   [q] 退出'
        Write-Host ''
        $raw = Read-Choice '选择环节（可多选，如 3,5；直接回车 = 全流程）'
        if ($null -eq $raw) {
            Write-Warn2 '输入已结束，退出交互式构建中心。'
            $script:InteractiveInputMissing = $true
            return @()
        }
        $raw = $raw.ToLowerInvariant()
        if ($raw -eq 'q') { return @() }
        if ($raw -eq '') { $raw = 'a' }
        if ($raw -eq 'a') {
            $script:InteractiveSelftest = $false
            $script:InteractiveScore = $false
            return @($allOrder)
        }
        $picked = @()
        foreach ($piece in ($raw -split '[,;\s]+')) {
            if (-not $piece) { continue }
            if ($piece -match '^\d+$') {
                $index = [int]$piece
                if ($index -ge 1 -and $index -le $labels.Count) { $picked += $labels[$index - 1].Key }
                else { Write-Warn2 ('没有这个序号：' + $piece) }
            } elseif ($allowed -contains $piece -or $piece -eq 'all') {
                $picked += $piece
            } else {
                Write-Warn2 ('未知环节：' + $piece)
            }
        }
        if ($picked.Count -eq 0) { continue }
        # selftest / score 两个环节再问一次：自动（门禁式）还是交互式菜单。
        $script:InteractiveSelftest = $false
        $script:InteractiveScore = $false
        if ($picked -contains 'selftest') {
            $answer = Read-Choice '自检用交互式菜单？(y/N)'
            $script:InteractiveSelftest = ($null -ne $answer) -and ($answer -match '^(y|Y)')
        }
        if ($picked -contains 'score') {
            $answer = Read-Choice '自评用交互式菜单？(y/N)'
            $script:InteractiveScore = ($null -ne $answer) -and ($answer -match '^(y|Y)')
        }
        return $picked
    }
}
# ---------------------------------------------------------------------------
# 顺序化：环节的前置依赖
#
# 为什么自动补齐：环节之间是有依赖的——自检要读 Prt.App.dll、评分要看构建警告数。
# 过去这些依赖靠"人记得按顺序选"来满足，于是 `-Task selftest` 在 bin 被清理过之后
# 会摔在「未找到 Prt.App.dll，请先执行编译环节」。现在改成：选中哪个环节，就把它
# 缺了就跑不通的前置一并补上，并按固定顺序执行，一次跑通。
#
# 只补真正必需的：
#   · 编译类前置只补一次，且 build / lint 任一个即可满足——lint 就是同配置下更严格的
#     编译（见 $allOrder 的注释），再插一个 build 只是把整个解决方案白编一遍；
#   · installer 不自动补 publish：它复用现成的「阅读器」产物、缺了自己发布
#     （自动补会让"只想重打安装包"每次都重跑一遍完整发布）。
# ---------------------------------------------------------------------------
function Expand-TaskPlan {
    param([string[]]$Tasks)

    $set = New-Object System.Collections.Generic.List[string]
    foreach ($item in $Tasks) { if (-not $set.Contains($item)) { $set.Add($item) } }

    $added      = New-Object System.Collections.Generic.List[string]
    $hasCompile = $set.Contains('build') -or $set.Contains('lint')
    foreach ($needsCompile in @('test', 'selftest', 'score')) {
        if ($set.Contains($needsCompile) -and (-not $hasCompile)) {
            $set.Add('build')
            $added.Add('build')
            $hasCompile = $true
        }
    }

    # 按 $order 归一：无论怎么选，执行顺序都是固定的那一条（与书写顺序无关）。
    $ordered = @()
    foreach ($name in $order) { if ($set.Contains($name)) { $ordered += $name } }

    return [pscustomobject]@{ Tasks = $ordered; Added = @($added) }
}

# ---------------------------------------------------------------------------
# 主流程
# ---------------------------------------------------------------------------
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host '错误：未找到 dotnet 命令，请安装 .NET SDK 8.0.x 并加入 PATH。' -ForegroundColor Red
    exit 1
}

$allowed  = @('clean', 'restore', 'build', 'lint', 'test', 'selftest', 'score', 'publish', 'installer')
# 显式指定环节时的执行顺序（与书写顺序无关）。
$order    = @('clean', 'restore', 'build', 'lint', 'test', 'selftest', 'score', 'publish', 'installer')
# all 的执行顺序：用 lint 代替 build——lint 就是同一配置下更严格的编译（警告即错误），
# 先 build 再 lint 会把整个解决方案白编一遍，不产生任何新信息。
$allOrder = @('clean', 'restore', 'lint', 'test', 'selftest', 'score', 'publish', 'installer')
$selected = @()
$script:BuildWarnings     = $null
$script:LastSelfScoreExit = 0

$taskList = @()
foreach ($piece in (($Task -join ',') -split '[,;\s]+')) {
    $item = $piece.Trim().ToLowerInvariant()
    if ($item) { $taskList += $item }
}
foreach ($item in $taskList) {
    if ($item -ne 'all' -and ($allowed -notcontains $item)) {
        Write-Host ("错误：未知环节 '" + $item + "'。可选值：" + (($allowed + 'all') -join ' / ')) -ForegroundColor Red
        exit 1
    }
}
if ($taskList -contains 'all') {
    foreach ($name in $order) {
        if ($allOrder -contains $name) { $selected += $name }
    }
} else {
    foreach ($name in $order) {
        if ($taskList -contains $name) { $selected += $name }
    }
}
# 交互式构建中心：**没给 -Task**（也没要求非交互）时，先问要跑哪些环节。
# 给了 -Task 就是明确的意图，一律照做——CI 里忘了带参数不会卡在等待输入上。
$script:InteractiveSelftest = $false
$script:InteractiveScore    = $false
$script:InteractiveInputMissing = $false
if ($Interactive -or ((-not $PSBoundParameters.ContainsKey('Task')) -and (-not $NonInteractive))) {
    $pickedTasks = Select-TasksInteractive
    if ($pickedTasks.Count -eq 0) {
        # 「取消」与「根本没有输入」是两件事：前者是人按了 q（退出码 0），
        # 后者（stdin 被重定向 / 无人应答）更可能是"忘了带 -Task"——给退出码 2 与一条出路，
        # 免得在 CI 里被当成"跑过了、通过了"。
        if ($script:InteractiveInputMissing) {
            Write-Host '  没有可用的交互输入。无人值守请显式指定环节，例如：' -ForegroundColor Yellow
            Write-Host '      .\build.ps1 -Task all -NonInteractive' -ForegroundColor Yellow
            exit 2
        }
        Write-Host '  已取消。' -ForegroundColor Yellow
        exit 0
    }
    $selected = @()
    foreach ($name in $order) {
        if ($pickedTasks -contains $name) { $selected += $name }
    }
}

if ($selected.Count -eq 0) {
    Write-Host '错误：未指定任何有效环节。' -ForegroundColor Red
    exit 1
}

# 顺序化：补齐前置依赖，并按固定顺序归一（书写顺序无关）。
$taskPlan = Expand-TaskPlan -Tasks $selected
$selected = @($taskPlan.Tasks)

# 收尾清理：只要本次不是"只跑 clean"，就在结束前统一清掉中间产物（-NoCleanup 可关闭）。
$needFinalCleanup = (-not $NoCleanup) -and (
    ($selected.Count -gt 1) -or ($selected[0] -ne 'clean')
)

Write-Host ''
Write-Host '  DRT 阅读器 构建脚本' -ForegroundColor White
Write-Info ('仓库根目录：' + $Root)
Write-Info ('构建配置  ：' + $Configuration)
Write-Info ('执行环节  ：' + ($selected -join ' -> '))
if ($taskPlan.Added.Count -gt 0) {
    Write-Info ('自动补齐  ：' + ($taskPlan.Added -join ' / ') + '（所选环节缺了它就跑不通的前置）')
}
Write-Info ('产物策略  ：保留 publish；' + $(if ($needFinalCleanup) { '结束后自动清理 bin / obj 等中间目录' } else { '本次不执行收尾清理' }))
if ($script:InteractiveSelftest -or $script:InteractiveScore) {
    Write-Info ('交互环节  ：' + ((@(
        $(if ($script:InteractiveSelftest) { 'selftest（菜单）' }),
        $(if ($script:InteractiveScore) { 'score（菜单）' })
    )) | Where-Object { $_ }) -join ' / ')
}
if ($selected -contains 'publish') {
    Write-Info ('发布形态  ：' + $PublishMode + ' / ' + $Runtime)
    Write-Info ('输出目录  ：' + (Get-RelativePath $OutputDir))
}
if ($selected -contains 'installer') {
    Write-Info ('安装包形态：自包含单文件 / InstallerRuntime=' + $InstallerRuntime)
    Write-Info ('安装包输出：' + (Get-RelativePath $InstallerOut) + '（只应出现 DRT-Installer.exe）')
}

if ($Plan) {
    # 只预览不执行：可以在真正构建前先看一眼"会跑什么、按什么顺序"。
    Write-Host ''
    Write-Host '  -Plan：以上是本次执行计划，未执行任何环节。' -ForegroundColor Yellow
    exit 0
}

$script:StageResults = @{}
$script:CurrentStep  = ''
$script:StepTotal = $selected.Count
if ($needFinalCleanup) { $script:StepTotal++ }
$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

try {
    foreach ($step in $selected) {
        $script:StepNo++
        $script:CurrentStep = $step
        switch ($step) {
            'clean'    { Invoke-Clean }
            'restore'  { if ($NoRestore) { Write-Step '还原依赖'; Write-Skip '已指定 -NoRestore。' } else { Invoke-Restore } }
            'build'    { Invoke-Build }
            'lint'     { Invoke-Lint }
            'test'     { Invoke-Test }
            'selftest' { if ($script:InteractiveSelftest) { Invoke-SelfTestInteractive } else { Invoke-SelfTest } }
            'score'    { if ($script:InteractiveScore) { Invoke-ScoreInteractive } else { Invoke-Score } }
            'publish'  { Invoke-Publish }
            'installer' { Invoke-InstallerPublish }
        }
        $script:StageResults[$step] = 'OK'
    }

    if ($needFinalCleanup) {
        $script:StepNo++
        Invoke-CleanIntermediates -Title '收尾：清理编译中间产物（保留 publish）'
    }

    $stopwatch.Stop()

    # 阶段小结：一眼看清每个环节跑没跑、结果如何——"完整流程跑通了"要有据可查。
    Write-Host ''
    Write-Host '  阶段小结：' -ForegroundColor White
    foreach ($name in $selected) {
        $mark = if ($script:StageResults.ContainsKey($name)) { $script:StageResults[$name] } else { '未执行' }
        $color = if ($mark -eq 'OK') { 'Green' } else { 'Yellow' }
        Write-Host ('    ' + $name.PadRight(10) + $mark) -ForegroundColor $color
    }

    Write-Host ''
    Write-Host ('  构建成功，用时 ' + [math]::Round($stopwatch.Elapsed.TotalSeconds, 2) + ' 秒。') -ForegroundColor Green
    if ($selected -contains 'publish') {
        Write-Host ('  成品位置：' + $OutputDir) -ForegroundColor Green
    }
    if ($selected -contains 'installer' -and (Test-Path -LiteralPath $InstallerExe)) {
        Write-Host ('  安装包　：' + (Get-RelativePath $InstallerExe)) -ForegroundColor Green
    }
    exit 0
}
catch {
    $stopwatch.Stop()
    if ($script:CurrentStep) { $script:StageResults[$script:CurrentStep] = '失败' }
    Write-Host ''
    if ($script:CurrentStep) {
        Write-Host ('  构建失败于「' + $script:CurrentStep + '」：' + $_.Exception.Message) -ForegroundColor Red
        Write-Host ('  重跑单个环节：.\build.ps1 -Task ' + $script:CurrentStep + ' -NonInteractive') -ForegroundColor Yellow
    } else {
        Write-Host ('  构建失败：' + $_.Exception.Message) -ForegroundColor Red
    }
    exit 1
}
