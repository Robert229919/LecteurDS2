// Fenêtre principale : affiche la page du lecteur et lui donne accès aux dossiers de dictées.
using System;
using System.Collections;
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
    readonly float echelle;
    MiniFenetre mini;
    Dictionary<string, object> etat;
    readonly string[] sous = { "", "" };   // position de chaque volet dans son dossier choisi (chemin relatif)
    bool dicteeChargee, boiteOuverte, saisieEnCours;

    public Fenetre()
    {
        Text = "Lecteur DS2";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using (Graphics g = CreateGraphics()) echelle = g.DpiX / 96f;
        Rectangle ecran = Screen.PrimaryScreen.WorkingArea;
        ClientSize = new Size(Math.Min((int)((reglages.DeuxVolets ? 1100 : 700) * echelle), ecran.Width),
            Math.Min((int)(660 * echelle), ecran.Height - 60));
        MinimumSize = new Size((int)(520 * echelle), (int)(460 * echelle));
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
        Activated += delegate
        {
            if (vue.CoreWebView2 == null) return;
            vue.Focus();
            EnvoyerCoupes();   // le presse-papiers a pu changer dans un autre logiciel
        };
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

    // Les flèches ne sont réservées que si la case est cochée et qu'une dictée est chargée,
    // et jamais pendant la saisie d'un nom ou l'affichage d'une boîte de dialogue.
    void ReglerFleches()
    {
        if (!fleches.Reserver(Handle, !reglages.FlechesDesactivees && dicteeChargee && !boiteOuverte && !saisieEnCours))
            Informer("Une des flèches est déjà utilisée par un autre logiciel");
    }

    void AvecBoite(Action action)
    {
        boiteOuverte = true;
        ReglerFleches();
        try { action(); }
        finally { boiteOuverte = false; ReglerFleches(); }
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
            try { Traiter(type, m); }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
                      || ex is NotSupportedException || ex is System.Runtime.InteropServices.ExternalException)) throw;
                AvecBoite(() => Explorateur.Alerter(this, ex.Message));
                Actualiser();
            }
        });
    }

    void Traiter(string type, Dictionary<string, object> m)
    {
        object v;
        int volet = m.TryGetValue("volet", out v) && Convert.ToInt32(v) == 1 ? 1 : 0;
        switch (type)
        {
            case "pret":
                Envoyer(new { type = "version", numero = Programme.Version.ToString(3) });
                Envoyer(new { type = "fleches", actif = !reglages.FlechesDesactivees });
                Envoyer(new { type = "volets", deux = reglages.DeuxVolets });
                sous[0] = sous[1] = "";
                EnvoyerArchive();
                EnvoyerDossier(0);
                EnvoyerDossier(1);
                EnvoyerCoupes();
                MiseAJour.Verifier(this, false, Informer);
                break;
            case "choisirDossier": ChoisirDossier(volet); break;
            case "actualiser": Actualiser(); break;
            case "entrer": Entrer(volet, (string)m["nom"]); break;
            case "remonter":
                sous[volet] = Path.GetDirectoryName(sous[volet]) ?? "";
                EnvoyerDossier(volet);
                break;
            case "deuxVolets": DeuxVolets((bool)m["actif"]); break;
            case "lire": EnvoyerContenu(volet, (string)m["chemin"]); break;

            case "copier":
            case "couper":
                Explorateur.Memoriser(Elements(volet, m["elements"]), type == "couper");
                EnvoyerCoupes();
                break;
            case "coller": Coller(volet, m.TryGetValue("dans", out v) ? v as string : null); break;
            case "deposer": Deposer(m); break;
            case "renommer": Renommer(volet, m); break;
            case "supprimer": Supprimer(volet, m["elements"]); break;
            case "archiver": Archiver(volet, m["elements"]); break;
            case "dossierArchive": ChoisirArchive(); break;
            case "nouveauDossier":
                string ici = Courant(volet);
                if (ici == null) break;
                string nom = Explorateur.NouveauDossier(ici);
                Actualiser();
                Envoyer(new { type = "nommer", volet = volet, nom = nom });
                break;
            case "saisie":
                saisieEnCours = (bool)m["actif"];
                ReglerFleches();
                break;

            case "fleches":
                reglages.FlechesDesactivees = !(bool)m["actif"];
                reglages.Enregistrer();
                ReglerFleches();
                break;
            case "mini": OuvrirMini(); break;
            case "pedales": AvecBoite(() => pedalier.Configurer(this)); break;
            case "maj": MiseAJour.Verifier(this, true, Informer); break;
        }
    }

    /* ---------- Dossiers ---------- */

    string Racine(int volet) { return volet == 0 ? reglages.Dossier : reglages.Dossier2; }

    void ChoisirDossier(int volet)
    {
        string choisi = null;
        AvecBoite(() => choisi = ChoixDossier.Demander(this, "Dossier contenant les dictées (.ds2, .dss)", Racine(volet)));
        if (choisi == null) return;
        if (volet == 0) reglages.Dossier = choisi; else reglages.Dossier2 = choisi;
        reglages.Enregistrer();
        sous[volet] = "";
        EnvoyerDossier(volet);
    }

    void DeuxVolets(bool actif)
    {
        reglages.DeuxVolets = actif;
        reglages.Enregistrer();
        // La fenêtre s'élargit pour loger les deux listes côte à côte.
        if (actif && WindowState == FormWindowState.Normal)
        {
            Rectangle ecran = Screen.FromControl(this).WorkingArea;
            int largeur = Math.Min((int)(1100 * echelle), ecran.Width);
            if (Width < largeur)
            {
                int gauche = Math.Max(ecran.Left, Math.Min(Left - (largeur - Width) / 2, ecran.Right - largeur));
                SetBounds(gauche, Top, largeur, Height);
            }
        }
        Envoyer(new { type = "volets", deux = actif });
        EnvoyerDossier(1);
    }

    // Chemin complet d'un élément d'un dossier choisi ; refuse tout ce qui en sortirait.
    string DansLeDossier(int volet, string relatif)
    {
        string racine = Path.GetFullPath(Racine(volet)).TrimEnd('\\') + "\\";
        string complet = Path.GetFullPath(Path.Combine(racine, relatif));
        if (relatif.Length > 0 && !complet.StartsWith(racine, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Chemin refusé.");
        return complet;
    }

    // Dossier affiché par un volet, ou null si aucun n'est choisi.
    string Courant(int volet)
    {
        if (string.IsNullOrEmpty(Racine(volet))) return null;
        return sous[volet].Length > 0 ? DansLeDossier(volet, sous[volet]) : Racine(volet);
    }

    static bool NomSimple(string nom) { return !string.IsNullOrEmpty(nom) && nom != "." && nom != ".." && nom == Path.GetFileName(nom); }

    void Entrer(int volet, string nom)
    {
        if (!NomSimple(nom)) return;
        sous[volet] = Path.Combine(sous[volet], nom);
        EnvoyerDossier(volet);
    }

    void Actualiser()
    {
        EnvoyerDossier(0);
        EnvoyerDossier(1);
        EnvoyerCoupes();
    }

    // Liste les sous-dossiers, et regroupe chaque dictée (.ds2 ou .dss) avec son fichier d'informations « .xml ».
    void EnvoyerDossier(int volet)
    {
        if (string.IsNullOrEmpty(Racine(volet))) return;
        var dossiers = new List<string>();
        var fichiers = new List<object>();
        string erreur = null, affiche = Racine(volet);
        try
        {
            // Un sous-dossier supprimé ou renommé entre-temps ramène au dossier choisi.
            if (sous[volet].Length > 0 && !Directory.Exists(DansLeDossier(volet, sous[volet]))) sous[volet] = "";
            string courant = Courant(volet);
            affiche = courant;

            foreach (DirectoryInfo d in new DirectoryInfo(courant).EnumerateDirectories())
                if ((d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0) dossiers.Add(d.Name);
            dossiers.Sort(StringComparer.CurrentCultureIgnoreCase);

            var noms = new SortedDictionary<string, bool[]>(StringComparer.CurrentCultureIgnoreCase);
            foreach (string chemin in Directory.EnumerateFiles(courant))
            {
                Match r = Regex.Match(Path.GetFileName(chemin), @"^(.*\.ds[s2])(\.xml)?$", RegexOptions.IgnoreCase);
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
        Envoyer(new { type = "dossier", volet = volet, chemin = affiche, sous = sous[volet],
            dossiers = dossiers, fichiers = fichiers, erreur = erreur });
    }

    void EnvoyerContenu(int volet, string relatif)
    {
        try
        {
            // Seule une dictée (.ds2 ou .dss) située dans le dossier choisi peut être lue.
            if (!Regex.IsMatch(relatif, @"\.ds[s2]$", RegexOptions.IgnoreCase))
                throw new IOException("Nom de fichier refusé.");
            byte[] octets = File.ReadAllBytes(DansLeDossier(volet, relatif));
            Envoyer(new { type = "contenu", volet = volet, chemin = relatif, donnees = Convert.ToBase64String(octets) });
        }
        catch (Exception e)
        {
            Envoyer(new { type = "contenu", volet = volet, chemin = relatif, erreur = e.Message });
        }
    }

    /* ---------- Opérations sur les fichiers ---------- */

    // Lignes désignées par la page, toujours prises dans le dossier affiché par le volet.
    List<Element> Elements(int volet, object liste)
    {
        var elements = new List<Element>();
        string ici = Courant(volet);
        if (ici == null) return elements;
        foreach (Dictionary<string, object> d in (IEnumerable)liste)
        {
            string nom = (string)d["nom"];
            if (NomSimple(nom)) elements.Add(new Element { Parent = ici, Nom = nom, EstDossier = (bool)d["dossier"] });
        }
        return elements;
    }

    // Dossier de destination : celui du volet, ou l'un de ses sous-dossiers.
    string Destination(int volet, string dans)
    {
        string ici = Courant(volet);
        if (ici == null || string.IsNullOrEmpty(dans)) return ici;
        return NomSimple(dans) ? Path.Combine(ici, dans) : null;
    }

    void Coller(int volet, string dans)
    {
        string destination = Destination(volet, dans);
        bool couper;
        List<string> chemins = Explorateur.PressePapiers(out couper);
        if (destination == null) return;
        if (chemins.Count == 0) { Informer("Rien à coller : copiez ou coupez d'abord un élément"); return; }
        AvecBoite(() => Explorateur.Transferer(this, Element.DepuisChemins(chemins), destination, couper));
        if (couper) Clipboard.Clear();
        Actualiser();
    }

    // Glisser-déposer : comme l'Explorateur, déplace sur le même lecteur et copie vers un autre
    // (Ctrl force la copie, Maj force le déplacement).
    void Deposer(Dictionary<string, object> m)
    {
        int de = Convert.ToInt32(m["de"]) == 1 ? 1 : 0, vers = Convert.ToInt32(m["vers"]) == 1 ? 1 : 0;
        List<Element> elements = Elements(de, m["elements"]);
        string destination = Destination(vers, m["dans"] as string);
        if (destination == null || elements.Count == 0) return;
        bool deplacer = (bool)m["maj"] || (!(bool)m["ctrl"] && Explorateur.MemeVolume(elements[0].Parent, destination));
        AvecBoite(() => Explorateur.Transferer(this, elements, destination, deplacer));
        Actualiser();
    }

    void Renommer(int volet, Dictionary<string, object> m)
    {
        string ici = Courant(volet), nom = (string)m["nom"];
        if (ici == null || !NomSimple(nom)) return;
        var element = new Element { Parent = ici, Nom = nom, EstDossier = (bool)m["dossier"] };
        string refus = Explorateur.Renommer(element, (string)m["nouveau"]);
        if (refus != null) AvecBoite(() => Explorateur.Alerter(this, refus));
        Actualiser();
    }

    void Supprimer(int volet, object liste)
    {
        List<Element> elements = Elements(volet, liste);
        if (elements.Count == 0) return;
        var disparus = new List<string>();
        AvecBoite(() => disparus = Explorateur.Supprimer(this, elements));
        if (disparus.Count > 0) Envoyer(new { type = "supprimes", chemins = disparus });
        Actualiser();
    }

    /* ---------- Archivage ---------- */

    void EnvoyerArchive() { Envoyer(new { type = "archive", chemin = reglages.DossierArchive ?? "" }); }

    // Renvoie false si l'utilisateur annule : le dossier précédent est alors conservé.
    bool ChoisirArchive()
    {
        string choisi = null;
        AvecBoite(() => choisi = ChoixDossier.Demander(this, "Dossier des archives (les dossiers ARCH_… y seront créés)", reglages.DossierArchive));
        if (choisi == null) return false;
        reglages.DossierArchive = choisi;
        reglages.Enregistrer();
        EnvoyerArchive();
        return true;
    }

    // Déplace les dictées dans « ARCH_AAAAMMJJ » (date du jour) du dossier des archives.
    // Celles d'un dossier « Lettre » vont dans le sous-dossier « Lettre » de ce jour.
    void Archiver(int volet, object liste)
    {
        List<Element> elements = Elements(volet, liste).Where(x => !x.EstDossier && File.Exists(x.Chemin)).ToList();
        if (elements.Count == 0) return;
        if (string.IsNullOrEmpty(reglages.DossierArchive) && !ChoisirArchive()) return;

        string archives = Path.GetFullPath(reglages.DossierArchive).TrimEnd('\\') + "\\";
        if (!Directory.Exists(archives))
        {
            AvecBoite(() => Explorateur.Alerter(this, "Le dossier des archives est inaccessible :\n" + reglages.DossierArchive));
            return;
        }
        string source = Path.GetFullPath(elements[0].Parent).TrimEnd('\\') + "\\";
        if (source.StartsWith(archives, StringComparison.OrdinalIgnoreCase)
            && Regex.IsMatch(source.Substring(archives.Length), @"^ARCH_\d{8}\\", RegexOptions.IgnoreCase))
        {
            Informer("Ces dictées sont déjà dans les archives");
            return;
        }

        string jour = "ARCH_" + DateTime.Today.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        if (string.Equals(Path.GetFileName(source.TrimEnd('\\')), "Lettre", StringComparison.OrdinalIgnoreCase)) jour += @"\Lettre";
        string destination = Path.Combine(archives, jour);
        Directory.CreateDirectory(destination);

        var chemins = elements.Select(x => x.Chemin).ToList();
        AvecBoite(() => Explorateur.Transferer(this, elements, destination, true));
        var partis = chemins.Where(c => !File.Exists(c)).ToList();
        if (partis.Count > 0)
        {
            Envoyer(new { type = "supprimes", chemins = partis });
            Informer((partis.Count == 1 ? "1 dictée archivée" : partis.Count + " dictées archivées") + " dans " + jour);
        }
        Actualiser();
    }

    // Les éléments « coupés » apparaissent estompés.
    void EnvoyerCoupes()
    {
        bool couper;
        List<string> chemins = Explorateur.PressePapiers(out couper);
        Envoyer(new { type = "coupes", chemins = couper ? chemins : new List<string>() });
    }

    /* ---------- Mini-fenêtre ---------- */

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
