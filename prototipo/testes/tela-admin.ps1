$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); }'
$asm=[Reflection.Assembly]::LoadFile($args[0])
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$Lt=$asm.GetType('ManagerIA.L'); $Th=$asm.GetType('ManagerIA.Theme'); $MF=$asm.GetType('ManagerIA.MainForm'); $AU=$asm.GetType('ManagerIA.AdminUser')
$Lt.GetField('En').SetValue($null,$false); $Th.GetMethod('Apply').Invoke($null,@($false))
foreach($n in 'suporte','a/b','12345678901234567890X',$env:COMPUTERNAME){ "nome '{0}': {1}" -f $n, $AU.GetMethod('NameProblem').Invoke($null,@($n)) }
[Windows.Forms.Application]::EnableVisualStyles()
function Wait($ms){ $end=(Get-Date).AddMilliseconds($ms); while((Get-Date) -lt $end){[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20} }
$f=[Activator]::CreateInstance($MF,$true); $f.StartPosition='Manual'; $f.Location=New-Object Drawing.Point 40,40; $f.Size=New-Object Drawing.Size 1196,799; $f.TopMost=$true; $f.Show()
$MF.GetMethod('StartMode',$bf).Invoke($f,@('Onboarding')); Wait 1500
$pg=$MF.GetField('pages',$bf).GetValue($f)['admin']; $T=$pg.GetType()
function Shot($n){ Wait 900; [W]::SetForegroundWindow($f.Handle) | Out-Null; Wait 300; $b=New-Object Drawing.Bitmap $f.Width,$f.Height; $g=[Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($f.Location,[Drawing.Point]::Empty,$f.Size); $g.Dispose(); $b.Save("$root\prototipo\telas\$n.png"); $b.Dispose() }
Shot 'v112-admin-vazio'
$T.GetField('nameBox',$bf).GetValue($pg).Text='suporte.ti'; $T.GetField('passBox',$bf).GetValue($pg).Text='Exemplo#123'; $T.GetField('pass2Box',$bf).GetValue($pg).Text='Exemplo#12'
Shot 'v112-admin-diferente'
"botao (senhas diferentes): " + $T.GetField('go',$bf).GetValue($pg).Enabled
$T.GetField('pass2Box',$bf).GetValue($pg).Text='Exemplo#123'; $T.GetField('neverRb',$bf).GetValue($pg).Checked=$true
Shot 'v112-admin-pronto'
"botao (tudo certo): " + $T.GetField('go',$bf).GetValue($pg).Enabled
$f.Close()
