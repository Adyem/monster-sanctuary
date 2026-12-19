param([Parameter(Mandatory)][string]$Image)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$frame = [Drawing.Bitmap]::new((Resolve-Path -LiteralPath $Image).Path)
try {
    # Calibrated against the English 1920x1200 captures. Measure actual pixels,
    # not the font's estimated bounds used by the mod to size the panel.
    if ($frame.Width -ne 1920 -or $frame.Height -ne 1200) {
        Write-Warning "Inspect smith padding manually at $($frame.Width)x$($frame.Height)."
        return
    }
    # Sample the frame itself: a full-width text line can cover the margin.
    function InPanel([int]$y) {
        $c = $frame.GetPixel(389, $y)
        return ($c.R -ge 80 -and $c.R -le 125 -and $c.B -gt $c.R)
    }
    $top = $bottom = 560
    while ($top -gt 0 -and (InPanel ($top - 1))) { $top-- }
    while ($bottom -lt 1199 -and (InPanel ($bottom + 1))) { $bottom++ }
    if ($bottom - $top -lt 200) { throw "Cannot locate smith panel in $Image" }
    # Include the strip immediately outside the panel, but not the title.
    $ink = foreach ($y in ($top - 16)..($bottom + 16)) {
        for ($x = 720; $x -lt 1200; $x += 3) {
            $c = $frame.GetPixel($x, $y)
            if ($c.R -gt 220 -and $c.G -gt 220 -and $c.B -gt 220) { $y; break }
        }
    }
    if (!$ink) { throw "No smith result text detected in $Image" }
    $above = $ink[0] - $top
    $below = $bottom - $ink[-1]
    if ($above -lt 8 -or $below -lt 8) {
        throw "Smith text too close to border: top $above px, bottom $below px in $Image"
    }
    $edges = (390..399) + (1520..1529)
    foreach ($y in $top..$bottom) {
        foreach ($x in $edges) {
            $c = $frame.GetPixel($x, $y)
            if ($c.R -gt 220 -and $c.G -gt 220 -and $c.B -gt 220) {
                throw "Smith text touches side margin at ($x,$y) in $Image"
            }
        }
    }
    Write-Host "Smith result padding: top $above px, bottom $below px, side margins clear."
} finally {
    $frame.Dispose()
}
