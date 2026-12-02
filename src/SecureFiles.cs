using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;

namespace ManagerIA
{
    // Proteções para tudo que o Manager IA (sempre administrador) grava ou executa.
    static class SecureFiles
    {
        // ---------- pasta só de administradores ----------

        static readonly SecurityIdentifier Admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        static readonly SecurityIdentifier SystemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

        public static DirectorySecurity AdminOnly(bool usersCanRead)
        {
            var ds = new DirectorySecurity();
            ds.SetAccessRuleProtection(true, false);
            ds.SetOwner(Admins);
            foreach (var sid in new[] { Admins, SystemSid })
                ds.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            if (usersCanRead)
                ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            return ds;
        }

        // %ProgramData%\ManagerIA (criada/ajustada só para Administradores e Sistema; usuários só leem)
        public static string AppFolder()
        {
            string app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ManagerIA");
            foreach (var d in new[] { app })
            {
                if (IsReparse(d)) throw new InvalidOperationException(L.T("Pasta do programa substituída por um atalho (junção): ") + d);
                if (!Directory.Exists(d)) Directory.CreateDirectory(d, AdminOnly(true));
                else Directory.SetAccessControl(d, AdminOnly(true));
            }
            return app;
        }

        // Pasta nova, de nome aleatório, que só administradores acessam (para extrair instaladores).
        public static string NewPrivateDir()
        {
            string dir = Path.Combine(AppFolder(), "tmp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir, AdminOnly(false));
            return dir;
        }

        public static void DeleteDir(string dir)
        {
            try { if (Directory.Exists(dir) && !IsReparse(dir)) Directory.Delete(dir, true); } catch { }
        }

        public static bool IsReparse(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch { return false; }
        }

        // Arquivo ou pasta que alguém além de Administradores, Sistema e TrustedInstaller pode alterar
        // (ou que pertence a outra conta, que poderia mudar as permissões). Em dúvida (erro ao ler), responde true.
        static readonly SecurityIdentifier TrustedInstaller = new SecurityIdentifier("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");
        const FileSystemRights WriteRights = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.CreateFiles |
            FileSystemRights.CreateDirectories | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles |
            FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | FileSystemRights.WriteAttributes | FileSystemRights.WriteExtendedAttributes;

        static bool Privileged(IdentityReference id)
        {
            var s = id as SecurityIdentifier; if (s == null) return false;
            return s.Equals(Admins) || s.Equals(SystemSid) || s.Equals(TrustedInstaller) || s.IsWellKnown(WellKnownSidType.CreatorOwnerSid);
        }

        public static bool WritableByNonAdmins(string path)
        {
            try
            {
                FileSystemSecurity sec = Directory.Exists(path) ? (FileSystemSecurity)Directory.GetAccessControl(path) : File.GetAccessControl(path);
                if (!Privileged(sec.GetOwner(typeof(SecurityIdentifier)))) return true;
                foreach (FileSystemAccessRule r in sec.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                    if (r.AccessControlType == AccessControlType.Allow && (r.FileSystemRights & WriteRights) != 0 && !Privileged(r.IdentityReference)) return true;
                return false;
            }
            catch { return true; }
        }

        // ---------- integridade ----------

        public static string Sha256(string path)
        {
            using (var s = File.OpenRead(path))
            using (var h = SHA256.Create())
            {
                var b = h.ComputeHash(s); var sb = new StringBuilder(b.Length * 2);
                foreach (var x in b) sb.Append(x.ToString("X2"));
                return sb.ToString();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WinTrustFileInfo { public int cbStruct; public IntPtr pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }
        [StructLayout(LayoutKind.Sequential)]
        struct WinTrustData
        {
            public int cbStruct; public IntPtr pPolicyCallbackData; public IntPtr pSIPClientData; public int dwUIChoice; public int fdwRevocationChecks;
            public int dwUnionChoice; public IntPtr pFile; public int dwStateAction; public IntPtr hWVTStateData; public IntPtr pwszURLReference;
            public int dwProvFlags; public int dwUIContext; public IntPtr pSignatureSettings;
        }
        [DllImport("wintrust.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid action, IntPtr data);
        static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        // Assinatura Authenticode válida (cadeia confiável). subject = quem assinou.
        public static bool SignatureValid(string path, out string subject)
        {
            subject = "";
            IntPtr pPath = Marshal.StringToHGlobalUni(path), pFile = IntPtr.Zero, pData = IntPtr.Zero;
            try
            {
                var fi = new WinTrustFileInfo { cbStruct = Marshal.SizeOf(typeof(WinTrustFileInfo)), pcwszFilePath = pPath };
                pFile = Marshal.AllocHGlobal(fi.cbStruct); Marshal.StructureToPtr(fi, pFile, false);
                var wd = new WinTrustData { cbStruct = Marshal.SizeOf(typeof(WinTrustData)), dwUIChoice = 2 /*sem tela*/, fdwRevocationChecks = 0, dwUnionChoice = 1 /*arquivo*/, pFile = pFile, dwProvFlags = 0x1000 /*sem baixar da rede*/ };
                pData = Marshal.AllocHGlobal(wd.cbStruct); Marshal.StructureToPtr(wd, pData, false);
                int r = WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, pData);
                if (r != 0) return false;
                try { subject = new X509Certificate(X509Certificate.CreateFromSignedFile(path)).Subject; } catch { }
                return true;
            }
            finally
            {
                if (pData != IntPtr.Zero) Marshal.FreeHGlobal(pData);
                if (pFile != IntPtr.Zero) Marshal.FreeHGlobal(pFile);
                Marshal.FreeHGlobal(pPath);
            }
        }

        // Confere o arquivo extraído contra o hash fixado no build e a assinatura. Lança erro se não bater.
        public static void Verify(string path, string name)
        {
            string expected;
            if (!BuildHashes.Expected.TryGetValue(name, out expected)) throw new InvalidOperationException(L.T("Arquivo sem hash conhecido, não será executado: ") + name);
            if (!string.Equals(Sha256(path), expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(L.T("O arquivo não confere com o original (hash diferente), não será executado: ") + name);
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                string who;
                if (!SignatureValid(path, out who)) throw new InvalidOperationException(L.T("Assinatura digital inválida, não será executado: ") + name);
            }
        }
    }
}
