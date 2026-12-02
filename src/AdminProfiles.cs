using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace ManagerIA
{
    class AdminProfile
    {
        public string Title = "", User = "", Password = "";
        public bool NeverExpires = true;
    }

    // Perfis de usuário admin salvos num arquivo ao lado do ManagerIA.exe (pendrive ou pasta do técnico),
    // criptografado com uma senha-mestre: AES-256 + HMAC-SHA256, chave derivada por PBKDF2 (SHA-256, 120 mil iterações).
    // Nada é gravado na máquina do cliente; sem a senha-mestre o arquivo não pode ser lido.
    static class AdminProfiles
    {
        const string Magic = "MIAP1";
        const int Iterations = 120000;
        static byte[] encKey, macKey, salt;   // só na memória, enquanto o programa está aberto
        static List<AdminProfile> list;

        public static string PathOverride; // só para testes
        public static string FilePath { get { return PathOverride ?? Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "ManagerIA-perfis.dat"); } }
        public static bool FileExists { get { return File.Exists(FilePath); } }
        public static bool Unlocked { get { return list != null; } }
        public static List<AdminProfile> All { get { return list == null ? new List<AdminProfile>() : list.OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase).ToList(); } }

        static void Derive(string master, byte[] s)
        {
            using (var kdf = new Rfc2898DeriveBytes(master, s, Iterations, HashAlgorithmName.SHA256))
            {
                // um bloco só do PBKDF2 (32 bytes); as chaves de cifra e de autenticação saem dele por HMAC
                var k = kdf.GetBytes(32);
                using (var h = new HMACSHA256(k))
                {
                    encKey = h.ComputeHash(Encoding.ASCII.GetBytes("ManagerIA-perfis-cifra"));
                    macKey = h.ComputeHash(Encoding.ASCII.GetBytes("ManagerIA-perfis-mac"));
                }
                Array.Clear(k, 0, k.Length);
                salt = s;
            }
        }

        // Primeira vez: cria o arquivo vazio com a senha-mestre escolhida.
        public static void Create(string master)
        {
            var s = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(s);
            Derive(master, s);
            list = new List<AdminProfile>();
            Save();
        }

        // false = senha-mestre errada (ou arquivo alterado).
        public static bool Unlock(string master)
        {
            var data = File.ReadAllBytes(FilePath);
            var magic = Encoding.ASCII.GetBytes(Magic);
            if (data.Length < magic.Length + 16 + 16 + 32 || !data.Take(magic.Length).SequenceEqual(magic)) throw new InvalidDataException(L.T("O arquivo de perfis está danificado."));
            int p = magic.Length;
            var s = data.Skip(p).Take(16).ToArray(); p += 16;
            var iv = data.Skip(p).Take(16).ToArray(); p += 16;
            var cipher = data.Skip(p).Take(data.Length - p - 32).ToArray();
            var mac = data.Skip(data.Length - 32).ToArray();
            Derive(master, s);
            byte[] check;
            using (var h = new HMACSHA256(macKey)) check = h.ComputeHash(data.Take(data.Length - 32).ToArray());
            if (!Same(check, mac)) { encKey = macKey = salt = null; return false; }
            byte[] plain;
            using (var aes = Aes.Create())
            {
                aes.Key = encKey; aes.IV = iv; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                using (var d = aes.CreateDecryptor()) plain = d.TransformFinalBlock(cipher, 0, cipher.Length);
            }
            list = Parse(Encoding.UTF8.GetString(plain));
            Array.Clear(plain, 0, plain.Length);
            return true;
        }

        public static void Lock() { list = null; encKey = macKey = salt = null; }

        public static void Put(AdminProfile p)
        {
            if (list == null) throw new InvalidOperationException(L.T("Desbloqueie os perfis primeiro."));
            list.RemoveAll(x => x.Title.Equals(p.Title, StringComparison.CurrentCultureIgnoreCase));
            list.Add(p);
            Save();
        }

        public static void Remove(string title)
        {
            if (list == null) return;
            list.RemoveAll(x => x.Title.Equals(title, StringComparison.CurrentCultureIgnoreCase));
            Save();
        }

        static void Save()
        {
            var plain = Encoding.UTF8.GetBytes(string.Join("\n", list.Select(x => string.Join("\t", new[] { B(x.Title), B(x.User), B(x.Password), x.NeverExpires ? "1" : "0" })).ToArray()));
            var iv = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(iv);
            byte[] cipher;
            using (var aes = Aes.Create())
            {
                aes.Key = encKey; aes.IV = iv; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                using (var e = aes.CreateEncryptor()) cipher = e.TransformFinalBlock(plain, 0, plain.Length);
            }
            Array.Clear(plain, 0, plain.Length);
            var body = Encoding.ASCII.GetBytes(Magic).Concat(salt).Concat(iv).Concat(cipher).ToArray();
            byte[] mac;
            using (var h = new HMACSHA256(macKey)) mac = h.ComputeHash(body);
            // grava num temporário e troca, para não corromper o arquivo se algo falhar no meio
            string tmp = FilePath + ".tmp";
            File.WriteAllBytes(tmp, body.Concat(mac).ToArray());
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }

        static string B(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? "")); }
        static string U(string s) { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }

        static List<AdminProfile> Parse(string text)
        {
            var r = new List<AdminProfile>();
            foreach (var line in text.Split('\n'))
            {
                var f = line.Split('\t');
                if (f.Length < 4) continue;
                r.Add(new AdminProfile { Title = U(f[0]), User = U(f[1]), Password = U(f[2]), NeverExpires = f[3] == "1" });
            }
            return r;
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            int d = 0;
            for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i];
            return d == 0;
        }
    }
}
