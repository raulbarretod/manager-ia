using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ManagerIA
{
    // Preferências do técnico (idioma e tema), guardadas no registro do usuário.
    static class Prefs
    {
        const string Key = @"Software\ManagerIA";
        public static bool En, Dark;

        public static void Load()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    if (k != null) { Read(k); return; }
                }
                // primeira execução: aproveita o idioma e o tema escolhidos numa versão anterior do programa
                using (var software = Registry.CurrentUser.OpenSubKey("Software"))
                {
                    foreach (var name in software.GetSubKeyNames())
                    {
                        try
                        {
                            using (var k = software.OpenSubKey(name + @"\CONTROLLER"))
                            {
                                if (k == null || k.GetValue("Language") == null || k.GetValue("Theme") == null) continue;
                                Read(k);
                            }
                            Save();
                            return;
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        static void Read(RegistryKey k)
        {
            En = Convert.ToString(k.GetValue("Language", "pt")) == "en";
            Dark = Convert.ToString(k.GetValue("Theme", "light")) == "dark";
        }

        public static void Save()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    k.SetValue("Language", En ? "en" : "pt");
                    k.SetValue("Theme", Dark ? "dark" : "light");
                }
            }
            catch { }
        }
    }

    // Modo escuro nos controles nativos do Windows (listas, campos, rolagem, barra de título).
    static class DarkMode
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        const int LVM_GETHEADER = 0x101F;

        public static void TitleBar(Form f)
        {
            try
            {
                int on = Theme.Dark ? 1 : 0;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
            }
            catch { }
        }

        public static void ListView(ListView lv)
        {
            if (!Theme.Dark) return;
            try
            {
                SetWindowTheme(lv.Handle, "DarkMode_Explorer", null);
                var header = SendMessage(lv.Handle, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
                if (header != IntPtr.Zero) SetWindowTheme(header, "DarkMode_ItemsView", null);
            }
            catch { }
        }

        static void Scroll(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }

        // Aplica as cores do tema em campos e caixas criados com as cores padrão do Windows.
        public static void Apply(Control root)
        {
            if (!Theme.Dark || root == null) return;
            var self = root as ScrollableControl;
            if (self != null && self.Parent == null && self.AutoScroll)
            {
                if (root.IsHandleCreated) Scroll(root); else root.HandleCreated += delegate { Scroll(root); };
            }
            foreach (Control c in root.Controls)
            {
                if (c is TextBox)
                {
                    c.BackColor = Theme.Surface2; c.ForeColor = Theme.Fg;
                    ((TextBox)c).BorderStyle = BorderStyle.FixedSingle;
                    if (((TextBox)c).Multiline) { if (c.IsHandleCreated) Scroll(c); else c.HandleCreated += delegate { Scroll(c); }; }
                }
                else if (c is ComboBox)
                {
                    c.BackColor = Theme.Surface2; c.ForeColor = Theme.Fg; ((ComboBox)c).FlatStyle = FlatStyle.Flat;
                    if (c.IsHandleCreated) Scroll(c); else c.HandleCreated += delegate { Scroll(c); };
                }
                else if (c is CheckBox) c.ForeColor = Theme.Fg;
                else if (c is RichTextBox || (c is ScrollableControl && ((ScrollableControl)c).AutoScroll))
                {
                    if (c.IsHandleCreated) Scroll(c); else c.HandleCreated += delegate { Scroll(c); };
                }
                if (c.HasChildren) Apply(c);
            }
        }
    }

    // Logo da ManagerIA: o "M" azul e o nome "Manager IA" (o texto branco fica escuro no tema claro).
    static class Logo
    {
        static Image Load(string name)
        {
            try
            {
                using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("ManagerIA." + name))
                using (var img = Image.FromStream(s)) return new Bitmap(img);
            }
            catch { return new Bitmap(1, 1); }
        }

        static void Fit(Graphics g, Image src, Rectangle box)
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            double k = Math.Min((double)box.Width / src.Width, (double)box.Height / src.Height);
            int w = (int)Math.Round(src.Width * k), h = (int)Math.Round(src.Height * k);
            g.DrawImage(src, new Rectangle(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h));
        }

        // Só o "M", centralizado numa área w x h.
        public static Bitmap Icon(int w, int h)
        {
            var bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppArgb);
            using (var m = Load("LogoM.png"))
            using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Transparent); Fit(g, m, new Rectangle(0, 0, bmp.Width, bmp.Height)); }
            return bmp;
        }

        public static Bitmap Get(int size) { return Icon(size, size); }

        // Logo completa: "M" + "Manager IA", com a altura pedida.
        public static Bitmap Full(int height) { return Full(height, Theme.Dark); }

        // dark = texto branco (fundo escuro); senão o texto fica escuro.
        public static Bitmap Full(int height, bool dark)
        {
            using (var m = Load("LogoM.png"))
            using (var t = Load("LogoTexto.png"))
            {
                int mh = height, mw = (int)Math.Round((double)m.Width * mh / m.Height);
                int th = (int)Math.Round(height * 0.56), tw = (int)Math.Round((double)t.Width * th / t.Height);
                int gap = Math.Max(4, height / 4);
                var bmp = new Bitmap(mw + gap + tw, height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    Fit(g, m, new Rectangle(0, 0, mw, mh));
                    Fit(g, t, new Rectangle(mw + gap, (height - th) / 2, tw, th));
                }
                if (!dark)
                    for (int y = 0; y < bmp.Height; y++)
                        for (int x = mw + gap; x < bmp.Width; x++)
                        {
                            var p = bmp.GetPixel(x, y);
                            if (p.A == 0) continue;
                            bool gray = Math.Abs(p.R - p.G) < 40 && Math.Abs(p.G - p.B) < 40;
                            if (gray) bmp.SetPixel(x, y, Color.FromArgb(p.A, 22, 32, 46));
                        }
                return bmp;
            }
        }
    }}
