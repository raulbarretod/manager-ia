Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm=[Reflection.Assembly]::LoadFile($args[0])
$NT=$asm.GetType('ManagerIA.NetTools'); $LB=$asm.GetType('ManagerIA.LogBox')
$log=[Activator]::CreateInstance($LB); $null=$log.Handle
$ad=$NT.GetMethod('Adapters').Invoke($null,$null); $main=$null; foreach($a in $ad){ if($a.Gateways.Count -gt 0 -and -not $a.Vpn){ $main=$a; break } }
function T($n,[scriptblock]$b){ $sw=[Diagnostics.Stopwatch]::StartNew(); $null=& $b; "{0,-12} {1,7} ms" -f $n,$sw.ElapsedMilliseconds }
T 'Chain' { $NT.GetMethod('Chain').Invoke($null,([object[]]@($main))) }
T 'Services' { $NT.GetMethod('Services').Invoke($null,([object[]]@(,$ad))) }
T 'Quality' { $NT.GetMethod('Quality').Invoke($null,([object[]]@($main))) }
T 'DnsSpeed' { $NT.GetMethod('DnsSpeed').Invoke($null,([object[]]@($main))) }
T 'Route' { $NT.GetMethod('Route').Invoke($null,@('8.8.8.8',$log)) }
T 'SpeedTest' { $NT.GetMethod('SpeedTest').Invoke($null,@($log)) }

