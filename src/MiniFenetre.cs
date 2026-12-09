// Petite fenêtre toujours au premier plan : nom de la dictée, rentrer, fermer, −5 s, lecture/pause, +5 s, vitesse.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class MiniFenetre : Form
{
    public event Action<string, double> Commande;
    public event Action Rentrer;

    const int Largeur = 300, Hauteur = 142;
    static readonly Color Fond = Color.FromArgb(31, 35, 40), Titre = Color.FromArgb(22, 25, 29),
        Touche = Color.FromArgb(55, 61, 69), Survol = Color.FromArgb(75, 83, 93), Encre = Color.FromArgb(238, 240, 242),
        Discret = Color.FromArgb(150, 158, 167), Accent = Color.FromArgb(104, 176, 222), Rouge = Color.FromArgb(196, 43, 28);

    // Zones cliquables, en pixels à 100 %.
    static readonly Rectangle ZoneRentrer = new Rectangle(232, 0, 34, 28), ZoneFermer = new Rectangle(266, 0, 34, 28),
        ZoneRecul = new Rectangle(10, 36, 90, 36), ZoneLecture = new Rectangle(105, 36, 90, 36), ZoneAvance = new Rectangle(200, 36, 90, 36),
        ZoneBarre = new Rectangle(10, 79, 280, 12);
    // Même liste que dans la page du lecteur.
    static readonly double[] Vitesses = { 0.25, 0.5, 0.75, 1, 1.25, 1.5, 2 };
    static Rectangle ZoneVitesse(int i) { return new Rectangle(10 + i * 40, 114, 38, 22); }

    readonly Reglages reglages;
    readonly float echelle;
    readonly ToolTip bulle = new ToolTip();
    Rectangle survol, appui;
    string nom = "", temps = "0:00 / 0:00";
    bool pret, enLecture;
    double fraction, vitesse = 1;

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribut, ref int valeur, int taille);

    public MiniFenetre(Reglages reglages, Icon icone)
    {
        this.reglages = reglages;
        Text = "Lecteur DS2";
        Icon = icone;
        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        KeyPreview = true;
        BackColor = Fond;
        using (Graphics g = CreateGraphics()) echelle = g.DpiX / 96f;
        ClientSize = new Size((int)(Largeur * echelle), (int)(Hauteur * echelle));

        StartPosition = FormStartPosition.Manual;
        Point voulu = new Point(reglages.MiniX, reglages.MiniY);
        Rectangle ecran = Screen.PrimaryScreen.WorkingArea;
        bool visible = reglages.MiniPlacee && Array.Exists(Screen.AllScreens,
            s => s.WorkingArea.Contains(new Point(voulu.X + Width / 2, voulu.Y + 10)));
        Location = visible ? voulu : new Point(ecran.Right - Width - 24, ecran.Bottom - Height - 24);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int arrondi = 2;   // coins arrondis (Windows 11 ; ignoré ailleurs)
        DwmSetWindowAttribute(Handle, 33, ref arrondi, 4);
    }

    public void Afficher(Dictionary<string, object> etat)
    {
        nom = etat["nom"] as string ?? "";
        temps = (string)etat["temps"];
        pret = (bool)etat["pret"];
        enLecture = (bool)etat["enLecture"];
        fraction = Convert.ToDouble(etat["fraction"]);
        if (etat.ContainsKey("vitesse")) vitesse = Convert.ToDouble(etat["vitesse"]);
        Invalidate();
    }

    void Envoyer(string commande, double valeur)
    {
        if (pret && Commande != null) Commande(commande, valeur);
    }

    // Les flèches remplacent les boutons : bas = lecture/pause, gauche = −5 s, droite = +5 s.
    protected override bool ProcessCmdKey(ref Message msg, Keys touche)
    {
        if (touche != Keys.Space && reglages.FlechesDesactivees) return base.ProcessCmdKey(ref msg, touche);
        bool repetition = (msg.LParam.ToInt64() & 0x40000000) != 0;
        switch (touche)
        {
            case Keys.Down:
            case Keys.Space: if (!repetition) Envoyer("basculer", 0); return true;
            case Keys.Left: Envoyer("reculer", 0); return true;
            case Keys.Right: Envoyer("avancer", 0); return true;
            case Keys.Up: return true;
        }
        return base.ProcessCmdKey(ref msg, touche);
    }

    Point Logique(Point p) { return new Point((int)(p.X / echelle), (int)(p.Y / echelle)); }

    Rectangle ZoneSous(Point p)
    {
        foreach (Rectangle z in new[] { ZoneRentrer, ZoneFermer, ZoneRecul, ZoneLecture, ZoneAvance, ZoneBarre })
            if (z.Contains(p)) return z;
        for (int i = 0; i < Vitesses.Length; i++)
            if (ZoneVitesse(i).Contains(p)) return ZoneVitesse(i);
        return Rectangle.Empty;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left && appui == ZoneBarre) Chercher(Logique(e.Location));
        Rectangle z = ZoneSous(Logique(e.Location));
        if (z == survol || e.Button == MouseButtons.Left) return;
        survol = z;
        bulle.SetToolTip(this, z == ZoneRentrer ? "Revenir au lecteur" : z == ZoneFermer ? "Fermer la mini-fenêtre" : "");
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        survol = Rectangle.Empty;
        Invalidate();
    }

    void Chercher(Point p)
    {
        Envoyer("aller", Math.Max(0, Math.Min(1, (p.X - ZoneBarre.X) / (double)ZoneBarre.Width)));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Point p = Logique(e.Location);
        appui = ZoneSous(p);
        if (appui == ZoneBarre) Chercher(p);
        else if (appui == Rectangle.Empty)
        {
            ReleaseCapture();   // déplacement de la fenêtre à la souris
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        Rectangle z = ZoneSous(Logique(e.Location));
        if (z != appui) return;   // relâché ailleurs : clic annulé
        if (z == ZoneFermer) Close();
        else if (z == ZoneRentrer) { if (Rentrer != null) Rentrer(); }
        else if (z == ZoneRecul) Envoyer("reculer", 0);
        else if (z == ZoneLecture) Envoyer("basculer", 0);
        else if (z == ZoneAvance) Envoyer("avancer", 0);
        else for (int i = 0; i < Vitesses.Length; i++)
            if (z == ZoneVitesse(i) && Commande != null) Commande("vitesse", Vitesses[i]);   // possible même sans dictée chargée
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.ScaleTransform(echelle, echelle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using (var b = new SolidBrush(Titre)) g.FillRectangle(b, 0, 0, Largeur, 28);
        if (survol == ZoneRentrer) using (var b = new SolidBrush(Touche)) g.FillRectangle(b, ZoneRentrer);
        if (survol == ZoneFermer) using (var b = new SolidBrush(Rouge)) g.FillRectangle(b, ZoneFermer);

        using (var police = new Font("Segoe UI", 12f, GraphicsUnit.Pixel))
        using (var gras = new Font("Segoe UI Semibold", 13f, GraphicsUnit.Pixel))
        using (var encre = new SolidBrush(Encre))
        using (var discret = new SolidBrush(Discret))
        using (var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (var coupe = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            string titre = System.Text.RegularExpressions.Regex.Replace(nom, @"\.ds[s2]$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            g.DrawString(titre.Length > 0 ? titre : "Aucune dictée", police, encre, new RectangleF(10, 0, 216, 28), coupe);

            using (var trait = new Pen(Encre, 1.2f))
            {
                // Rentrer : flèche vers l'intérieur d'un cadre.
                g.DrawLines(trait, new[] { new Point(247, 9), new Point(243, 9), new Point(243, 19), new Point(255, 19), new Point(255, 15) });
                g.DrawLine(trait, 256, 8, 249, 15);
                g.DrawLines(trait, new[] { new Point(249, 11), new Point(249, 15), new Point(253, 15) });
                // Fermer.
                g.DrawLine(trait, 278, 9, 288, 19);
                g.DrawLine(trait, 288, 9, 278, 19);
            }

            Color texte = pret ? Encre : Discret;
            foreach (Rectangle z in new[] { ZoneRecul, ZoneLecture, ZoneAvance })
                using (var forme = Arrondi(z, 4))
                using (var b = new SolidBrush(pret && survol == z ? Survol : Touche)) g.FillPath(b, forme);
            using (var b = new SolidBrush(texte))
            {
                g.DrawString("−5 s", gras, b, ZoneRecul, centre);
                g.DrawString("+5 s", gras, b, ZoneAvance, centre);
                if (enLecture)
                {
                    g.FillRectangle(b, 144, 47, 4, 14);
                    g.FillRectangle(b, 152, 47, 4, 14);
                }
                else g.FillPolygon(b, new[] { new Point(145, 46), new Point(158, 54), new Point(145, 62) });
            }

            using (var b = new SolidBrush(Touche)) g.FillRectangle(b, ZoneBarre.X, 83, ZoneBarre.Width, 4);
            using (var b = new SolidBrush(Accent)) g.FillRectangle(b, ZoneBarre.X, 83, (float)(ZoneBarre.Width * fraction), 4);
            g.DrawString(temps, police, discret, new RectangleF(0, 91, Largeur, 17), centre);

            // Vitesse de lecture : la vitesse en cours est en couleur.
            var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            using (var petite = new Font("Segoe UI", 11f, GraphicsUnit.Pixel))
                for (int i = 0; i < Vitesses.Length; i++)
                {
                    Rectangle z = ZoneVitesse(i);
                    bool choisie = Math.Abs(vitesse - Vitesses[i]) < 0.001;
                    using (var forme = Arrondi(z, 4))
                    using (var fond = new SolidBrush(choisie ? Accent : survol == z ? Survol : Touche)) g.FillPath(fond, forme);
                    using (var b = new SolidBrush(choisie ? Titre : Encre))
                        g.DrawString(Vitesses[i].ToString("0.##", fr) + "×", petite, b, z, centre);
                }
        }
    }

    static GraphicsPath Arrondi(Rectangle r, int rayon)
    {
        var p = new GraphicsPath();
        int d = rayon * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        reglages.MiniX = Location.X;
        reglages.MiniY = Location.Y;
        reglages.MiniPlacee = true;
        reglages.Enregistrer();
        bulle.Dispose();
        base.OnFormClosing(e);
    }
}
