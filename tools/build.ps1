param(
    [switch]$NoRestore,
    [string]$Sts2Dir,
    [string]$DotnetExe,
    [string]$TempRoot
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $DotnetExe) { $DotnetExe = Join-Path $root ".dotnet-sdk\dotnet.exe" }
if (-not $TempRoot) { $TempRoot = Join-Path $root ".tmp\build-temp" }

if (-not (Test-Path $DotnetExe)) {
    throw "找不到 .NET 9 SDK：$DotnetExe`n请先运行 node tools/fetch-dotnet.mjs 并解压 .dotnet-sdk.zip 到 .dotnet-sdk，或用 -DotnetExe 指定已安装的 SDK"
}

# 用项目内临时目录，避开系统 %TEMP%\NuGetScratch 的残留锁（本机曾因此整次构建失败）。
New-Item -ItemType Directory -Force -Path $TempRoot | Out-Null
$env:TMP = $TempRoot
$env:TEMP = $TempRoot
$env:DOTNET_CLI_HOME = Join-Path $root ".dotnet-home"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"

$buildArgs = @("build", (Join-Path $root "src\PlayOrder\PlayOrder.csproj"), "-c", "Release", "--nologo")
if ($NoRestore) { $buildArgs += "--no-restore" }
if ($Sts2Dir) { $buildArgs += "-p:Sts2Dir=$Sts2Dir" }
& $DotnetExe @buildArgs
if ($LASTEXITCODE -ne 0) { throw "构建失败" }

Write-Host ""
Write-Host "构建完成：$(Join-Path $root 'out\PlayOrder')"
Write-Host "部署：pwsh tools/install.ps1 -SkipBuild"
