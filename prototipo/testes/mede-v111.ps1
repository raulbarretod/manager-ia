$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm=[Reflection.Assembly]::LoadFile($args[0])
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$Lt=$asm.GetType('ManagerIA.L'); $Th=$asm.GetType('ManagerIA.Theme'); $MF=$asm.GetType('ManagerIA.MainForm')
$Lt.GetField('En').SetValue($null,$false); $Th.GetMethod('Apply').Invoke($null,@($false))
[Windows.Forms.Application]::EnableVisualStyles()
function Wait($ms){ $end=(Get-Date).AddMilliseconds($ms); while((Get-Date) -lt $end){[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20} }
$sw=[Diagnostics.Stopwatch]::StartNew()
$f=[Activator]::CreateInstance($MF,$true); $f.WindowState='Normal'; $f.Size=New-Object Drawing.Size 1196,799; $f.Show(); [Windows.Forms.Application]::DoEvents()
"abrir janela: {0} ms" -f $sw.ElapsedMilliseconds
$b=New-Object Drawing.Bitmap $f.Width,$f.Height; $f.DrawToBitmap($b,(New-Object Drawing.Rectangle 0,0,$f.Width,$f.Height)); $b.Save("$root\prototipo\telas\v111-inicial.png"); $b.Dispose()
$sw.Restart(); $MF.GetMethod('StartMode',$bf).Invoke($f,@('Verification')); [Windows.Forms.Application]::DoEvents(); "StartMode: {0} ms" -f $sw.ElapsedMilliseconds
Wait 9000
"abas montadas em segundo plano: " + $MF.GetField('pages',$bf).GetValue($f).Count + " de 12"
foreach($id in 'check','clean','optimizer','install','uninstall','update','network','security','devices','sensors','admin','info'){
  $sw.Restart(); $MF.GetMethod('ShowPage',$bf).Invoke($f,@($id)); $f.Update(); "aba {0}: {1} ms" -f $id, $sw.ElapsedMilliseconds }
$sw.Restart(); $f.Size=New-Object Drawing.Size 1000,700; $f.Update(); $f.Size=New-Object Drawing.Size 1196,799; $f.Update(); "redimensionar 2x: {0} ms" -f $sw.ElapsedMilliseconds; $b=New-Object Drawing.Bitmap $f.Width,$f.Height; $f.DrawToBitmap($b,(New-Object Drawing.Rectangle 0,0,$f.Width,$f.Height)); $b.Save("$root\prototipo\telas\v111-info.png"); $b.Dispose()
$f.Hide()
$SI=$asm.GetType('ManagerIA.SecurityInfo')
$sw.Restart(); $null=$SI.GetMethod('Run',[Type[]]@([bool])).Invoke($null,@($true)); "SecurityInfo.Run (nova leitura): {0} ms" -f $sw.ElapsedMilliseconds
$sw.Restart(); $null=$SI.GetMethod('Run',[Type[]]@([bool])).Invoke($null,@($false)); "SecurityInfo.Run (guardada): {0} ms" -f $sw.ElapsedMilliseconds
$NT=$asm.GetType('ManagerIA.NetTools'); $ad=$NT.GetMethod('Adapters').Invoke($null,$null); $main=$null; foreach($a in $ad){ if($a.Gateways.Count -gt 0 -and -not $a.Vpn){ $main=$a; break } }
$sw.Restart(); $null=$NT.GetMethod('Chain').Invoke($null,([object[]]@($main))); "Chain: {0} ms" -f $sw.ElapsedMilliseconds
$sw.Restart(); $null=$NT.GetMethod('Quality').Invoke($null,([object[]]@($main))); "Quality: {0} ms" -f $sw.ElapsedMilliseconds

