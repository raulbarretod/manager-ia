# Compila o ManagerIA.exe com o compilador do .NET Framework 4.x que já vem no Windows.
# Uso:  powershell -ExecutionPolicy Bypass -File .\build.ps1
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$fw   = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path $fw)) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc  = Join-Path $fw 'csc.exe'
$res  = Join-Path $root 'resources'
$out  = Join-Path $root 'prototipo\testes\ManagerIA-diag.exe'
New-Item -ItemType Directory -Force (Join-Path $root 'bin') | Out-Null

# Ícone (gerado uma vez): o "M" da ManagerIA (resources\logo\manageria-m.png) em vários tamanhos, imagens PNG dentro do .ico.
$ico = Join-Path $res 'manageria.ico'
if (-not (Test-Path $ico)) {
    Add-Type -AssemblyName System.Drawing
    $src = [System.Drawing.Image]::FromFile((Join-Path $res 'logo\manageria-m.png'))
    $sizes = 16, 24, 32, 48, 64, 128, 256; $pngs = @()
    foreach ($s in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap $s, $s
        $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::Transparent)
        $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
        $k = [Math]::Min($s / $src.Width, $s / $src.Height); $w = [int]($src.Width * $k); $h = [int]($src.Height * $k)
        $g.DrawImage($src, [int](($s - $w) / 2), [int](($s - $h) / 2), $w, $h); $g.Dispose()
        $ms = New-Object System.IO.MemoryStream; $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $pngs += ,$ms.ToArray(); $bmp.Dispose()
    }
    $src.Dispose()
    $fs = [System.IO.File]::Create($ico); $bw = New-Object System.IO.BinaryWriter $fs
    $bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
    $off = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $d = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
        $bw.Write([Byte]$d); $bw.Write([Byte]$d); $bw.Write([Byte]0); $bw.Write([Byte]0)
        $bw.Write([UInt16]1); $bw.Write([UInt16]32); $bw.Write([UInt32]$pngs[$i].Length); $bw.Write([UInt32]$off); $off += $pngs[$i].Length
    }
    foreach ($p in $pngs) { $bw.Write($p) }
    $bw.Close()
}

# Todos os instaladores de resources\instaladores vão dentro do .exe (nome do recurso: ManagerIA.Inst.<arquivo>).
$inst = Get-ChildItem (Join-Path $res 'instaladores') -File
foreach ($f in 'OfficeSetup.exe') {
    if (-not ($inst | Where-Object Name -eq $f)) { throw "Falta o instalador resources\instaladores\$f" }
}
$resArgs = $inst | ForEach-Object { "/resource:$($_.FullName),ManagerIA.Inst.$($_.Name)" }
# Driver de temperatura PawnIO (instalador assinado + módulos de leitura Intel/AMD, licença LGPL 2.1 em COPYING)
$resArgs += "/resource:$(Join-Path $res 'logo\manageria-m.png'),ManagerIA.LogoM.png"
$resArgs += "/resource:$(Join-Path $res 'logo\manageria-texto.png'),ManagerIA.LogoTexto.png"
$resArgs += Get-ChildItem (Join-Path $res 'pawnio') -File | ForEach-Object { "/resource:$($_.FullName),ManagerIA.PawnIO.$($_.Name)" }

$src  = Get-ChildItem (Join-Path $root 'src') -Filter *.cs -Recurse | ForEach-Object { $_.FullName }
$refs = 'System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Management.dll',
        'System.DirectoryServices.dll','System.ServiceProcess.dll','Microsoft.CSharp.dll' | ForEach-Object { "/r:" + (Join-Path $fw $_) }

$cscArgs = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', "/out:$out",
          "/win32manifest:$(Join-Path $root 'app.manifest')", "/win32icon:$ico") + $resArgs + $refs + $src

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Falha na compilação (código $LASTEXITCODE)" }
$size = [math]::Round((Get-Item $out).Length / 1MB, 1)
Write-Host "OK: $out ($size MB)"

