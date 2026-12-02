using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ManagerIA
{
    // Leitura rápida de um disco NTFS direto da tabela mestre de arquivos (MFT), como o WizTree.
    // Precisa de administrador. Se algo não bater, quem chama volta para a leitura pasta a pasta.
    static class MftScanner
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inBuf, int inSize, byte[] outBuf, int outSize, out int ret, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "DeviceIoControl")]
        static extern bool DeviceIoControlB(SafeFileHandle h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int ret, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(SafeFileHandle h, byte[] buf, int n, out int read, IntPtr ov);
        const uint FsctlGetNtfsFileRecord = 0x00090068;
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFilePointerEx(SafeFileHandle h, long dist, out long newPos, uint method);

        const uint FsctlGetNtfsVolumeData = 0x00090064;
        const long BigFile = 256L * 1024 * 1024;

        static void ReadAt(SafeFileHandle h, long offset, byte[] buf, int n)
        {
            long np;
            if (!SetFilePointerEx(h, offset, out np, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
            int read;
            if (!ReadFile(h, buf, n, out read, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (read != n) throw new IOException("Leitura incompleta da MFT.");
        }

        // Corrige a proteção de setores do registro (update sequence array).
        static bool Fixup(byte[] b, int pos, int recSize, int sector)
        {
            int usaOff = BitConverter.ToUInt16(b, pos + 4), usaCount = BitConverter.ToUInt16(b, pos + 6);
            if (usaOff + usaCount * 2 > recSize || usaCount < 2) return false;
            ushort usn = BitConverter.ToUInt16(b, pos + usaOff);
            // confere tudo antes de alterar (se já estiver corrigido, não mexe)
            for (int i = 1; i < usaCount; i++)
            {
                int p = pos + i * sector - 2;
                if (p + 2 > pos + recSize) break;
                if (BitConverter.ToUInt16(b, p) != usn) return false;
            }
            for (int i = 1; i < usaCount; i++)
            {
                int p = pos + i * sector - 2;
                if (p + 2 > pos + recSize) break;
                b[p] = b[pos + usaOff + i * 2]; b[p + 1] = b[pos + usaOff + i * 2 + 1];
            }
            return true;
        }

        // Lista de extensões (LCN, clusters) do atributo $DATA do registro 0 ($MFT).
        static List<long[]> MftRuns(byte[] b, int recSize)
        {
            int a = BitConverter.ToUInt16(b, 20);
            while (a + 16 <= recSize)
            {
                uint type = BitConverter.ToUInt32(b, a);
                if (type == 0xFFFFFFFF) break;
                int len = BitConverter.ToInt32(b, a + 4);
                if (len <= 0) break;
                if (type == 0x80 && b[a + 8] != 0 && b[a + 9] == 0)
                {
                    var runs = new List<long[]>();
                    int p = a + BitConverter.ToUInt16(b, a + 32);
                    long lcn = 0;
                    while (p < a + len && b[p] != 0)
                    {
                        int lenBytes = b[p] & 0xF, offBytes = b[p] >> 4;
                        p++;
                        long count = 0;
                        for (int i = 0; i < lenBytes; i++) count |= (long)b[p + i] << (8 * i);
                        p += lenBytes;
                        long off = 0;
                        if (offBytes > 0)
                        {
                            for (int i = 0; i < offBytes; i++) off |= (long)b[p + i] << (8 * i);
                            if ((b[p + offBytes - 1] & 0x80) != 0) off |= -1L << (8 * offBytes); // sinal
                            lcn += off;
                            runs.Add(new long[] { lcn, count });
                        }
                        p += offBytes;
                    }
                    return runs;
                }
                a += len;
            }
            throw new InvalidDataException("Não foi possível localizar os dados da MFT.");
        }

        public static DirNode Scan(string root, DiskScanner prog)
        {
            string vol = @"\\.\" + root.Substring(0, 2);
            using (var h = CreateFileW(vol, 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                var vd = new byte[96]; int ret;
                if (!DeviceIoControl(h, FsctlGetNtfsVolumeData, IntPtr.Zero, 0, vd, vd.Length, out ret, IntPtr.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                long totalClusters = BitConverter.ToInt64(vd, 16), freeClusters = BitConverter.ToInt64(vd, 24);
                int sector = BitConverter.ToInt32(vd, 40), cluster = BitConverter.ToInt32(vd, 44), recSize = BitConverter.ToInt32(vd, 48);
                long mftValid = BitConverter.ToInt64(vd, 56), mftLcn = BitConverter.ToInt64(vd, 64);
                if (cluster <= 0 || recSize <= 0 || sector <= 0) throw new InvalidDataException("Dados do volume inválidos.");

                long countL = mftValid / recSize;
                if (countL <= 16 || countL > int.MaxValue / 2) throw new InvalidDataException("Tamanho da MFT inesperado.");
                int count = (int)countL;
                var parent = new int[count]; var size = new long[count]; var names = new string[count];
                var ns = new byte[count]; var flags = new byte[count]; // 1 em uso, 2 pasta, 4 nuvem, 8 tem $DATA
                for (int i = 0; i < count; i++) parent[i] = -1;

                // Leitura direta do volume. Com BitLocker em versões novas do Windows ela é bloqueada:
                // nesse caso pede ao NTFS registro por registro (FSCTL_GET_NTFS_FILE_RECORD).
                int first = ((recSize + sector - 1) / sector) * sector;
                first = ((first + cluster - 1) / cluster) * cluster;
                var rec0 = new byte[first];
                bool raw = true;
                try { ReadAt(h, mftLcn * cluster, rec0, first); }
                catch (Win32Exception) { raw = false; }

                if (!raw)
                {
                    ByRecord(vol, recSize, count, prog, parent, size, names, ns, flags);
                    return BuildTree(root, count, parent, size, names, flags, prog, (totalClusters - freeClusters) * cluster);
                }

                if (BitConverter.ToUInt32(rec0, 0) != 0x454C4946 || !Fixup(rec0, 0, recSize, 512)) throw new InvalidDataException("MFT inválida.");
                var runs = MftRuns(rec0, recSize);

                int chunk = Math.Max(cluster, (8 * 1024 * 1024 / cluster) * cluster);
                var rbuf = new byte[chunk];
                var buf = new byte[chunk + recSize];
                int carry = 0, idx = 0;
                long doneBytes = 0;
                foreach (var run in runs)
                {
                    long runBytes = run[1] * cluster, off = 0;
                    while (off < runBytes && idx < count)
                    {
                        if (prog.Cancel) throw new OperationCanceledException();
                        int n = (int)Math.Min(chunk, runBytes - off);
                        ReadAt(h, run[0] * cluster + off, rbuf, n);
                        Buffer.BlockCopy(rbuf, 0, buf, carry, n);
                        int avail = carry + n, pos = 0;
                        while (pos + recSize <= avail && idx < count)
                        {
                            Parse(buf, pos, recSize, idx, count, parent, size, names, ns, flags);
                            pos += recSize; idx++;
                        }
                        carry = avail - pos;
                        if (carry > 0) Buffer.BlockCopy(buf, pos, buf, 0, carry);
                        off += n; doneBytes += n;
                        prog.Percent = (int)Math.Min(100, doneBytes * 100 / Math.Max(1, mftValid));
                        prog.Current = L.T("Lendo a tabela do disco (MFT)… ") + prog.Percent + "%";
                    }
                }

                return BuildTree(root, count, parent, size, names, flags, prog, (totalClusters - freeClusters) * cluster);
            }
        }

        // Pede cada registro ao NTFS, em várias threads (cada uma com seu próprio acesso ao volume).
        // Registros de extensão (que completam outro registro) ficam para o final, processados em sequência.
        static void ByRecord(string vol, int recSize, int count, DiskScanner prog, int[] parent, long[] size, string[] names, byte[] ns, byte[] flags)
        {
            int threads = Math.Max(2, Math.Min(8, Environment.ProcessorCount));
            var ext = new List<KeyValuePair<int, byte[]>>();
            var lk = new object();
            long done = 0;
            Exception fail = null;
            int per = (count + threads - 1) / threads;
            System.Threading.Tasks.Parallel.For(0, threads, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = threads }, t =>
            {
                int from = t * per, to = Math.Min(count, from + per);
                using (var h = CreateFileW(vol, 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) { lock (lk) fail = new Win32Exception(Marshal.GetLastWin32Error()); return; }
                    var input = new byte[8];
                    var output = new byte[12 + recSize];
                    var rec = new byte[recSize];
                    int ret;
                    for (int idx = from; idx < to; idx++)
                    {
                        if (((idx - from) & 0x3FFF) == 0)
                        {
                            if (prog.Cancel || fail != null) return;
                            long d = System.Threading.Interlocked.Add(ref done, idx == from ? 0 : 0x4000);
                            prog.Percent = (int)Math.Min(100, d * 100 / count);
                            prog.Current = L.T("Lendo a tabela do disco (MFT)… ") + prog.Percent + "%";
                        }
                        long v = idx;
                        for (int i = 0; i < 8; i++) input[i] = (byte)(v >> (8 * i));
                        if (!DeviceIoControlB(h, FsctlGetNtfsFileRecord, input, 8, output, output.Length, out ret, IntPtr.Zero))
                        {
                            if (idx == 0) { lock (lk) fail = new Win32Exception(Marshal.GetLastWin32Error()); return; }
                            continue;
                        }
                        // o NTFS devolve o registro em uso mais próximo abaixo do pedido; só vale se for o mesmo
                        long got = BitConverter.ToInt64(output, 0) & 0xFFFFFFFFFFFFL;
                        if (got != idx) continue;
                        int len = Math.Min(recSize, BitConverter.ToInt32(output, 8));
                        Buffer.BlockCopy(output, 12, rec, 0, len);
                        if (BitConverter.ToUInt32(rec, 0) != 0x454C4946) continue;
                        long baseRef = BitConverter.ToInt64(rec, 32) & 0xFFFFFFFFFFFFL;
                        if (baseRef != 0)
                        {
                            var copy = new byte[recSize];
                            Buffer.BlockCopy(rec, 0, copy, 0, recSize);
                            lock (lk) ext.Add(new KeyValuePair<int, byte[]>(idx, copy));
                            continue;
                        }
                        Parse(rec, 0, recSize, idx, count, parent, size, names, ns, flags);
                    }
                }
            });
            if (prog.Cancel) throw new OperationCanceledException();
            if (fail != null) throw fail;
            foreach (var kv in ext) Parse(kv.Value, 0, recSize, kv.Key, count, parent, size, names, ns, flags);
        }

        static DirNode BuildTree(string root, int count, int[] parent, long[] size, string[] names, byte[] flags, DiskScanner prog, long used)
        {
            {
                // monta a árvore
                prog.Current = L.T("Montando a árvore de pastas…");
                var nodes = new DirNode[count];
                var rootNode = new DirNode { Name = root, Path = root };
                nodes[5] = rootNode;
                for (int i = 0; i < count; i++)
                    if (i != 5 && (flags[i] & 3) == 3 && names[i] != null) nodes[i] = new DirNode { Name = names[i] };
                for (int i = 0; i < count; i++)
                {
                    if (i == 5 || nodes[i] == null) continue;
                    int p = parent[i];
                    if (p < 0 || p >= count || p == i || nodes[p] == null) continue;
                    nodes[i].Parent = nodes[p]; nodes[p].Children.Add(nodes[i]);
                }
                long files = 0;
                for (int i = 0; i < count; i++)
                {
                    if ((flags[i] & 3) != 1 || names[i] == null) continue;
                    int p = parent[i];
                    if (p < 0 || p >= count || nodes[p] == null) continue;
                    var pn = nodes[p];
                    long s = (flags[i] & 4) != 0 ? 0 : size[i];
                    files++;
                    pn.Size += s;
                    if (s >= BigFile) pn.Children.Add(new DirNode { Name = names[i], Size = s, IsFile = true, Parent = pn });
                    else { pn.LooseBytes += s; pn.LooseCount++; }
                }
                // percorre a partir da raiz: caminhos e soma dos tamanhos
                var order = new List<DirNode>();
                var stack = new Stack<DirNode>();
                stack.Push(rootNode);
                while (stack.Count > 0)
                {
                    var n = stack.Pop();
                    order.Add(n);
                    foreach (var c in n.Children)
                    {
                        if (c.IsFile) { c.Path = FS.Join(n.Path, c.Name); continue; }
                        if (c.Path.Length > 0) continue; // proteção contra ciclos
                        c.Path = FS.Join(n.Path, c.Name);
                        stack.Push(c);
                    }
                }
                for (int i = order.Count - 1; i > 0; i--) order[i].Parent.Size += order[i].Size;
                prog.Folders = order.Count; prog.Files = files;

                // conferência: o total precisa ser parecido com o espaço usado do disco
                if (rootNode.Size < used * 0.3 || rootNode.Size > used * 2.5)
                    throw new InvalidDataException("O total lido pela MFT não confere com o espaço usado do disco.");
                return rootNode;
            }
        }

        static void Parse(byte[] b, int pos, int recSize, int idx, int count, int[] parent, long[] size, string[] names, byte[] ns, byte[] flags)
        {
            if (BitConverter.ToUInt32(b, pos) != 0x454C4946) return;
            Fixup(b, pos, recSize, 512); // se o NTFS já devolveu corrigido, a conferência falha e nada é alterado
            ushort f = BitConverter.ToUInt16(b, pos + 22);
            if ((f & 1) == 0) return;
            long baseRef = BitConverter.ToInt64(b, pos + 32) & 0xFFFFFFFFFFFFL;
            int target = idx;
            if (baseRef != 0)
            {
                if (baseRef >= count) return;
                target = (int)baseRef;
            }
            else
            {
                flags[idx] |= 1;
                if ((f & 2) != 0) flags[idx] |= 2;
            }
            int a = pos + BitConverter.ToUInt16(b, pos + 20), end = pos + recSize;
            while (a + 24 <= end)
            {
                uint type = BitConverter.ToUInt32(b, a);
                if (type == 0xFFFFFFFF) break;
                int len = BitConverter.ToInt32(b, a + 4);
                if (len <= 0 || a + len > end) break;
                byte nonres = b[a + 8], nameLen = b[a + 9];
                if (type == 0x10 && nonres == 0)
                {
                    int vo = a + BitConverter.ToUInt16(b, a + 20);
                    if (vo + 36 <= end)
                    {
                        uint fa = BitConverter.ToUInt32(b, vo + 32);
                        if ((fa & 0x1000) != 0 || (fa & 0x400000) != 0) flags[target] |= 4;
                    }
                }
                else if (type == 0x30 && nonres == 0)
                {
                    int vo = a + BitConverter.ToUInt16(b, a + 20);
                    if (vo + 66 <= end)
                    {
                        long par = BitConverter.ToInt64(b, vo) & 0xFFFFFFFFFFFFL;
                        int nl = b[vo + 64]; byte space = b[vo + 65];
                        if (vo + 66 + nl * 2 <= end && (names[target] == null || (ns[target] == 2 && space != 2)))
                        {
                            names[target] = Encoding.Unicode.GetString(b, vo + 66, nl * 2);
                            parent[target] = par < count ? (int)par : -1;
                            ns[target] = space;
                        }
                    }
                }
                else if (type == 0x80 && nameLen == 0 && (flags[target] & 8) == 0)
                {
                    if (nonres == 0) { size[target] = BitConverter.ToUInt32(b, a + 16); flags[target] |= 8; }
                    else if (BitConverter.ToInt64(b, a + 16) == 0) { size[target] = BitConverter.ToInt64(b, a + 48); flags[target] |= 8; }
                }
                a += len;
            }
        }
    }
}
