[CmdletBinding()]
param(
    [string]$Rsi = $env:RSI_EXE
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $repo 'artifacts\publish'
$output = Join-Path $repo 'artifacts\MoleShell-Setup-x64.exe'
$inputs = Join-Path $PSScriptRoot '.inputs'

if (-not $Rsi) {
    $Rsi = Join-Path (Split-Path -Parent $repo) 'rs-installer\target\release\rsi.exe'
    if (-not (Test-Path -LiteralPath $Rsi -PathType Leaf)) { $Rsi = 'rsi.exe' }
}
$tool = (Get-Command -Name $Rsi -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $tool) { throw 'Set RSI_EXE or pass -Rsi with the path to rs-installer (rsi.exe).' }
if (-not (Test-Path -LiteralPath (Join-Path $publish 'MoleShell.exe') -PathType Leaf)) {
    throw 'Publish MoleShell for win-x64 to artifacts\publish before packaging.'
}

function Invoke-RsInstaller {
    $result = & $tool --json @args | Out-String
    if ($LASTEXITCODE -ne 0) { throw "rs-installer $($args[0]) failed ($LASTEXITCODE)." }
    $result | ConvertFrom-Json
}

# Keep the project-local signing key stable across builds. Stage fresh inputs
# under this project because rs-installer disallows parent paths and junctions.
if ((Get-Item -LiteralPath $publish).Attributes -band [IO.FileAttributes]::ReparsePoint -or
    (Get-ChildItem -LiteralPath $publish -Recurse -Force -Attributes ReparsePoint | Select-Object -First 1)) {
    throw 'The publish folder must not contain links or junctions.'
}
$previousEncoding = [Console]::OutputEncoding
New-Item -ItemType Directory -Path $inputs | Out-Null
try {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    Copy-Item -LiteralPath $publish -Destination $inputs -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $repo 'assets\mascot.png'), (Join-Path $repo 'assets\MoleShell.ico') -Destination $inputs

    Invoke-RsInstaller validate $PSScriptRoot | Out-Null
    $build = Invoke-RsInstaller build $PSScriptRoot
    Copy-Item -LiteralPath $build.output -Destination $output -Force
    $verified = Invoke-RsInstaller verify $output --certificate-sha256 $build.signature.certificate_sha256
    if ($verified.sha256 -ne $build.sha256) { throw 'Installer SHA-256 mismatch.' }
    Write-Host "SHA-256  $($verified.sha256)"
    Write-Host "Certificate SHA-256  $($verified.signature.certificate_sha256)"
    if (-not $verified.signature.trusted) { Write-Warning 'Local development signature. The certificate is not trusted by Windows.' }
    Get-Item -LiteralPath $output
} finally {
    [Console]::OutputEncoding = $previousEncoding
    $stage = Get-Item -LiteralPath $inputs -Force
    if ($stage.FullName -eq $inputs -and -not ($stage.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $stage.FullName -Recurse -Force
    }
}
