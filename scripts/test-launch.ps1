# Windows packaging smoke test. Construct the WPF window without showing it or scanning.
[CmdletBinding()]
param([Parameter(Mandatory)][string[]]$Path)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
foreach ($entry in $Path) {
    $exe = (Resolve-Path -LiteralPath $entry).Path
    $inspect = [System.Diagnostics.ProcessStartInfo]::new($exe)
    $inspect.ArgumentList.Add('--verify-launch')
    $inspect.UseShellExecute = $false
    $inspect.CreateNoWindow = $true
    $inspect.WindowStyle = 'Hidden'
    $inspect.WorkingDirectory = [IO.Path]::GetTempPath()
    $inspect.Environment['DOTNET_DISABLE_GUI_ERRORS'] = '1'
    $process = [Diagnostics.Process]::Start($inspect)
    try {
        if (!$process.WaitForExit(45000)) {
            $process.Kill()
            throw "Startup timeout: $exe"
        }
        if ($process.ExitCode -ne 0) { throw "Startup failed: $exe ($($process.ExitCode))" }
    } finally { $process.Dispose() }

    # The generic Windows EXE icon also loads successfully. Check our two brand colors.
    $icon = [Drawing.Icon]::ExtractAssociatedIcon($exe)
    $image = $icon.ToBitmap()
    try {
        $amber = 0
        $navy = 0
        for ($y = 0; $y -lt $image.Height; $y++) {
            for ($x = 0; $x -lt $image.Width; $x++) {
                $pixel = $image.GetPixel($x,$y)
                if ($pixel.R -gt 210 -and $pixel.G -gt 120 -and $pixel.B -lt 130) { $amber++ }
                if ($pixel.R -lt 50 -and $pixel.B -gt 25 -and $pixel.B -lt 85) { $navy++ }
            }
        }
        if ($amber -lt 8 -or $navy -lt 8) { throw "Missing AmberToolbox icon: $exe" }
        Write-Output "WPF startup and icon verified: $exe"
    } finally {
        $image.Dispose()
        $icon.Dispose()
    }
}
