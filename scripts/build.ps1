[CmdletBinding()]
param(
    [switch]$Test,
    [switch]$Installer,
    [string]$Rsi = $env:RSI_EXE
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $repo 'artifacts'
$publish = Join-Path $artifacts 'publish'

function Invoke-BuildCommand {
    param([string]$Executable)
    & $Executable @args
    if ($LASTEXITCODE -ne 0) { throw "$Executable failed ($LASTEXITCODE): $args" }
}

Push-Location -LiteralPath $repo
try {
    Invoke-BuildCommand npm.cmd ci
    Invoke-BuildCommand npm.cmd run build
    if ($Test) {
        foreach ($project in 'AutomationSmoke','ConPtySmoke','ActivationSmoke','DesktopSmoke','ViewSmoke') {
            Invoke-BuildCommand dotnet run --project "tests/$project" -c Release
        }
    }

    # Only replace a previous MoleShell publish tree. Never follow links in it.
    if (Test-Path -LiteralPath $artifacts) {
        if ((Get-Item -LiteralPath $artifacts).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Unexpected link at artifacts.'
        }
    }
    if (Test-Path -LiteralPath $publish) {
        $previous = Get-Item -LiteralPath $publish
        if ($previous.FullName -ne $publish -or ($previous.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-ChildItem -LiteralPath $publish -Attributes ReparsePoint -Force -Recurse | Select-Object -First 1) -or
            -not (Test-Path -LiteralPath (Join-Path $publish 'MoleShell.deps.json'))) {
            throw 'Unexpected contents at artifacts/publish. Choose a clean output directory.'
        }
        Remove-Item -LiteralPath $previous.FullName -Recurse -Force
    }
    # Keep publish intermediates separate from the test build. Otherwise MSBuild
    # can reuse a DLL with the local PDB path embedded in its debug directory.
    Invoke-BuildCommand dotnet publish src/MoleShell -c Release -r win-x64 --self-contained true -o $publish `
        '-p:IntermediateOutputPath=obj/publish/win-x64/' '-p:DebugType=None' '-p:DebugSymbols=false' `
        "-p:PathMap=$repo=/_/MoleShell" -warnaserror

    # Preserve the notices from the exact redistributables resolved by the SDK.
    $notices = New-Item -ItemType Directory -Path (Join-Path $publish 'notices') -Force
    $assets = Get-Content 'src/MoleShell/obj/project.assets.json' -Raw -Encoding UTF8 | ConvertFrom-Json
    $deps = Get-Content (Join-Path $publish 'MoleShell.deps.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($entry in $deps.libraries.PSObject.Properties.Name) {
        $pkg = $entry -replace '^runtimepack\.', ''
        if ($pkg -notmatch '^Microsoft\.(WindowsDesktop\.App\.Runtime\.win-x64|NETCore\.App\.Runtime\.win-x64|Web\.WebView2)/') { continue }
        foreach ($root in $assets.packageFolders.PSObject.Properties.Name) {
            $package = Join-Path $root $pkg
            if (Test-Path -LiteralPath $package) {
                foreach ($file in Get-ChildItem -LiteralPath $package -File | Where-Object Name -Match 'LICENSE|NOTICE') {
                    Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $notices.FullName ($pkg.Split('/')[0] + '-' + $file.Name))
                }
                break
            }
        }
    }
    if ($Installer) {
        & (Join-Path $repo 'installer\build.ps1') -Rsi $Rsi -Test:$Test
    }
} finally {
    Pop-Location
}
