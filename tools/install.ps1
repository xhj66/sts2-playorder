param(
    [string]$Sts2Dir = "C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $root ".dotnet-sdk\dotnet.exe"

if (-not $SkipBuild) {
    if (-not (Test-Path $dotnet)) {
        throw "找不到便携 .NET SDK：$dotnet。请先运行 node tools/fetch-dotnet.mjs 并解压到 .dotnet-sdk。"
    }
    $env:DOTNET_CLI_HOME = Join-Path $root ".dotnet-home"
    $env:DOTNET_NOLOGO = "1"
    & $dotnet build (Join-Path $root "src\PlayOrder\PlayOrder.csproj") -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw "构建失败" }
}

$out = Join-Path $root "out\PlayOrder"
$dll = Join-Path $out "PlayOrder.dll"
$manifest = Join-Path $out "PlayOrder.json"
if (-not (Test-Path $dll) -or -not (Test-Path $manifest)) {
    throw "构建产物不完整：$out"
}

$target = Join-Path $Sts2Dir "mods\PlayOrder"
if (-not (Test-Path (Join-Path $Sts2Dir "mods"))) {
    throw "目标不是有效的游戏目录：$Sts2Dir"
}

New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item $dll $target -Force
Copy-Item $manifest $target -Force

Write-Host "已部署到：$target"
Get-ChildItem $target | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
