<#
    RFThingsCompat 项目专用构建脚本（只作用于本模组，不修改公共层脚本）。

    为什么需要它：
    1) 工作区根目录 global.json 固定 .NET SDK 9.0.318，本机装的是 9.0.300；
       工作区公共脚本用 ProcessStartInfo 调 dotnet 时子进程沿用仓库目录，会命中那条 global.json。
       这里显式给 dotnet 子进程指定工作区外的工作目录，绕开解析，不改 global.json、不改公共脚本。
    2) Start-Process 的 -ArgumentList 传数组时不会自动给带空格的参数加引号，这里手动拼引号。

    用法：
        .\build.ps1              # 只编译
        .\build.ps1 -Deploy      # 编译并部署到 <游戏目录>\mods\RFThingsCompat
#>
[CmdletBinding()]
param(
    [string]$GameDir = $env:STS2_GAME_DIR,
    [string]$DotnetExe = 'dotnet',
    [string]$BuildCwd = (Join-Path ([IO.Path]::GetTempPath()) 'sts2-build'),
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [switch]$Deploy
)

$ErrorActionPreference = 'Stop'
if (-not $GameDir) { throw '请用 -GameDir 指定《杀戮尖塔 2》安装目录，或设置环境变量 STS2_GAME_DIR。' }
$projectDir = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $projectDir 'RFThingsCompat.csproj'
$modId = 'RFThingsCompat'
$manifest = Join-Path $projectDir "$modId.json"
$dataDir = Join-Path $GameDir 'data_sts2_windows_x86_64'

if (-not (Test-Path -LiteralPath $csproj)) { throw "找不到工程：$csproj" }
if (-not (Test-Path -LiteralPath (Join-Path $dataDir 'sts2.dll'))) { throw "找不到游戏程序集：$dataDir" }

New-Item -ItemType Directory -Force -Path $BuildCwd | Out-Null

$buildArgs = @(
    'build',
    $csproj,
    '--configuration', $Configuration,
    "-p:Sts2Dir=$GameDir",
    "-p:Sts2DataDir=$dataDir",
    '-p:CopyModOnBuild=false'
)
$argString = ($buildArgs | ForEach-Object {
    if ($_ -match '\s') { '"' + $_ + '"' } else { $_ }
}) -join ' '

Write-Host "[RFThingsCompat] 编译中（dotnet 工作目录 $BuildCwd）……"
$proc = Start-Process -FilePath $DotnetExe -ArgumentList $argString -WorkingDirectory $BuildCwd -NoNewWindow -Wait -PassThru
if ($proc.ExitCode -ne 0) { throw "编译失败（exit $($proc.ExitCode)）" }

$binDir = Join-Path (Join-Path $projectDir 'bin') $Configuration
$dll = Get-ChildItem -LiteralPath $binDir -Filter "$modId.dll" -Recurse -File |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $dll) { throw "编译成功但找不到 $modId.dll" }

$newestSource = Get-ChildItem -LiteralPath $projectDir -Recurse -File -Include *.cs |
    Where-Object { $_.FullName -notmatch '\\(bin|obj|\.godot)\\' } |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($newestSource -and $dll.LastWriteTime -lt $newestSource.LastWriteTime) {
    throw "DLL 早于最近源码修改，可能没有真正重编译：$($dll.FullName)"
}
Write-Host "[RFThingsCompat] 产物：$($dll.FullName)"

if (-not $Deploy) { Write-Host '[RFThingsCompat] 按参数未部署（加 -Deploy 部署）。'; return }

if (Get-Process 'SlayTheSpire2' -ErrorAction SilentlyContinue) {
    throw '游戏正在运行，请先退出游戏再部署（否则 DLL 会被占用，出现"编译成功但跑的是旧代码"）。'
}

$deployRoot = Join-Path (Join-Path $GameDir 'mods') $modId
New-Item -ItemType Directory -Force -Path $deployRoot | Out-Null
Copy-Item -LiteralPath $dll.FullName -Destination (Join-Path $deployRoot "$modId.dll") -Force
Copy-Item -LiteralPath $manifest -Destination (Join-Path $deployRoot "$modId.json") -Force
Write-Host "[RFThingsCompat] 已部署：$deployRoot"
