# Teste SOMENTE LEITURA do ManagerIA como administrador (não altera nada na máquina).
# Mede a leitura rápida pela MFT, a saúde do disco e os sensores, e grava o resultado em teste-admin.txt.
$out = 'C:\claude\ManagerIA\prototipo\teste-admin.txt'
& {
    $asm = [Reflection.Assembly]::LoadFrom('C:\claude\ManagerIA\bin\ManagerIA.exe')
    $BF = [Reflection.BindingFlags]'Static,Public,NonPublic'
    function T($n) { $asm.GetType("ManagerIA.$n") }
    function F($o, $f) { $o.GetType().GetField($f).GetValue($o) }
    "Administrador: " + ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

    "=== Check All (MFT) em C: ==="
    $s = [Activator]::CreateInstance((T 'DiskScanner'))
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $r = $s.Scan('C:\')
    $used = (Get-PSDrive C).Used
    "Método: {0} | Tempo: {1:N1} s | Total lido: {2:N1} GB | Usado no disco: {3:N1} GB | {4:N0} pastas | {5:N0} arquivos" -f (F $s 'Method'), $sw.Elapsed.TotalSeconds, ($r.Size/1GB), ($used/1GB), $s.Folders, $s.Files
    if ((F $s 'Fallback')) { "Motivo de não usar a MFT: " + (F $s 'Fallback') }
    "Maiores itens na raiz:"
    $r.Children | Sort-Object Size -Descending | Select-Object -First 8 | ForEach-Object { "   {0,-40} {1,8:N1} GB" -f $_.Name, ($_.Size/1GB) }
    "Conferência pasta a pasta de C:\Program Files: {0:N2} GB (MFT: {1:N2} GB)" -f ((Get-ChildItem 'C:\Program Files' -Recurse -File -Force -EA SilentlyContinue | Measure-Object Length -Sum).Sum/1GB), (($r.Children | Where-Object Name -eq 'Program Files').Size/1GB)

    "=== Saúde do disco ==="
    $h = (T 'HardwareInfo').GetMethod('Collect', $BF).Invoke($null, @())
    foreach ($d in (F $h 'Disks')) { $hh = F $d 'Health'; "  " + (F $d 'Model') + ": " + $hh.Summary() + " | ciclos " + (F $hh 'Cycles') + " | erros leitura " + (F $hh 'ReadErr') + " | gravação " + (F $hh 'WriteErr') }

    "=== Temperaturas (ACPI) ==="
    $live = (T 'Sensors').GetMethod('ReadLive', $BF).Invoke($null, @([long]0))
    "  " + ((F $live 'Temps') -join ', ')
} *>&1 | Out-File -FilePath $out -Encoding utf8
