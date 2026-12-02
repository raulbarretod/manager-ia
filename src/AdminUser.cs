using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.Linq;
using System.Security.Principal;

namespace ManagerIA
{
    // Cria/confere um usuário administrador local com o nome, a senha e a expiração informados pelo técnico.
    // Nada fica gravado no programa: nome e senha são digitados na hora e a senha não vai para log nem relatório.
    // Usa ADSI (WinNT://) e o SID do grupo de administradores (S-1-5-32-544),
    // então funciona em qualquer idioma do Windows, do 7 ao 11, sem depender do wmic.
    static class AdminUser
    {
        const int UfAccountDisable = 0x2, UfDontExpirePasswd = 0x10000;
        public static string Description { get { return L.T("Usuário de suporte Manager IA"); } }

        // contas criadas ou ajustadas nesta sessão (a limpeza de usuários nunca apaga essas)
        static readonly List<string> touched = new List<string>();

        public class Status
        {
            public bool Exists, IsAdmin, NeverExpires, Disabled;
            public string Name = "", GroupName = "";
        }

        static DirectoryEntry Machine() { return new DirectoryEntry("WinNT://" + Environment.MachineName + ",computer"); }

        public static string AdminGroupName()
        {
            var nt = (NTAccount)new SecurityIdentifier("S-1-5-32-544").Translate(typeof(NTAccount));
            string s = nt.Value;
            int i = s.IndexOf('\\');
            return i >= 0 ? s.Substring(i + 1) : s;
        }

        static DirectoryEntry Find(DirectoryEntry m, string name)
        {
            try
            {
                var u = m.Children.Find(name, "user");
                var touch = u.Name;
                return u;
            }
            catch { return null; }
        }

        static int Flags(DirectoryEntry u)
        {
            try { u.RefreshCache(); } catch { }
            return (int)u.Properties["UserFlags"].Value;
        }

        // Regras de nome de usuário local do Windows. null = válido.
        public static string NameProblem(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return L.T("Digite o nome do usuário.");
            if (name.Length > 20) return L.T("O nome pode ter no máximo 20 caracteres.");
            if (name.IndexOfAny("\"/\\[]:;|=,+*?<>@".ToCharArray()) >= 0) return L.T("O nome não pode ter os caracteres \" / \\ [ ] : ; | = , + * ? < > @");
            if (name.Trim('.', ' ').Length == 0) return L.T("O nome não pode ter só pontos ou espaços.");
            if (name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return L.T("O nome não pode ser igual ao nome do computador.");
            return null;
        }

        public static Status Check(string name)
        {
            var s = new Status { Name = name, GroupName = AdminGroupName() };
            using (var m = Machine())
            {
                var u = Find(m, name);
                if (u == null) return s;
                using (u)
                {
                    s.Exists = true;
                    int f = Flags(u);
                    s.NeverExpires = (f & UfDontExpirePasswd) != 0;
                    s.Disabled = (f & UfAccountDisable) != 0;
                    using (var g = m.Children.Find(s.GroupName, "group"))
                        s.IsAdmin = (bool)g.Invoke("IsMember", new object[] { u.Path });
                }
            }
            return s;
        }

        // Cria o usuário (ou ajusta um que já exista com esse nome): senha, expiração, conta ativa e grupo Administradores.
        public static void Apply(string name, string password, bool neverExpires, LogBox log)
        {
            name = name.Trim();
            string area = L.T("Criar usuário admin");
            string expText = neverExpires ? L.T("senha nunca expira") : L.T("senha expira pela política do Windows");
            using (var m = Machine())
            {
                var u = Find(m, name);
                bool created = false;
                if (u == null)
                {
                    log.Line(L.T("Criando o usuário ") + name + "…");
                    u = m.Children.Add(name, "user");
                    SetPassword(u, password);
                    u.Invoke("Put", new object[] { "Description", Description });
                    u.CommitChanges();
                    created = true;
                    log.Ok(L.T("  ✓ Usuário criado"));
                }
                else
                {
                    log.Line(L.T("O usuário ") + name + L.T(" já existe: trocando a senha e conferindo o grupo e a expiração…"));
                    SetPassword(u, password);
                    u.CommitChanges();
                    log.Ok(L.T("  ✓ Senha trocada"));
                }
                lock (touched) if (!touched.Contains(name, StringComparer.OrdinalIgnoreCase)) touched.Add(name);

                using (u)
                {
                    int flags = Flags(u);
                    int nf = (neverExpires ? flags | UfDontExpirePasswd : flags & ~UfDontExpirePasswd) & ~UfAccountDisable;
                    if (nf != flags)
                    {
                        u.Properties["UserFlags"].Value = nf;
                        u.CommitChanges();
                    }
                    log.Ok("  ✓ " + (neverExpires ? L.T("Senha definida para nunca expirar") : L.T("Senha expira conforme a política do Windows"))
                        + ((flags & UfAccountDisable) != 0 ? L.T(" e conta reativada") : ""));

                    string g = AdminGroupName();
                    bool added = false;
                    using (var grp = m.Children.Find(g, "group"))
                    {
                        bool member = (bool)grp.Invoke("IsMember", new object[] { u.Path });
                        if (!member) { grp.Invoke("Add", new object[] { u.Path }); added = true; log.Ok(L.T("  ✓ Adicionado ao grupo ") + g); }
                        else log.Ok(L.T("  ✓ Já estava no grupo ") + g);
                    }
                    // relatório: o que mudou, nunca a senha
                    SessionLog.Change(area, (created ? L.T("Usuário ") + name + L.T(" criado") : L.T("Senha do usuário ") + name + L.T(" trocada"))
                        + " · " + expText + (added ? L.T(" · adicionado ao grupo ") + g : ""));
                }
            }
        }

        static void SetPassword(DirectoryEntry u, string password)
        {
            try { u.Invoke("SetPassword", new object[] { password }); }
            catch (System.Reflection.TargetInvocationException ex)
            {
                // o Windows recusa senhas que não seguem a política (tamanho, complexidade, histórico)
                var inner = ex.InnerException ?? ex;
                throw new InvalidOperationException(L.T("O Windows recusou a senha: ") + inner.Message.Trim() +
                    L.T(" Use uma senha mais longa, com letras maiúsculas, minúsculas, números e símbolos."));
            }
        }

        // A limpeza de usuários não apaga contas de suporte: as criadas nesta sessão ou marcadas com a descrição de suporte.
        public static bool IsSupportAccount(string shortName)
        {
            lock (touched) if (touched.Contains(shortName, StringComparer.OrdinalIgnoreCase)) return true;
            try
            {
                using (var m = Machine())
                {
                    var u = Find(m, shortName);
                    if (u == null) return false;
                    using (u)
                    {
                        string d = Convert.ToString(u.Properties["Description"].Value ?? "");
                        return d.StartsWith("Usuário de suporte", StringComparison.OrdinalIgnoreCase) || d.StartsWith("Manager IA support", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch { return false; }
        }
    }
}
