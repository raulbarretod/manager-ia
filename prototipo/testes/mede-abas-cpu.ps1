Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm=[Reflection.Assembly]::LoadFile($args[0])
$Lt=$asm.GetType('ManagerIA.L'); $Th=$asm.GetType('ManagerIA.Theme')
$Lt.GetField('En').SetValue($null,$false); $Th.GetMethod('Apply').Invoke($null,@($false))
[Windows.Forms.Application]::EnableVisualStyles()
$types=[ordered]@{ info='InfoPage'; check='CheckAllPage'; clean='CleaningPage'; optimizer='OptimizerPage'; install='InstallPage'; uninstall='UninstallPage'; update='UpdatePage'; network='NetworkPage'; security='SecurityPage'; devices='DevicesPage'; sensors='SensorsPage'; admin='AdminPage' }
$me=[Diagnostics.Process]::GetCurrentProcess(); $n=[Environment]::ProcessorCount
foreach($k in $types.Keys){
  $f=New-Object Windows.Forms.Form; $f.Size=New-Object Drawing.Size 1000,760; $f.StartPosition='Manual'; $f.Location=New-Object Drawing.Point 30,30
  $T=$asm.GetType('ManagerIA.'+$types[$k]); $script:maxGap=0; $script:sumGap=0; $script:prev=[Diagnostics.Stopwatch]::StartNew(); $script:ctor=0
  $tm=New-Object Windows.Forms.Timer; $tm.Interval=50
  $tm.Add_Tick({ $g=$script:prev.ElapsedMilliseconds; if($g -gt $script:maxGap){$script:maxGap=$g}; if($g -gt 150){$script:sumGap+=$g}; $script:prev.Restart() })
  $stop=New-Object Windows.Forms.Timer; $stop.Interval=15000; $stop.Add_Tick({ $stop.Stop(); $tm.Stop(); $f.Close() })
  $f.Add_Shown({ $sw=[Diagnostics.Stopwatch]::StartNew(); $args0= if($k -eq 'info'){ ,$false } else { $null }; $p= if($k -eq 'info'){ [Activator]::CreateInstance($T,[object[]]@($false)) } else { [Activator]::CreateInstance($T) }; $p.Dock='Fill'; $f.Controls.Add($p); $script:ctor=$sw.ElapsedMilliseconds; $script:prev.Restart(); $tm.Start(); $stop.Start() })
  $me.Refresh(); $c0=$me.TotalProcessorTime; $t0=Get-Date
  [Windows.Forms.Application]::Run($f)
  $me.Refresh(); $cpu=($me.TotalProcessorTime-$c0).TotalMilliseconds/((Get-Date)-$t0).TotalMilliseconds/$n*100
  "{0,-10} criar {1,5} ms · tela travada: maior {2,5} ms, total {3,6} ms · CPU média {4,4:N1}% · CPU total {5,6:N0} ms" -f $k,$script:ctor,$script:maxGap,$script:sumGap,$cpu,($me.TotalProcessorTime-$c0).TotalMilliseconds
  $f.Dispose()
}
