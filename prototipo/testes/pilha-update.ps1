Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Threading; using System.Diagnostics;
public static class Pilha {
  public static string Result = ""; static Thread target; static ManualResetEvent go = new ManualResetEvent(false);
  public static void Start(Thread t) { target = t; var w = new Thread(() => { go.WaitOne(); Thread.Sleep(5000);
#pragma warning disable 618
      try { target.Suspend(); try { Result = new StackTrace(target, false).ToString(); } finally { target.Resume(); } } catch (Exception e) { Result = "erro: " + e.Message; }
#pragma warning restore 618
    }); w.IsBackground = true; w.Start(); }
  public static void Arm() { go.Set(); }
}
"@
[Pilha]::Start([Threading.Thread]::CurrentThread)
$asm=[Reflection.Assembly]::LoadFile($args[0])
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false); $asm.GetType('ManagerIA.Theme').GetMethod('Apply').Invoke($null,@($false))
[Windows.Forms.Application]::EnableVisualStyles()
function Wait($ms){ $end=(Get-Date).AddMilliseconds($ms); while((Get-Date) -lt $end){[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20} }
$f=New-Object Windows.Forms.Form; $f.Show()
$info=[Activator]::CreateInstance($asm.GetType('ManagerIA.InfoPage'),[object[]]@($false)); $f.Controls.Add($info); Wait 2500
$p=[Activator]::CreateInstance($asm.GetType('ManagerIA.UninstallPage')); $f.Controls.Add($p); $p.CreateControl(); Wait 300
[Pilha]::Arm()
$sw=[Diagnostics.Stopwatch]::StartNew(); $p=[Activator]::CreateInstance($asm.GetType('ManagerIA.UpdatePage')); $f.Controls.Add($p); $p.CreateControl(); "UpdatePage: {0} ms" -f $sw.ElapsedMilliseconds
Start-Sleep -Milliseconds 6000
[Pilha]::Result
