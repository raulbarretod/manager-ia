Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm=[Reflection.Assembly]::LoadFile($args[0])
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false); $asm.GetType('ManagerIA.Theme').GetMethod('Apply').Invoke($null,@($false))
[Windows.Forms.Application]::EnableVisualStyles()
function Wait($ms){ $end=(Get-Date).AddMilliseconds($ms); while((Get-Date) -lt $end){[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20} }
$f=New-Object Windows.Forms.Form; $f.Show()
$info=[Activator]::CreateInstance($asm.GetType('ManagerIA.InfoPage'),[object[]]@($false)); $f.Controls.Add($info); Wait 2500
$Ui=$asm.GetType('ManagerIA.Ui'); $Sec=$asm.GetType('ManagerIA.Section'); $LB=$asm.GetType('ManagerIA.LogBox')
function T($n,[scriptblock]$b){ $sw=[Diagnostics.Stopwatch]::StartNew(); $r=& $b; "{0,-22} {1,6} ms" -f $n,$sw.ElapsedMilliseconds; return }
T 'Header' { $a=$null; $Ui.GetMethod('Header').Invoke($null,@('Atualizações',$a)) }
T 'Btn' { $Ui.GetMethod('Btn').Invoke($null,@('x','secondary')) }
T 'ToolTip' { (New-Object Windows.Forms.ToolTip).SetToolTip((New-Object Windows.Forms.Button),'x') }
T 'Section' { [Activator]::CreateInstance($Sec,[object[]]@('Windows Update')) }
T 'List' { $Ui.GetMethod('List').Invoke($null,@([string[]]@('a','b'),[int[]]@(84,16),$false)) }
T 'List check' { $Ui.GetMethod('List').Invoke($null,@([string[]]@('a','b','c','d'),[int[]]@(14,38,28,20),$true)) }
T 'TextBox' { New-Object Windows.Forms.TextBox -Property @{Multiline=$true} }
T 'LogBox' { [Activator]::CreateInstance($LB) }
T 'UpdatePage' { [Activator]::CreateInstance($asm.GetType('ManagerIA.UpdatePage')) }
