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
    readonly Fleches fleches = new Fleches();
    MiniFenetre mini;
    Dictionary<string, object> etat;
    string sousDossier = "";       // position dans le dossier choisi (chemin relatif)
    bool dicteeChargee, boiteOuverte;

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
        if (fleches != null)
        {
            string action = fleches.Traiter(ref m);
            if (action != null) Commander(action);
        }
        base.WndProc(ref m);
    }

    // Les flèches ne sont réservées que si la case est cochée et qu'une dictée est chargée.
    void ReglerFleches()
    {
        if (!fleches.Reserver(Handle, !reglages.FlechesDesactivees && dicteeChargee && !boiteOuverte))
            Informer("Une des flèches est déjà utilisée par un autre logiciel");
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
            dicteeChargee = (bool)m["pret"];
            ReglerFleches();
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
                    Envoyer(new { type = "fleches", actif = !reglages.FlechesDesactivees });
                    sousDossier = "";
                    EnvoyerDossier();
                    MiseAJour.Verifier(this, false, Informer);
                    break;
                case "choisirDossier": ChoisirDossier(); break;
                case "actualiser": EnvoyerDossier(); break;
                case "entrer": Entrer((string)m["nom"]); break;
                case "remonter":
                    sousDossier = Path.GetDirectoryName(sousDossier) ?? "";
                    EnvoyerDossier();
                    break;
                case "lire": EnvoyerContenu((string)m["chemin"]); break;
                case "fleches":
                    reglages.FlechesDesactivees = !(bool)m["actif"];
                    reglages.Enregistrer();
                    ReglerFleches();
                    break;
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
            // La boîte de choix se parcourt avec les flèches : on les libère le temps qu'elle est ouverte.
            boiteOuverte = true;
            ReglerFleches();
            DialogResult reponse = choix.ShowDialog(this);
            boiteOuverte = false;
            ReglerFleches();
            if (reponse != DialogResult.OK) return;
            reglages.Dossier = choix.SelectedPath;
            reglages.Enregistrer();
            sousDossier = "";
            EnvoyerDossier();
        }
    }

    // Chemin complet d'un élément du dossier choisi ; refuse tout ce qui en sortirait.
    string DansLeDossier(string relatif)
    {
        string racine = Path.GetFullPath(reglages.Dossier).TrimEnd('\\') + "\\";
        string complet = Path.GetFullPath(Path.Combine(racine, relatif));
        if (relatif.Length > 0 && !complet.StartsWith(racine, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Chemin refusé.");
        return complet;
    }

    void Entrer(string nom)
    {
        if (nom != Path.GetFileName(nom) || nom == "..") return;
        sousDossier = Path.Combine(sousDossier, nom);
        EnvoyerDossier();
    }

    // Liste les sous-dossiers, et regroupe chaque « x.ds2 » avec son fichier d'informations « x.ds2.xml ».
    void EnvoyerDossier()
    {
        if (string.IsNullOrEmpty(reglages.Dossier)) return;
        var dossiers = new List<string>();
        var fichiers = new List<object>();
        string erreur = null, affiche = reglages.Dossier;
        try
        {
            // Un sous-dossier supprimé entre-temps ramène au dossier choisi.
            if (sousDossier.Length > 0 && !Directory.Exists(DansLeDossier(sousDossier))) sousDossier = "";
            string courant = sousDossier.Length > 0 ? DansLeDossier(sousDossier) : reglages.Dossier;
            affiche = courant;

            foreach (DirectoryInfo d in new DirectoryInfo(courant).EnumerateDirectories())
                if ((d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0) dossiers.Add(d.Name);
            dossiers.Sort(StringComparer.CurrentCultureIgnoreCase);

            var noms = new SortedDictionary<string, bool[]>(StringComparer.CurrentCultureIgnoreCase);
            foreach (string chemin in Directory.EnumerateFiles(courant))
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
                    try { xml = File.ReadAllText(Path.Combine(courant, n.Key + ".xml")); }
                    catch (IOException) { }
                fichiers.Add(new { nom = n.Key, present = n.Value[0], xml = xml });
            }
        }
        catch (Exception e)
        {
            if (!(e is IOException || e is UnauthorizedAccessException)) throw;
            erreur = "Dossier inaccessible : " + e.Message;
        }
        Envoyer(new { type = "dossier", chemin = affiche, racine = reglages.Dossier, sous = sousDossier,
            dossiers = dossiers, fichiers = fichiers, erreur = erreur });
    }

    void EnvoyerContenu(string relatif)
    {
        try
        {
            // Seul un fichier .ds2 situé dans le dossier choisi peut être lu.
            if (!relatif.EndsWith(".ds2", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Nom de fichier refusé.");
            byte[] octets = File.ReadAllBytes(DansLeDossier(relatif));
            Envoyer(new { type = "contenu", chemin = relatif, donnees = Convert.ToBase64String(octets) });
        }
        catch (Exception e)
        {
            Envoyer(new { type = "contenu", chemin = relatif, erreur = e.Message });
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
