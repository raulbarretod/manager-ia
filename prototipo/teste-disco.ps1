$out = 'C:\claude\ManagerIA\prototipo\teste-disco.txt'
& {
  $a = [Reflection.Assembly]::LoadFrom('C:\claude\ManagerIA\bin\ManagerIA.exe')
  $bf = [Reflection.BindingFlags]'Static,Public,NonPublic'
  $h = $a.GetType('ManagerIA.HardwareInfo').GetMethod('Get', $bf).Invoke($null, @($true))
  foreach ($d in $h.Disks) {
    $x = $d.Health
    'Disco: ' + $d.Model + ' : ' + [math]::Round($d.Size/1e9,1) + ' GB'
    foreach ($f in 'Status','Life','Temp','Firmware','Serial','Interface','Transfer','Standard','Features','ReadGB','WrittenGB','Rotation','Cycles','Hours','UnsafeShutdowns','MediaErrors','Spare','FromNvme') { '  {0,-16} {1}' -f $f, $x.GetType().GetField($f).GetValue($x) }
    '  Notas: ' + ($x.Notes -join '; ')
  }
} *>&1 | Out-File -FilePath $out -Encoding utf8
