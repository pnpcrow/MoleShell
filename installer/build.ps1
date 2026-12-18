[CmdletBinding()]
param(
    [string]$Rsi = $env:RSI_EXE,
    [switch]$Test
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $repo 'artifacts\publish'
$output = Join-Path $repo 'artifacts\MoleShell-Setup-x64.exe'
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

function Assert-WizardTranslation([string]$Tag) {
    $file = Invoke-RsInstaller language $PSScriptRoot --export $Tag
    foreach ($field in $file.source.PSObject.Properties) {
        # English uses the built-in wizard labels. Japanese supplies its own.
        if ($Tag -eq 'en' -and $field.Name.StartsWith('ui.')) { continue }
        if ([string]::IsNullOrWhiteSpace($field.Value)) { continue }
        $value = $file.strings.($field.Name)
        if ([string]::IsNullOrWhiteSpace($value)) { throw "Missing translation: $Tag/$($field.Name)" }
        $pattern = '\{[a-z_]+\}'
        $expected = [regex]::Matches($field.Value, $pattern).Value | Sort-Object
        $actual = [regex]::Matches($value, $pattern).Value | Sort-Object
        if (($expected -join ',') -ne ($actual -join ',')) { throw "Check placeholders: $Tag/$($field.Name)" }
    }
}

function Test-InstallerPlans([string]$Package, $Project) {
    $policy = $Project.autoupdate
    if ($policy.executable -cne 'MoleShell.exe' -or $policy.timeout_secs -ne 15 -or !$policy.force_close) {
        throw 'Unexpected app shutdown or restart settings in the signed installer.'
    }
    # The current user may have an older, newer or identical version installed.
    # Language changes must leave the detected action and installation targets intact.
    $default = Invoke-RsInstaller plan $Package
    foreach ($locale in 'ko-KR', 'en-US', 'ja-JP') {
        $plan = Invoke-RsInstaller plan $Package --language $locale
        $tag = $locale.Split('-')[0]
        if ($tag -eq 'ko') {
            $description = $Project.app.description
            $notice = $policy.notice
            $review = ($Project.steps | Where-Object kind -eq 'review').body
        } else {
            $strings = $Project.localization.translations.$tag.strings
            $description = $strings.'app.description'
            $notice = $strings.'autoupdate.notice'
            $review = $strings.'step.review.body'
        }
        # Interactive maintenance displays the review step. Only --autoupdate
        # shows the separate notice. Both must warn about the same timeout.
        if (!$notice -or $review -cne $notice -or $notice -notmatch "(?<!\d)$($policy.timeout_secs)(?!\d)") {
            throw "Missing or inconsistent shutdown warning for $locale."
        }
        if ($plan.language -cne $tag -or $plan.app.description -cne $description) {
            throw "Unexpected installer translation for $locale."
        }
        if ($plan.app.id -ne $Project.app.id -or $plan.app.version -ne $Project.app.version -or
            $plan.scope -ne 'user' -or $plan.requires_admin -or $plan.action -ne $default.action -or
            $plan.directory -ne $default.directory -or
            (ConvertTo-Json $plan.registry -Depth 8) -cne (ConvertTo-Json $default.registry -Depth 8) -or
            (ConvertTo-Json $plan.shortcuts -Depth 8) -cne (ConvertTo-Json $default.shortcuts -Depth 8)) {
            throw "Unexpected installation plan for $locale."
        }
        Write-Host "Plan OK: $locale -> $($plan.language) ($($plan.action))"
    }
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
$previousEncoding = [Console]::OutputEncoding
$stage = $null
# Exclusive creation prevents a second build from overwriting our manifest.
# The language command replaces the file atomically on each import.
[IO.File]::Copy((Join-Path $PSScriptRoot 'installer.ko.json'), $manifest, $false)
try {
    $stage = New-Item -ItemType Directory -Path $inputs
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    Copy-Item -LiteralPath $publish -Destination $inputs -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $repo 'assets\mascot.png'), (Join-Path $repo 'assets\MoleShell.ico') -Destination $inputs

    foreach ($tag in 'en', 'ja') {
        $translations = Join-Path $PSScriptRoot "strings.$tag.json"
        Invoke-RsInstaller language $PSScriptRoot --import $translations | Out-Null
        Assert-WizardTranslation $tag
    }
    $langs = Invoke-RsInstaller language $PSScriptRoot
    if (($langs.languages -join ',') -ne 'ko,en,ja' -or !$langs.auto_detect -or !$langs.show_selector) {
        throw 'Expected Korean, English and Japanese with automatic detection and a language selector.'
    }
    Invoke-RsInstaller validate $PSScriptRoot | Out-Null
    $build = Invoke-RsInstaller build $PSScriptRoot
    $verified = Invoke-RsInstaller verify $build.output --certificate-sha256 $build.signature.certificate_sha256
    if ($verified.sha256 -ne $build.sha256) { throw 'Installer SHA-256 mismatch.' }
    $locales = $verified.project.localization
    if ($verified.project.wizard_language -ne 'ko' -or !$locales.auto_detect -or !$locales.show_selector -or
        ($locales.translations.PSObject.Properties.Name -join ',') -ne 'en,ja') {
        throw 'Missing language or selector in the signed installer.'
    }
    if ($Test) { Test-InstallerPlans $build.output $verified.project }
    Copy-Item -LiteralPath $build.output -Destination $output -Force
    if ((Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash -ne $verified.sha256) {
        throw 'Copied installer SHA-256 mismatch.'
    }
    Write-Host "Wizard languages: $($langs.languages -join ', ')"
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
        Remove-Item -LiteralPath $manifest
    }
}
