Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm=[Reflection.Assembly]::LoadFile($args[0]); $page=$args[1]
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$Lt=$asm.GetType('ManagerIA.L'); $Th=$asm.GetType('ManagerIA.Theme'); $MF=$asm.GetType('ManagerIA.MainForm')
$Lt.GetField('En').SetValue($null,$false); $Th.GetMethod('Apply').Invoke($null,@($false))
[Windows.Forms.Application]::EnableVisualStyles()
$f=[Activator]::CreateInstance($MF,$true); $f.StartPosition='Manual'; $f.Location=New-Object Drawing.Point 40,40; $f.Size=New-Object Drawing.Size 1196,799
$me=[Diagnostics.Process]::GetCurrentProcess(); $script:last=$me.TotalProcessorTime; $script:t0=Get-Date; $script:lt=Get-Date; $n=[Environment]::ProcessorCount
$out=New-Object Collections.ArrayList
$tm=New-Object Windows.Forms.Timer; $tm.Interval=5000
$tm.Add_Tick({ $me.Refresh(); $now=Get-Date; $cpu=($me.TotalProcessorTime-$script:last).TotalMilliseconds/(($now-$script:lt).TotalMilliseconds*$n)*100; [void]$out.Add(("{0,3:N0}s  CPU {1,5:N1}%  memória {2:N0} MB  threads {3}" -f ($now-$script:t0).TotalSeconds,$cpu,($me.WorkingSet64/1MB),$me.Threads.Count)); $script:last=$me.TotalProcessorTime; $script:lt=$now; if(($now-$script:t0).TotalSeconds -ge 60){ $tm.Stop(); [Windows.Forms.Application]::ExitThread() } })
$f.Add_Shown({ $MF.GetMethod('StartMode',[Reflection.BindingFlags]'NonPublic,Instance').Invoke($f,@('Verification')); if($page){ $MF.GetMethod('ShowPage',[Reflection.BindingFlags]'NonPublic,Instance').Invoke($f,@($page)) }; $tm.Start() })
$f.Add_FormClosing({ param($s,$e) })
[Windows.Forms.Application]::Run($f)
$out

