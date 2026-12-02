# Diagnóstico SOMENTE LEITURA da leitura da MFT no C: (como administrador).
$out = 'C:\claude\ManagerIA\prototipo\teste-mft.txt'
& {
    "--- fsutil fsinfo ntfsinfo C:"
    fsutil fsinfo ntfsinfo C:
    "--- fsutil fsinfo volumeinfo C:"
    fsutil fsinfo volumeinfo C:
    "--- BitLocker"
    try { (Get-BitLockerVolume -MountPoint C: -EA Stop) | Select-Object VolumeStatus, ProtectionStatus, EncryptionMethod | Format-List | Out-String } catch { "sem informação: " + $_.Exception.Message }
    "--- passos em C#"
    Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class MftProbe {
  [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sec, uint d, uint f, IntPtr t);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool DeviceIoControl(SafeFileHandle h, uint c, IntPtr i, int isz, byte[] o, int osz, out int r, IntPtr ov);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool ReadFile(SafeFileHandle h, byte[] b, int n, out int r, IntPtr ov);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool SetFilePointerEx(SafeFileHandle h, long d, out long np, uint m);
  public static string Run(uint access) {
    var sb = new System.Text.StringBuilder();
    using (var h = CreateFileW(@"\\.\C:", access, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) {
      sb.AppendLine("acesso 0x" + access.ToString("X") + " CreateFile: " + (h.IsInvalid ? "ERRO " + Marshal.GetLastWin32Error() : "ok"));
      if (h.IsInvalid) return sb.ToString();
      var vd = new byte[96]; int ret;
      bool ok = DeviceIoControl(h, 0x00090064, IntPtr.Zero, 0, vd, vd.Length, out ret, IntPtr.Zero);
      sb.AppendLine("FSCTL_GET_NTFS_VOLUME_DATA: " + (ok ? "ok (" + ret + " bytes)" : "ERRO " + Marshal.GetLastWin32Error()));
      if (!ok) return sb.ToString();
      int cluster = BitConverter.ToInt32(vd, 44), rec = BitConverter.ToInt32(vd, 48);
      long lcn = BitConverter.ToInt64(vd, 64), valid = BitConverter.ToInt64(vd, 56);
      sb.AppendLine("cluster " + cluster + " | registro " + rec + " | MFT LCN " + lcn + " | MFT válida " + valid);
      long np; ok = SetFilePointerEx(h, lcn * cluster, out np, 0);
      sb.AppendLine("SetFilePointerEx: " + (ok ? "ok" : "ERRO " + Marshal.GetLastWin32Error()));
      var buf = new byte[cluster]; int rd;
      ok = ReadFile(h, buf, cluster, out rd, IntPtr.Zero);
      sb.AppendLine("ReadFile: " + (ok ? "ok (" + rd + " bytes) assinatura " + System.Text.Encoding.ASCII.GetString(buf, 0, 4) : "ERRO " + Marshal.GetLastWin32Error()));
    }
    return sb.ToString();
  }
}
'@
    [MftProbe]::Run(0x80000000)
    [MftProbe]::Run(0x80000000 -bor 0x40000000)
    [MftProbe]::Run(0x1)
} *>&1 | Out-File -FilePath $out -Encoding utf8
