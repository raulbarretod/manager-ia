Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition 'using System; using System.Reflection; using System.Threading; public static class Run { public static void Bg(MethodInfo m, object a){ new Thread(() => { try { m.Invoke(null, new object[]{a}); } catch {} }) { IsBackground = true }.Start(); } }'
$asm=[Reflection.Assembly]::LoadFile($args[0]); $mode=$args[1]
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false); $asm.GetType('ManagerIA.Theme').GetMethod('Apply').Invoke($null,@($false))
[Windows.Forms.Application]::EnableVisualStyles()
$u=$asm.GetType('ManagerIA.UserContext').GetMethod('Get').Invoke($null,$null)
if($mode -eq 'list'){ [Run]::Bg($asm.GetType('ManagerIA.Uninstaller').GetMethod('List'), $u); Start-Sleep -Milliseconds 300 }
if($mode -eq 'page'){ $p0=[Activator]::CreateInstance($asm.GetType('ManagerIA.UninstallPage')); Start-Sleep -Milliseconds 300 }
$sw=[Diagnostics.Stopwatch]::StartNew(); $p=[Activator]::CreateInstance($asm.GetType('ManagerIA.UpdatePage')); "{0}: UpdatePage {1} ms" -f $mode,$sw.ElapsedMilliseconds
$sw=[Diagnostics.Stopwatch]::StartNew(); $l=$asm.GetType('ManagerIA.Uninstaller').GetMethod('List').Invoke($null,@($u)); "Uninstaller.List sozinho: {0} ms · {1} programas" -f $sw.ElapsedMilliseconds, $l.Count
