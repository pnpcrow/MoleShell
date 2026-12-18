# Run from the signing machine after pushing main.
[CmdletBinding()]
param(
    [switch]$Build,
    [switch]$Publish,
    [string]$Rsi = $env:RSI_EXE
)

$ErrorActionPreference = 'Stop'
$repo = 'pnpcrow/MoleShell'
$root = Split-Path -Parent $PSScriptRoot
$setup = 'MoleShell-Setup-x64.exe'
# Public certificate fingerprint shared with previous installations.
$signer = '28cf6841fcca339fe3c9dd1b84aa5569bb04cf466768c04da6c283dc0bdb08cd'

function Invoke-ReleaseCommand([string]$Program) {
    $result = & $Program @args
    if ($LASTEXITCODE -ne 0) { throw "$Program failed ($LASTEXITCODE)." }
    $result
}

function New-ReleaseInstallerTool {
    # Keep Rust diagnostic paths independent of the Windows account doing the build.
    $source = (Resolve-Path -LiteralPath '..\rs-installer').Path
    $target = Join-Path $root 'artifacts\release-rsi'
    $oldFlags = $env:CARGO_ENCODED_RUSTFLAGS
    try {
        $env:CARGO_ENCODED_RUSTFLAGS = @(
            "--remap-path-prefix=$env:USERPROFILE=/build/user"
            "--remap-path-prefix=$source=/src/rs-installer"
            "--remap-path-prefix=$target=/build/target"
        ) -join [char]31
        Invoke-ReleaseCommand cargo build --release --locked --manifest-path "$source\Cargo.toml" --target-dir $target --bin rsi | Out-Host
        Join-Path $target 'release\rsi.exe'
    } finally {
        $env:CARGO_ENCODED_RUSTFLAGS = $oldFlags
    }
}

Push-Location -LiteralPath $root
$previousEncoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $manifest = Get-Content installer/installer.ko.json -Raw -Encoding UTF8 | ConvertFrom-Json
    $version = $manifest.app.version
    $tag = "v$version"
    $notes = "docs/releases/$tag.md"
    $package = "artifacts/$setup"
    $app = [xml](Get-Content src/MoleShell/MoleShell.csproj -Raw -Encoding UTF8)
    $web = Get-Content package.json -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($version -notmatch '^\d+\.\d+\.\d+$' -or $version -ne $app.Project.PropertyGroup.Version -or
        $version -ne $web.version) { throw 'Expected the same stable version in the app, web UI and installer.' }
    if (!(Test-Path -LiteralPath $notes -PathType Leaf) -or !(Get-Content -LiteralPath $notes -Raw).Trim()) {
        throw "Missing release notes: $notes"
    }

    $head = Invoke-ReleaseCommand git rev-parse HEAD
    if ((Invoke-ReleaseCommand git status --porcelain) -or
        (Invoke-ReleaseCommand gh api "repos/$repo/commits/main" --jq .sha) -ne $head) {
        throw 'Release from a clean checkout of the published main commit.'
    }
    if (Invoke-ReleaseCommand git ls-remote --tags "https://github.com/$repo.git" "refs/tags/$tag") {
        throw "Tag $tag already exists. Published versions are never overwritten."
    }
    if ($Build) {
        if (!$Rsi) { $Rsi = New-ReleaseInstallerTool }
        & "$root\scripts\build.ps1" -Test -Installer -Rsi $Rsi
    }
    if (!$Rsi) {
        $Rsi = Join-Path $root 'artifacts\release-rsi\release\rsi.exe'
        if (!(Test-Path -LiteralPath $Rsi -PathType Leaf)) { $Rsi = 'rsi.exe' }
    }

    $signed = Invoke-ReleaseCommand $Rsi --json verify $package --certificate-sha256 $signer |
        Out-String | ConvertFrom-Json
    $sha = (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($signed.project.app.id -cne 'dev.pnpcrow.moleshell' -or $signed.project.app.version -cne $version -or
        $signed.sha256 -ne $sha -or $signed.signature.certificate_sha256 -ne $signer -or
        (Get-Content -LiteralPath "$package.sha256" -Raw).Trim() -cne "$sha  $setup") {
        throw 'Verify the package identity, version, signer and checksum before release.'
    }
    if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Resolve-Path $package).Path)) -match '(?i)[a-z]:[\\/]Users[\\/][^\\/]+[\\/]\.cargo[\\/]') {
        throw 'Installer includes a local Cargo path. Rebuild using -Build with a path-mapped rs-installer.'
    }
    Write-Host "$repo $tag $head"
    Write-Host "SHA-256  $sha"
    if (!$Publish) { Write-Host 'Checks passed. Nothing was published.'; return }

    Invoke-ReleaseCommand gh release create $tag $package "$package.sha256" --repo $repo --target $head --latest --title "MoleShell $tag" --notes-file $notes
    $release = Invoke-ReleaseCommand gh api "repos/$repo/releases/tags/$tag" | Out-String | ConvertFrom-Json
    foreach ($file in $setup, "$setup.sha256") {
        $asset = $release.assets | Where-Object name -CEQ $file
        $digest = (Get-FileHash -LiteralPath "artifacts/$file" -Algorithm SHA256).Hash
        if ($release.draft -or $asset.state -ne 'uploaded' -or $asset.digest -ne "sha256:$digest") {
            throw "Check the published release. Could not verify $file."
        }
    }
    Write-Host 'Verified the uploaded installer and checksum.'
} finally {
    [Console]::OutputEncoding = $previousEncoding
    Pop-Location
}
