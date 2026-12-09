// Démarrage : un seul .exe, qui dépose ses composants dans le profil de l'utilisateur puis ouvre la fenêtre.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Programme
{
    public static readonly string Donnees = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LecteurDS2");
    public static readonly Version Version = Assembly.GetExecutingAssembly().GetName().Version;
    public static string Composants { get { return Path.Combine(Donnees, "composants", Version.ToString(3)); } }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] arguments)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool apresMiseAJour = arguments.Length > 0 && arguments[0] == "--apres-maj";

        using (Mutex unique = new Mutex(false, "LecteurDS2-instance"))
        {
            // Après une mise à jour, on attend que l'ancienne version se ferme.
            bool libre;
            try { libre = unique.WaitOne(apresMiseAJour ? 15000 : 0); }
            catch (AbandonedMutexException) { libre = true; }
            if (!libre)
            {
                MessageBox.Show("Le lecteur DS2 est déjà ouvert.", "Lecteur DS2");
                return;
            }
            try
            {
                Extraire();
                AppDomain.CurrentDomain.AssemblyResolve += Resoudre;
                Lancer();
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "Lecteur DS2", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { unique.ReleaseMutex(); }
        }
    }

    // Séparé de Main pour que les composants WebView2 ne soient chargés qu'après leur extraction.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Lancer() { Application.Run(new Fenetre()); }

    static void Extraire()
    {
        Directory.CreateDirectory(Composants);
        Directory.CreateDirectory(Path.Combine(Donnees, "page"));
        foreach (string nom in new[] { "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll" })
            Deposer(nom, Path.Combine(Composants, nom));
        Deposer("lecteur.html", Path.Combine(Donnees, "page", "lecteur.html"));
    }

    static void Deposer(string ressource, string chemin)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ressource))
        using (MemoryStream m = new MemoryStream())
        {
            s.CopyTo(m);
            File.WriteAllBytes(chemin, m.ToArray());
        }
    }

    static Assembly Resoudre(object source, ResolveEventArgs e)
    {
        string chemin = Path.Combine(Composants, new AssemblyName(e.Name).Name + ".dll");
        return File.Exists(chemin) ? Assembly.LoadFrom(chemin) : null;
    }
}

// Réglages conservés d'un démarrage à l'autre.
public class Reglages
{
    public string Dossier { get; set; }
    public string Dossier2 { get; set; }     // second emplacement
    public bool DeuxVolets { get; set; }
    public string DossierArchive { get; set; }
    public int MiniX { get; set; }
    public int MiniY { get; set; }
    public bool MiniPlacee { get; set; }
    public List<Pedale> Pedales { get; set; }
    public bool FlechesDesactivees { get; set; }

    // Dossier « itinérant » : conservé d'une session à l'autre même quand le dossier local du profil est effacé
    // (serveurs de bureaux distants). Les réglages des versions précédentes se trouvaient dans le dossier local.
    static string Chemin
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LecteurDS2", "reglages.json"); }
    }
    static string Ancien { get { return Path.Combine(Programme.Donnees, "reglages.json"); } }

    public static Reglages Charger()
    {
        foreach (string fichier in new[] { Chemin, Ancien })
        {
            try
            {
                if (!File.Exists(fichier)) continue;
                Reglages r = new JavaScriptSerializer().Deserialize<Reglages>(File.ReadAllText(fichier));
                if (r != null) return r;
            }
            catch (Exception)
            {
                // Fichier abîmé : on le garde de côté plutôt que de l'écraser au prochain enregistrement.
                try { File.Copy(fichier, fichier + ".abime", true); } catch (Exception) { }
            }
        }
        return new Reglages();   // premier démarrage
    }

    // Renvoie null si tout est enregistré, sinon la raison de l'échec.
    public string Enregistrer()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Chemin));
            string provisoire = Chemin + ".tmp";
            File.WriteAllText(provisoire, new JavaScriptSerializer().Serialize(this));
            if (File.Exists(Chemin)) File.Replace(provisoire, Chemin, null); else File.Move(provisoire, Chemin);
            return null;
        }
        catch (IOException e) { return e.Message; }
        catch (UnauthorizedAccessException e) { return e.Message; }
    }
}
