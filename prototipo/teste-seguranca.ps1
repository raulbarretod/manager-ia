$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$out = "$root\prototipo\teste-seguranca.txt"
& {
  $a = [Reflection.Assembly]::LoadFrom("$root\bin\ManagerIA.exe")
  $bf = [Reflection.BindingFlags]'Static,Public,NonPublic'
  $t = $a.GetType('ManagerIA.SecurityInfo')
  foreach ($c in $t.GetMethod('Run',$bf).Invoke($null,@())) { '[{0}] {1} | {2} | {3}' -f $c.Level, $c.Name, $c.Result, $c.Detail }
  'Nota de segurança (0-20): ' + $t.GetMethod('Score',$bf).Invoke($null,@(,$t.GetMethod('Run',$bf).Invoke($null,@())))
  'MpCmdRun: ' + $t.GetMethod('MpCmdRun',$bf).Invoke($null,@())
  'Ameaças 30 dias: ' + ($t.GetMethod('Threats',$bf).Invoke($null,@(30))).Count
  'Última atualização do Windows: ' + $a.GetType('ManagerIA.WinUpdate').GetMethod('LastInstall',$bf).Invoke($null,@())
} *>&1 | Out-File -FilePath $out -Encoding utf8
