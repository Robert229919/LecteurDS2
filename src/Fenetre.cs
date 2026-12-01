// Fenêtre principale : affiche la page du lecteur et lui donne accès au dossier de dictées.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

class Fenetre : Form
{
    const string Origine = "https://lecteur.example/";
    readonly WebView2 vue = new WebView2 { Dock = DockStyle.Fill };
    readonly Reglages reglages = Reglages.Charger();
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    readonly Pedalier pedalier;
    MiniFenetre mini;
    Dictionary<string, object> etat;

    public Fenetre()
    {
        Text = "Lecteur DS2";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        float echelle;
        using (Graphics g = CreateGraphics()) echelle = g.DpiX / 96f;
        Rectangle ecran = Screen.PrimaryScreen.WorkingArea;
        ClientSize = new Size(Math.Min((int)(700 * echelle), ecran.Width), Math.Min((int)(620 * echelle), ecran.Height - 60));
        MinimumSize = new Size((int)(520 * echelle), (int)(420 * echelle));
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        Controls.Add(vue);

        pedalier = new Pedalier(reglages);
        pedalier.Action += Commander;
        pedalier.Message += Informer;

        Load += async delegate
        {
            try
            {
                CoreWebView2Environment.SetLoaderDllFolderPath(Programme.Composants);
                var options = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required");
                var environnement = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Programme.Donnees, "profil"), options);
                await vue.EnsureCoreWebView2Async(environnement);
                Preparer(vue.CoreWebView2);
            }
            catch (Exception e)
            {
                MessageBox.Show(this, "Le composant Microsoft Edge WebView2 n'a pas pu démarrer.\n\n" + e.Message,
                    "Lecteur DS2", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        };
        Activated += delegate { if (vue.CoreWebView2 != null) vue.Focus(); };
    }

    void Preparer(CoreWebView2 web)
    {
        web.Settings.AreDefaultContextMenusEnabled = false;
        web.Settings.AreDevToolsEnabled = false;
        web.Settings.AreBrowserAcceleratorKeysEnabled = false;
        web.Settings.IsStatusBarEnabled = false;
        web.Settings.IsZoomControlEnabled = false;
        web.Settings.IsReputationCheckingRequired = false;
        web.SetVirtualHostNameToFolderMapping("lecteur.example", Path.Combine(Programme.Donnees, "page"),
            CoreWebView2HostResourceAccessKind.Deny);
        web.NavigationStarting += (s, e) => { if (!e.Uri.StartsWith(Origine, StringComparison.Ordinal)) e.Cancel = true; };
        web.NewWindowRequested += (s, e) => e.Handled = true;
        web.WebMessageReceived += Recevoir;
        web.Navigate(Origine + "lecteur.html");
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (pedalier != null) pedalier.Ecouter(Handle);
    }

    protected override void WndProc(ref Message m)
    {
        if (pedalier != null) pedalier.Traiter(ref m);
        base.WndProc(ref m);
    }

    void Envoyer(object message)
    {
        if (vue.CoreWebView2 != null) vue.CoreWebView2.PostWebMessageAsJson(json.Serialize(message));
    }

    void Informer(string texte) { Envoyer(new { type = "message", texte = texte }); }

    void Commander(string nom) { Commander(nom, 0); }
    void Commander(string nom, double valeur) { Envoyer(new { type = "commande", nom = nom, valeur = valeur }); }

    void Recevoir(object source, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(Origine, StringComparison.Ordinal)) return;
        var m = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
        string type = (string)m["type"];
        if (type == "etat")
        {
            etat = m;
            if (mini != null) mini.Afficher(m);
            return;
        }
        // Les actions qui ouvrent une boîte de dialogue sont différées : WebView2 l'exige.
        BeginInvoke((Action)delegate
        {
            switch (type)
            {
                case "pret":
                    Envoyer(new { type = "version", numero = Programme.Version.ToString(3) });
                    if (!string.IsNullOrEmpty(reglages.Dossier)) EnvoyerDossier();
                    MiseAJour.Verifier(this, false, Informer);
                    break;
                case "choisirDossier": ChoisirDossier(); break;
                case "actualiser": EnvoyerDossier(); break;
                case "lire": EnvoyerContenu((string)m["nom"]); break;
                case "mini": OuvrirMini(); break;
                case "pedales": pedalier.Configurer(this); break;
                case "maj": MiseAJour.Verifier(this, true, Informer); break;
            }
        });
    }

    void ChoisirDossier()
    {
        using (var choix = new FolderBrowserDialog())
        {
            choix.Description = "Dossier contenant les dictées (.ds2)";
            choix.ShowNewFolderButton = false;
            if (!string.IsNullOrEmpty(reglages.Dossier)) choix.SelectedPath = reglages.Dossier;
            if (choix.ShowDialog(this) != DialogResult.OK) return;
            reglages.Dossier = choix.SelectedPath;
            reglages.Enregistrer();
            EnvoyerDossier();
        }
    }

    // Regroupe chaque « x.ds2 » avec son fichier d'informations « x.ds2.xml ».
    void EnvoyerDossier()
    {
        if (string.IsNullOrEmpty(reglages.Dossier)) return;
        var fichiers = new List<object>();
        string erreur = null;
        try
        {
            var noms = new SortedDictionary<string, bool[]>(StringComparer.CurrentCultureIgnoreCase);
            foreach (string chemin in Directory.EnumerateFiles(reglages.Dossier))
            {
                Match r = Regex.Match(Path.GetFileName(chemin), @"^(.*\.ds2)(\.xml)?$", RegexOptions.IgnoreCase);
                if (!r.Success) continue;
                bool[] presence;
                if (!noms.TryGetValue(r.Groups[1].Value, out presence)) noms[r.Groups[1].Value] = presence = new bool[2];
                presence[r.Groups[2].Success ? 1 : 0] = true;
            }
            foreach (var n in noms)
            {
                string xml = null;
                if (n.Value[1])
                    try { xml = File.ReadAllText(Path.Combine(reglages.Dossier, n.Key + ".xml")); }
                    catch (IOException) { }
                fichiers.Add(new { nom = n.Key, present = n.Value[0], xml = xml });
            }
        }
        catch (Exception e)
        {
            if (!(e is IOException || e is UnauthorizedAccessException)) throw;
            erreur = "Dossier inaccessible : " + e.Message;
        }
        Envoyer(new { type = "dossier", chemin = reglages.Dossier, fichiers = fichiers, erreur = erreur });
    }

    void EnvoyerContenu(string nom)
    {
        try
        {
            // Seul un fichier .ds2 du dossier choisi peut être lu.
            if (nom != Path.GetFileName(nom) || !nom.EndsWith(".ds2", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Nom de fichier refusé.");
            byte[] octets = File.ReadAllBytes(Path.Combine(reglages.Dossier, nom));
            Envoyer(new { type = "contenu", nom = nom, donnees = Convert.ToBase64String(octets) });
        }
        catch (Exception e)
        {
            Envoyer(new { type = "contenu", nom = nom, erreur = e.Message });
        }
    }

    void OuvrirMini()
    {
        if (mini == null)
        {
            mini = new MiniFenetre(reglages, Icon);
            mini.Commande += Commander;
            mini.Rentrer += Revenir;
            mini.FormClosed += delegate { mini = null; };
            if (etat != null) mini.Afficher(etat);
            mini.Show();
        }
        mini.Activate();
        WindowState = FormWindowState.Minimized;
    }

    void Revenir()
    {
        if (mini != null) mini.Close();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (mini != null) mini.Close();
        base.OnFormClosed(e);
    }
}
