using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ManagerIA
{
    // Criar usuário admin: o técnico informa o nome, a senha e se a senha expira. Nada fica gravado no programa.
    class AdminPage : UserControl
    {
        readonly TableLayoutPanel holder;
        readonly Button go;
        readonly LogBox log;
        readonly TextBox nameBox, passBox, pass2Box;
        readonly CheckBox showPass;
        readonly RadioButton neverRb, expiresRb;
        readonly Label hint, existsLbl;
        readonly System.Windows.Forms.Timer checkTimer;
        Card statusCard, profCard;
        readonly ComboBox profBox;
        readonly Button unlockBtn, useBtn, saveBtn, delBtn, lockBtn;
        bool busy;
        int checkGen;

        public AdminPage()
        {
            BackColor = Theme.Bg;
            FlowLayoutPanel actions;
            var header = Ui.Header(L.T("Criar usuário admin"), out actions);
            go = Ui.Btn(L.T("Criar usuário admin"), "primary");
            go.Enabled = false;
            actions.Controls.Add(go);

            holder = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = Theme.Bg };
            holder.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // ---- perfis salvos (arquivo criptografado com senha-mestre, ao lado do programa)
            profCard = new Card(L.T("Perfis salvos"));
            profCard.Margin = new Padding(0, 0, 0, Theme.S(10));
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = Theme.Surface, Margin = new Padding(0, Theme.S(4), 0, 0) };
            profBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(260), Font = Theme.Body, Margin = new Padding(0, Theme.S(4), Theme.S(8), 0) };
            unlockBtn = Ui.Btn(L.T("Desbloquear perfis"), "primary");
            useBtn = Ui.Btn(L.T("Usar perfil"), "primary");
            saveBtn = Ui.Btn(L.T("Salvar como perfil…"), "secondary");
            delBtn = Ui.Btn(L.T("Excluir perfil"), "secondary");
            lockBtn = Ui.Btn(L.T("Bloquear"), "secondary");
            foreach (var b in new Control[] { profBox, unlockBtn, useBtn, saveBtn, delBtn, lockBtn }) bar.Controls.Add(b);
            profCard.AddRow(bar, true);
            holder.Controls.Add(profCard, 0, 0);
            unlockBtn.Click += delegate { Unlock(); };
            lockBtn.Click += delegate { AdminProfiles.Lock(); RefreshProfiles(); };
            useBtn.Click += delegate { UseProfile(); };
            saveBtn.Click += delegate { SaveProfile(); };
            delBtn.Click += delegate { DeleteProfile(); };

            // ---- formulário
            var card = new Card(L.T("Novo usuário administrador"));
            card.SetPill(L.T("Preencha os campos"), Theme.Muted);
            var form = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, BackColor = Theme.Surface, Margin = new Padding(0, Theme.S(4), 0, 0) };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.S(190)));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            nameBox = new TextBox { Width = Theme.S(300), Font = Theme.Body, MaxLength = 20 };
            passBox = new TextBox { Width = Theme.S(300), Font = Theme.Body, UseSystemPasswordChar = true, MaxLength = 127 };
            pass2Box = new TextBox { Width = Theme.S(300), Font = Theme.Body, UseSystemPasswordChar = true, MaxLength = 127 };
            showPass = new CheckBox { Text = L.T("Mostrar senha"), AutoSize = true, Font = Theme.Small, ForeColor = Theme.Muted, Margin = new Padding(0, Theme.S(2), 0, Theme.S(6)) };
            neverRb = new RadioButton { Text = L.T("Nunca expira"), AutoSize = true, Font = Theme.Body, ForeColor = Theme.Fg, Margin = new Padding(0, Theme.S(2), Theme.S(18), 0) };
            expiresRb = new RadioButton { Text = L.T("Expira (segue a política de senhas do Windows)"), AutoSize = true, Font = Theme.Body, ForeColor = Theme.Fg, Margin = new Padding(0, Theme.S(2), 0, 0) };
            var radios = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Surface, Margin = new Padding(0, Theme.S(4), 0, Theme.S(4)) };
            radios.Controls.Add(neverRb); radios.Controls.Add(expiresRb);
            existsLbl = Ui.Lbl("", Theme.Small, Theme.Muted); existsLbl.Margin = new Padding(0, 0, 0, Theme.S(6));

            Action<string, Control> row = (label, ctl) =>
            {
                var l = Ui.Lbl(label, Theme.Body, Theme.Muted); l.Margin = new Padding(0, Theme.S(7), Theme.S(10), Theme.S(4));
                if (ctl is TextBox) ctl.Margin = new Padding(0, Theme.S(4), 0, Theme.S(4));
                form.Controls.Add(l); form.Controls.Add(ctl);
            };
            row(L.T("Nome de usuário admin"), nameBox);
            form.Controls.Add(new Label { AutoSize = true, Margin = Padding.Empty }); form.Controls.Add(existsLbl);
            row(L.T("Senha"), passBox);
            row(L.T("Confirmar senha"), pass2Box);
            form.Controls.Add(new Label { AutoSize = true, Margin = Padding.Empty }); form.Controls.Add(showPass);
            row(L.T("A senha expira?"), radios);
            card.AddRow(form, true);

            hint = Ui.Lbl(L.T("Preencha o nome, a senha (duas vezes) e escolha se a senha expira."), Theme.Small, Theme.Muted);
            hint.Margin = new Padding(0, Theme.S(8), 0, Theme.S(2));
            card.AddRow(hint, true);
            card.Note(L.T("A senha não fica gravada no programa, no registro nem no relatório. O usuário é criado no grupo Administradores desta máquina."));
            holder.Controls.Add(card, 0, 1);

            log = new LogBox { Dock = DockStyle.Fill, Area = L.T("Criar usuário admin") };
            var logTitle = Ui.Lbl(L.T("Registro"), Theme.H2, Theme.Fg);
            logTitle.Dock = DockStyle.Top; logTitle.Margin = Padding.Empty; logTitle.Padding = new Padding(0, Theme.S(14), 0, Theme.S(6));

            Controls.Add(log); Controls.Add(logTitle); Controls.Add(holder); Controls.Add(header);
            log.BringToFront();

            // confere se o nome já existe na máquina (pouco depois de parar de digitar)
            checkTimer = new System.Windows.Forms.Timer { Interval = 500 };
            checkTimer.Tick += delegate { checkTimer.Stop(); CheckName(); };
            Disposed += delegate { checkTimer.Stop(); checkTimer.Dispose(); };

            nameBox.TextChanged += delegate { existsLbl.Text = ""; checkTimer.Stop(); checkTimer.Start(); UpdateForm(); };
            passBox.TextChanged += delegate { UpdateForm(); };
            pass2Box.TextChanged += delegate { UpdateForm(); };
            neverRb.CheckedChanged += delegate { UpdateForm(); };
            expiresRb.CheckedChanged += delegate { UpdateForm(); };
            showPass.CheckedChanged += delegate { passBox.UseSystemPasswordChar = pass2Box.UseSystemPasswordChar = !showPass.Checked; };
            go.Click += delegate { Apply(); };
            RefreshProfiles();
        }

        // Mostra o que falta; o botão só libera com tudo certo.
        void UpdateForm()
        {
            string problem = null;
            string name = nameBox.Text.Trim();
            if (name.Length > 0) problem = AdminUser.NameProblem(name);
            if (problem == null)
            {
                if (name.Length == 0) problem = L.T("Digite o nome do usuário.");
                else if (passBox.Text.Length == 0) problem = L.T("Digite a senha.");
                else if (pass2Box.Text.Length == 0) problem = L.T("Digite a senha de novo em Confirmar senha.");
                else if (passBox.Text != pass2Box.Text) problem = L.T("As duas senhas não são iguais.");
                else if (!neverRb.Checked && !expiresRb.Checked) problem = L.T("Escolha se a senha expira ou não.");
            }
            bool started = name.Length > 0 || passBox.Text.Length > 0;
            hint.Text = problem ?? L.T("Tudo certo. Clique em Criar usuário admin.");
            hint.ForeColor = problem == null ? Theme.Ok : started ? Theme.Warn : Theme.Muted;
            go.Enabled = problem == null && !busy;
        }

        void CheckName()
        {
            string name = nameBox.Text.Trim();
            if (name.Length == 0 || AdminUser.NameProblem(name) != null) { existsLbl.Text = ""; return; }
            int gen = ++checkGen;
            Bg.Run(this, () => AdminUser.Check(name), s =>
            {
                if (gen != checkGen) return;
                if (s.Exists)
                {
                    existsLbl.Text = L.T("Este usuário já existe nesta máquina: a senha será trocada e a conta ajustada.");
                    existsLbl.ForeColor = Theme.Warn;
                    go.Text = L.T("Atualizar usuário admin");
                }
                else
                {
                    existsLbl.Text = L.T("Usuário novo: será criado nesta máquina.");
                    existsLbl.ForeColor = Theme.Muted;
                    go.Text = L.T("Criar usuário admin");
                }
            }, null);
        }

        void Apply()
        {
            UpdateForm();
            if (!go.Enabled) return;
            string name = nameBox.Text.Trim(), pass = passBox.Text;
            bool never = neverRb.Checked;
            busy = true; go.Enabled = false;
            Bg.Run(this, () =>
            {
                try { AdminUser.Apply(name, pass, never, log); return (string)null; }
                catch (Exception ex) { return ex.Message; }
            }, err =>
            {
                busy = false;
                if (err != null)
                {
                    log.Err(L.T("Não foi possível criar o usuário: ") + err);
                    SessionLog.Action(L.T("Criar usuário admin"), L.T("Falha ao criar ") + name + ": " + err, "err");
                    UpdateForm();
                    return;
                }
                log.Ok(L.T("Pronto."));
                // a senha sai da tela assim que o usuário é criado
                passBox.Clear(); pass2Box.Clear(); showPass.Checked = false;
                UpdateForm();
                ShowStatus(name);
            }, () => { busy = false; UpdateForm(); });
        }

        void ShowStatus(string name)
        {
            Bg.Run(this, () => AdminUser.Check(name), s =>
            {
                holder.SuspendLayout();
                if (statusCard != null) { holder.Controls.Remove(statusCard); statusCard.Dispose(); }
                statusCard = new Card(L.T("Usuário na máquina"));
                statusCard.Margin = new Padding(0, Theme.S(10), 0, 0);
                statusCard.KV(L.T("Usuário"), s.Name);
                statusCard.KV(L.T("Grupo"), s.GroupName);
                statusCard.KV(L.T("É administrador"), s.IsAdmin ? L.T("Sim") : L.T("Não"));
                statusCard.KV(L.T("Senha nunca expira"), s.NeverExpires ? L.T("Sim") : L.T("Não"));
                statusCard.KV(L.T("Conta ativa"), s.Disabled ? L.T("Não") : L.T("Sim"));
                bool ok = s.Exists && s.IsAdmin && !s.Disabled;
                statusCard.SetPill(ok ? L.T("Criado · administrador") : L.T("Confira o usuário"), ok ? Theme.Ok : Theme.Warn);
                holder.Controls.Add(statusCard, 0, 2);
                holder.ResumeLayout();
                DarkMode.Apply(this);
            }, null);
        }

        // ---------- perfis ----------

        void RefreshProfiles()
        {
            bool open = AdminProfiles.Unlocked, exists = AdminProfiles.FileExists;
            string sel = profBox.SelectedItem as string;
            profBox.Items.Clear();
            foreach (var p in AdminProfiles.All) profBox.Items.Add(p.Title);
            if (profBox.Items.Count > 0) profBox.SelectedIndex = Math.Max(0, sel != null ? profBox.Items.IndexOf(sel) : 0);
            profBox.Enabled = open && profBox.Items.Count > 0;
            unlockBtn.Visible = !open;
            unlockBtn.Text = exists ? L.T("Desbloquear perfis") : L.T("Criar senha-mestre");
            useBtn.Visible = delBtn.Visible = saveBtn.Visible = lockBtn.Visible = open;
            useBtn.Enabled = delBtn.Enabled = open && profBox.Items.Count > 0;
            if (!open) profCard.SetPill(exists ? L.T("Bloqueado") : L.T("Nenhum perfil ainda"), Theme.Muted);
            else profCard.SetPill(profBox.Items.Count + L.T(" perfil(is) · liberado"), Theme.Ok);
        }

        void Unlock()
        {
            try
            {
                if (!AdminProfiles.FileExists)
                {
                    var m1 = TextPrompt.Ask(FindForm(), L.T("Criar senha-mestre"), L.T("Crie a senha-mestre dos perfis (mínimo 8 caracteres). Ela não pode ser recuperada: guarde-a bem."), "", true);
                    if (m1 == null) return;
                    if (m1.Length < 8) { MessageBox.Show(FindForm(), L.T("A senha-mestre precisa ter pelo menos 8 caracteres."), "Manager IA", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    var m2 = TextPrompt.Ask(FindForm(), L.T("Criar senha-mestre"), L.T("Digite a senha-mestre de novo:"), "", true);
                    if (m2 == null) return;
                    if (m1 != m2) { MessageBox.Show(FindForm(), L.T("As duas senhas não são iguais."), "Manager IA", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    Busy(true);
                    Bg.Run(this, () => { AdminProfiles.Create(m1); return true; }, ok => { Busy(false); log.Ok(L.T("Arquivo de perfis criado: ") + AdminProfiles.FilePath); RefreshProfiles(); },
                        () => { Busy(false); log.Err(L.T("Não foi possível abrir os perfis: ") + AdminProfiles.FilePath); RefreshProfiles(); });
                    return;
                }
                else
                {
                    var m = TextPrompt.Ask(FindForm(), L.T("Desbloquear perfis"), L.T("Senha-mestre dos perfis:"), "", true);
                    if (m == null) return;
                    Busy(true);
                    Bg.Run(this, () => { try { return AdminProfiles.Unlock(m) ? "" : L.T("Senha-mestre incorreta."); } catch (Exception ex) { return ex.Message; } }, err =>
                    {
                        Busy(false);
                        if (err.Length > 0) { log.Err(err); MessageBox.Show(FindForm(), err, "Manager IA", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                        else log.Ok(L.T("Perfis desbloqueados."));
                        RefreshProfiles();
                    }, () => { Busy(false); RefreshProfiles(); });
                    return;
                }
            }
            catch (Exception ex) { Cursor = Cursors.Default; log.Err(L.T("Não foi possível abrir os perfis: ") + ex.Message); }
            RefreshProfiles();
        }

        // a senha-mestre leva alguns segundos para ser conferida (de propósito, contra tentativas): a tela não trava
        void Busy(bool on)
        {
            unlockBtn.Enabled = !on;
            if (on) profCard.SetPill(L.T("Abrindo os perfis…"), Theme.Muted);
        }

        AdminProfile Selected()
        {
            var t = profBox.SelectedItem as string;
            return t == null ? null : AdminProfiles.All.FirstOrDefault(p => p.Title == t);
        }

        void UseProfile()
        {
            var p = Selected();
            if (p == null) return;
            nameBox.Text = p.User; passBox.Text = p.Password; pass2Box.Text = p.Password;
            neverRb.Checked = p.NeverExpires; expiresRb.Checked = !p.NeverExpires;
            log.Line(L.T("Perfil carregado: ") + p.Title + " (" + p.User + ")");
            UpdateForm();
        }

        void SaveProfile()
        {
            UpdateForm();
            if (!go.Enabled && !busy) { MessageBox.Show(FindForm(), L.T("Preencha o nome, a senha (duas vezes) e escolha se a senha expira antes de salvar o perfil."), "Manager IA", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            var title = TextPrompt.Ask(FindForm(), L.T("Salvar como perfil"), L.T("Nome do perfil (ex.: o nome do cliente):"), nameBox.Text.Trim());
            if (title == null) return;
            if (AdminProfiles.All.Any(p => p.Title.Equals(title, StringComparison.CurrentCultureIgnoreCase)) &&
                MessageBox.Show(FindForm(), L.T("Já existe um perfil com esse nome. Substituir?"), "Manager IA", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                AdminProfiles.Put(new AdminProfile { Title = title, User = nameBox.Text.Trim(), Password = passBox.Text, NeverExpires = neverRb.Checked });
                log.Ok(L.T("Perfil salvo: ") + title);
                RefreshProfiles();
                profBox.SelectedItem = AdminProfiles.All.Select(p => p.Title).FirstOrDefault(x => x.Equals(title, StringComparison.CurrentCultureIgnoreCase));
            }
            catch (Exception ex) { log.Err(L.T("Não foi possível salvar o perfil: ") + ex.Message); }
        }

        void DeleteProfile()
        {
            var p = Selected();
            if (p == null) return;
            if (MessageBox.Show(FindForm(), L.T("Excluir o perfil ") + p.Title + L.T("? Isso não pode ser desfeito."), "Manager IA", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try { AdminProfiles.Remove(p.Title); log.Ok(L.T("Perfil excluído: ") + p.Title); }
            catch (Exception ex) { log.Err(L.T("Não foi possível excluir o perfil: ") + ex.Message); }
            RefreshProfiles();
        }
    }
}