# Suttogás fordítása a Windowsba épített C# fordítóval. Semmit nem kell telepíteni.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$md = "$env:WINDIR\System32\WinMetadata"
$icon = Join-Path $here 'src\suttogas.ico'

if (-not (Test-Path $icon)) {
    # Ikon: az elhalkuló hang jele (src\Options.cs, Logo), sötét lapon.
    Add-Type -AssemblyName System.Drawing
    $b = New-Object System.Drawing.Bitmap 256, 256
    $g = [System.Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddArc(8, 8, 120, 120, 180, 90); $p.AddArc(128, 8, 120, 120, 270, 90); $p.AddArc(128, 128, 120, 120, 0, 90); $p.AddArc(8, 128, 120, 120, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(38, 40, 47))), $p)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(154, 217, 198)), 18; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $i = 0; foreach ($h in 24, 64, 44, 26, 9, 0.1) { $x = 56 + 29 * $i; $pen.Color = [System.Drawing.Color]::FromArgb([int](255 * (1 - $i * 0.09)), 154, 217, 198); $g.DrawLine($pen, [single]$x, [single](128 - $h), [single]$x, [single](128 + $h)); $i++ }
    $ms = New-Object System.IO.MemoryStream; $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $png = $ms.ToArray()
    $w = New-Object System.IO.BinaryWriter ([System.IO.File]::Create($icon))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]1); $w.Write([byte[]](0, 0, 0, 0)); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$png.Length); $w.Write([uint32]22); $w.Write($png); $w.Close()
}

$winrt = 'Foundation', 'UI', 'System', 'Graphics', 'Media', 'Storage', 'Globalization' | ForEach-Object { "/r:$md\Windows.$_.winmd" }
$src = (Get-ChildItem (Join-Path $here 'src') -Filter *.cs).FullName
& "$fw\csc.exe" /nologo /nowarn:649,169,414 /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$here\Suttogas.exe" "/win32icon:$icon" "/win32manifest:$here\src\app.manifest" `
    "/r:$fw\System.Runtime.dll" "/r:$fw\System.Runtime.InteropServices.WindowsRuntime.dll" "/r:$fw\System.Runtime.WindowsRuntime.dll" "/r:$fw\System.Numerics.dll" "/r:$fw\System.Numerics.Vectors.dll" `
    $winrt /r:System.Drawing.dll $src
if ($LASTEXITCODE -ne 0) { throw 'A fordítás nem sikerült.' }
'<?xml version="1.0"?><configuration><runtime><gcConcurrent enabled="false"/></runtime><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8"/></startup></configuration>' | Set-Content "$here\Suttogas.exe.config" -Encoding utf8
"Kész: $here\Suttogas.exe"
