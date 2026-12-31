<#
.SYNOPSIS
  Antigravity 設定移行ツール（単独EXE）を発行するスクリプト。
.DESCRIPTION
  単体テストを実行し、合格後に Windows x64 向けの自己完結型単一 EXE を publish/ フォルダへ出力します。
#>
param(
    [string]$Runtime = "win-x64",
    [string]$OutputDir = "publish"
)

$ErrorActionPreference = "Stop"

Write-Host "=== 1. 単体テストを実行 ===" -ForegroundColor Cyan
dotnet test tests/AntigravityConfigMigrator.Tests/AntigravityConfigMigrator.Tests.csproj -c Release --nologo
if ($LASTEXITCODE -ne 0) {
    throw "単体テストに失敗したため発行を中止しました。"
}

Write-Host "=== 2. 自己完結型単一EXEを発行 ($Runtime -> $OutputDir) ===" -ForegroundColor Cyan
if (Test-Path $OutputDir) {
    Remove-Item $OutputDir -Recurse -Force
}

dotnet publish src/AntigravityConfigMigrator.App/AntigravityConfigMigrator.App.csproj `
    -c Release `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $OutputDir `
    --nologo

if ($LASTEXITCODE -ne 0) {
    throw "発行に失敗しました。"
}

$exePath = Join-Path (Resolve-Path $OutputDir) "AntigravityConfigMigrator.exe"
$sizeMb = [Math]::Round((Get-Item $exePath).Length / 1MB, 2)
Write-Host "=== 発行完了: $exePath ($sizeMb MB) ===" -ForegroundColor Green
