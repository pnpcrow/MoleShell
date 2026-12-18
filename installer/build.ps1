[CmdletBinding()]
param(
    [string]$Rsi = $env:RSI_EXE,
    [ValidateSet('ko', 'en')]
    [string]$Language = 'ko'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $repo 'artifacts\publish'
$suffix = if ($Language -eq 'en') { '-en' } else { '' }
$output = Join-Path $repo "artifacts\MoleShell-Setup-x64$suffix.exe"
$inputs = Join-Path $PSScriptRoot '.inputs'
$manifest = Join-Path $PSScriptRoot 'installer.json'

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

function Get-InstallerManifest {
    $project = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'installer.ko.json') -Encoding UTF8 -Raw | ConvertFrom-Json
    if ($Language -eq 'en') {
        $copy = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'strings.en.json') -Encoding UTF8 -Raw | ConvertFrom-Json
        $project.wizard_language = 'en'
        $project.theme.font = 'Segoe UI'
        $project.app.description = $copy.description
        $project.modules[0].description = $copy.moduleDescription
        foreach ($step in $project.steps) {
            $english = $copy.steps.($step.kind)
            if (-not $english) { throw "Missing English text for step $($step.kind)." }
            $step.title = $english.title
            $step.body = $english.body
            if ($step.PSObject.Properties['next']) { $step.next = $english.next }
        }
    }
    $project | ConvertTo-Json -Depth 20
}

# Keep the project-local signing key stable across builds. Stage fresh inputs
# under this project because rs-installer disallows parent paths and junctions.
if ((Get-Item -LiteralPath $publish).Attributes -band [IO.FileAttributes]::ReparsePoint -or
    (Get-ChildItem -LiteralPath $publish -Recurse -Force -Attributes ReparsePoint | Select-Object -First 1)) {
    throw 'The publish folder must not contain links or junctions.'
}
if ((Test-Path -LiteralPath $manifest) -or (Test-Path -LiteralPath $inputs)) {
    throw 'Another build is running or installer.json / .inputs already exists. Existing files were left intact.'
}
$encoding = [Text.UTF8Encoding]::new($false)
$bytes = $encoding.GetBytes((Get-InstallerManifest))
$previousEncoding = [Console]::OutputEncoding
$stage = $null
# CreateNew also locks out simultaneous builds. Only the reader in rsi.exe
# needs access to our generated file until verification and cleanup finish.
$stream = [IO.File]::Open($manifest, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
try {
    $stream.Write($bytes, 0, $bytes.Length)
    $stream.Flush()
    $stage = New-Item -ItemType Directory -Path $inputs
    [Console]::OutputEncoding = $encoding
    Copy-Item -LiteralPath $publish -Destination $inputs -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $repo 'assets\mascot.png'), (Join-Path $repo 'assets\MoleShell.ico') -Destination $inputs

    Invoke-RsInstaller validate $PSScriptRoot | Out-Null
    $build = Invoke-RsInstaller build $PSScriptRoot
    Copy-Item -LiteralPath $build.output -Destination $output -Force
    $verified = Invoke-RsInstaller verify $output --certificate-sha256 $build.signature.certificate_sha256
    if ($verified.sha256 -ne $build.sha256) { throw 'Installer SHA-256 mismatch.' }
    if ($verified.project.wizard_language -ne $Language) { throw 'Installer language mismatch.' }
    $checksum = "$($verified.sha256)  $([IO.Path]::GetFileName($output))"
    Set-Content -LiteralPath "$output.sha256" -Value $checksum -Encoding Ascii
    Write-Host "SHA-256  $($verified.sha256)"
    Write-Host "Certificate SHA-256  $($verified.signature.certificate_sha256)"
    if (-not $verified.signature.trusted) { Write-Warning 'Local development signature. The certificate is not trusted by Windows.' }
    Get-Item -LiteralPath $output
} finally {
    try {
        [Console]::OutputEncoding = $previousEncoding
        if ($stage) {
            $stage.Refresh()
            if ($stage.FullName -eq $inputs -and -not ($stage.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                Remove-Item -LiteralPath $stage.FullName -Recurse -Force
            }
        }
    } finally {
        $stream.Dispose()
        Remove-Item -LiteralPath $manifest
    }
}
