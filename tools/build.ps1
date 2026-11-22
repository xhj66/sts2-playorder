param(
    [switch]$NoRestore
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $root ".dotnet-sdk\dotnet.exe"

if (-not (Test-Path $dotnet)) {
    throw "找不到便携 .NET SDK：$dotnet`n请先运行：node tools/fetch-dotnet.mjs 并解压 .dotnet-sdk.zip 到 .dotnet-sdk"
}

$env:DOTNET_CLI_HOME = Join-Path $root ".dotnet-home"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"

$args = @("build", (Join-Path $root "src\PlayOrder\PlayOrder.csproj"), "-c", "Release", "--nologo")
if ($NoRestore) { $args += "--no-restore" }
& $dotnet @args
if ($LASTEXITCODE -ne 0) { throw "构建失败" }

Write-Host ""
Write-Host "构建完成：$(Join-Path $root 'out\PlayOrder')"
Write-Host "部署：pwsh tools/install.ps1 -SkipBuild"
