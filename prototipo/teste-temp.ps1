# Teste SOMENTE LEITURA da temperatura da CPU pelo PawnIO (como administrador).
$out = 'C:\claude\ManagerIA\prototipo\teste-temp.txt'
& {
    $a = [Reflection.Assembly]::LoadFrom('C:\claude\ManagerIA\bin\ManagerIA.exe')
    $bf = [Reflection.BindingFlags]'Static,Public,NonPublic'
    $t = $a.GetType('ManagerIA.CpuTemp')
    "Instalado: " + $t.GetProperty('Installed', $bf).GetValue($null)
    for ($i = 1; $i -le 6; $i++) {
        $v = $t.GetMethod('Read', $bf).Invoke($null, @())
        "Leitura {0}: {1} °C  {2}" -f $i, $v, $t.GetField('Status', $bf).GetValue($null)
        Start-Sleep -Milliseconds 700
    }
    "TjMax: " + $t.GetField('tjMax', $bf).GetValue($null)
} *>&1 | Out-File -FilePath $out -Encoding utf8
