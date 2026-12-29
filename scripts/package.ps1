# Requires PowerShell 7+. Use a clean working tree for a public release.
[CmdletBinding()]
param(
    [string]$Source,
    [string]$Destination = (Join-Path $PSScriptRoot '..\artifacts\release')
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $root
$version = ([xml](Get-Content -Raw -LiteralPath 'Directory.Build.props')).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid project version' }
$release = (Get-Content -Raw -LiteralPath '.github\release-version.txt').Trim()
if ($release -ne "v$version") { throw 'Release marker and project version disagree' }
if (!(Test-Path -LiteralPath "docs\releases\$release.md")) { throw 'Release notes missing' }
if (!(Select-String -LiteralPath install.cmd -SimpleMatch "\AmberToolbox\$version" -Quiet)) { throw 'Installer version disagrees' }
$target = [IO.Directory]::CreateDirectory($Destination).FullName
$name = "AmberToolbox-$version-win-x64"
$zip = Join-Path $target "$name.zip"
$hashFile = "$zip.sha256"
$exe = Join-Path $target "$name.exe"
if ((Test-Path -LiteralPath $zip) -or (Test-Path -LiteralPath $hashFile) -or (Test-Path -LiteralPath $exe) -or (Test-Path -LiteralPath "$exe.sha256")) { throw 'Existing package. Choose a new -Destination.' }

# Publish into an empty staging directory, never the interactive dist folder.
$stage = Join-Path $root ('artifacts\stage-' + [guid]::NewGuid().ToString('N'))
$package = Join-Path $stage 'AmberToolbox'
$dist = Join-Path $package 'dist'
[void][IO.Directory]::CreateDirectory($dist)
$restore = @()
if ($Source) { $restore = @('--source', $Source) }
foreach ($project in 'App','Cli') {
    dotnet publish "src\AmberToolbox.$project" -p:AmberRootLauncher=true -c Release -r win-x64 --self-contained true -o $dist @restore -p:DebugType=None -p:DebugSymbols=false -p:ContinuousIntegrationBuild=true
    if ($LASTEXITCODE) { throw "Could not publish $project" }
}
foreach ($file in 'AmberToolbox.exe','amber.exe','hostfxr.dll','coreclr.dll','PresentationFramework.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $dist $file))) { throw "Missing $file" }
}
$meta = & (Join-Path $dist 'amber.exe') --version --json | ConvertFrom-Json
if ($LASTEXITCODE -or $meta.version -ne $version) { throw 'CLI version mismatch' }
$spec = & (Join-Path $dist 'amber.exe') describe --json | ConvertFrom-Json
if ($LASTEXITCODE -or $spec.commands.check -notmatch '--share') { throw 'Missing CLI contract' }

# The standalone download must not depend on the package or its dist directory.
$standalone = Join-Path $stage 'standalone'
dotnet publish src/AmberToolbox.App -c Release -r win-x64 --self-contained true -o $standalone @restore `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None -p:DebugSymbols=false -p:ContinuousIntegrationBuild=true
if ($LASTEXITCODE) { throw 'Standalone publish failed' }
if (@(Get-ChildItem -LiteralPath $standalone -File -Recurse).Count -ne 1) { throw 'Unexpected standalone files' }
$single = Join-Path $standalone 'AmberToolbox.exe'
& ./scripts/test-launch.ps1 -Path (Join-Path $package 'AmberToolbox.exe'),$single
Copy-Item -LiteralPath src/AmberToolbox.App/Amber.ico -Destination (Join-Path $dist 'AmberToolbox.ico')

# Only these repository files are shipped alongside the dotnet publish output.
$files = @('README.md','README.en.md','CHANGELOG.md','LICENSE','THIRD-PARTY-NOTICES.md','SECURITY.md','CONTRIBUTING.md',
 'start-gui.cmd','amber.cmd','install.cmd','docs\automation.md','docs\testing.md','docs\roadmap.md','docs\releasing.md','docs\images\amber.png','docs\images\overview.png',
 'docs\images\live.png','docs\images\live-dark.png','docs\images\layout-editor.png','docs\images\overlay.png',
 'docs\images\diagnostics.png',"docs\releases\$release.md",'examples\inventory.py','examples\mcp.json','examples\rules.json','examples\smoke.ps1',
 'notices\dotnet-MIT.txt','notices\dotnet-third-party.txt','notices\windowsdesktop-runtime-license.txt',
 'notices\core-runtime-license.txt','notices\core-runtime-third-party.txt')
foreach ($relative in $files) {
    $path = Join-Path $package $relative
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $path))
    Copy-Item -LiteralPath (Join-Path $root $relative) -Destination $path
}
Copy-Item -LiteralPath (Join-Path $package 'notices') -Destination $dist -Recurse
Copy-Item -LiteralPath 'LICENSE','THIRD-PARTY-NOTICES.md' -Destination $dist
$unexpected = Get-ChildItem -LiteralPath $package -Recurse -Force -File | Where-Object {
    $_.Name -match '(?i)\.(pdb|log|csv|jsonl|html|pdf|dmp|bak|local\.json)$|^(snapshot-|monitor-|inspection-)|(^\.env)'
}
if ($unexpected) { throw "Unexpected data in package: $($unexpected.Name -join ', ')" }
[IO.Compression.ZipFile]::CreateFromDirectory($package,$zip,[IO.Compression.CompressionLevel]::Optimal,$true)
Copy-Item -LiteralPath $single -Destination $exe
foreach ($asset in $zip, $exe) {
    $sha = (Get-FileHash -Algorithm SHA256 -LiteralPath $asset).Hash.ToLowerInvariant()
    $line = "$sha  $([IO.Path]::GetFileName($asset))"
    Set-Content -LiteralPath "$asset.sha256" -Value $line -Encoding ascii
    Write-Output $line
}
