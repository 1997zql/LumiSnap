# Windows PowerShell 5.1 or PowerShell 7 on Windows x64. Build without a NuGet restore.
param([switch]$Tests, [scriptblock]$Compiler)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$meta = Join-Path $env:WINDIR 'System32\WinMetadata'
$outDir = Join-Path $root 'dist'
$obj = Join-Path $root 'obj'
[void](New-Item -ItemType Directory -Force -Path $outDir,$obj)
Add-Type -AssemblyName System.Drawing

function New-LumiIcon([string]$Destination) {
    $sizes = @(16,20,24,32,40,48,64,128,256)
    $frames = foreach ($s in $sizes) {
        $bmp = [Drawing.Bitmap]::new($s,$s)
        $g = [Drawing.Graphics]::FromImage($bmp)
        $path = [Drawing.Drawing2D.GraphicsPath]::new()
        $p = [Drawing.Pen]::new([Drawing.Color]::White,5.8)
        $bg = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(0,103,106))
        $dot = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(164,249,196))
        $ms = [IO.MemoryStream]::new()
        try {
            $g.SmoothingMode = 'AntiAlias'
            $g.PixelOffsetMode = 'Half'
            $g.ScaleTransform(($s / 64.0),($s / 64.0))
            $path.AddArc(1,1,28,28,180,90)
            $path.AddArc(35,1,28,28,270,90)
            $path.AddArc(35,35,28,28,0,90)
            $path.AddArc(1,35,28,28,90,90)
            $path.CloseFigure()
            $g.FillPath($bg,$path)
            $p.StartCap='Round'
            $p.EndCap='Round'
            $p.LineJoin='Round'
            $g.DrawLines($p,[Drawing.Point[]]@([Drawing.Point]::new(15,33),[Drawing.Point]::new(15,16),[Drawing.Point]::new(32,16)))
            $g.DrawLines($p,[Drawing.Point[]]@([Drawing.Point]::new(32,48),[Drawing.Point]::new(49,48),[Drawing.Point]::new(49,31)))
            $g.FillEllipse($dot,25,25,14,14)
            $bmp.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
            ,$ms.ToArray()
        } finally {
            foreach($resource in @($ms,$dot,$bg,$p,$path,$g,$bmp)) { $resource.Dispose() }
        }
    }
    $writer = [IO.BinaryWriter]::new([IO.File]::Create($Destination))
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        for ($i=0; $i -lt $sizes.Count; $i++) {
            $writer.Write([byte]($sizes[$i] % 256))
            $writer.Write([byte]($sizes[$i] % 256))
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]$frames[$i].Length)
            $writer.Write([int]$offset)
            $offset += $frames[$i].Length
        }
        foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
    } finally { $writer.Dispose() }
}
New-LumiIcon "$obj\app.ico"
$binary = if ($Tests) { "$obj\LumiSnap.Tests.exe" } else { "$outDir\$([char]0x8f7b)$([char]0x622a).exe" }
$params = @('/nologo','/utf8output','/target:winexe','/optimize+','/platform:x64','/warn:4','/codepage:65001',"/out:$binary","/win32manifest:$root\app.manifest","/win32icon:$obj\app.ico")
$params += @('System.Runtime.dll','System.Runtime.WindowsRuntime.dll','System.Runtime.InteropServices.WindowsRuntime.dll','System.Drawing.dll','System.Windows.Forms.dll') | ForEach-Object { "/r:$fw\$_" }
$params += @('Foundation','Media','Graphics','Globalization','Storage') | ForEach-Object { "/r:$meta\Windows.$_.winmd" }
$params += Get-ChildItem "$root\src\*.cs" | Select-Object -ExpandProperty FullName
if ($Tests) {
    $params[2] = '/target:exe'
    $params += '/main:LumiSnap.Checks'
    $params += Get-ChildItem "$root\tests\*.cs" | Select-Object -ExpandProperty FullName
}
if ($Compiler) { & $Compiler "$fw\csc.exe" $params }
else {
    & "$fw\csc.exe" @params
    if ($LASTEXITCODE -ne 0) { throw 'C# compilation failed' }
}
Get-Item -LiteralPath $binary | Select-Object FullName,Length
