// Opérations sur les dictées et les dossiers, comme dans l'Explorateur Windows.
// Une dictée « x.ds2 » ou « x.dss » et son fichier « .xml » sont toujours traités ensemble, et rien n'est jamais écrasé.
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// Une ligne de la liste : un dossier, une dictée (un ou deux fichiers) ou un fichier quelconque.
class Element
{
    public string Parent, Nom;
    public bool EstDossier;

    static readonly Regex Dictee = new Regex(@"^(.*\.ds[s2])(\.xml)?$", RegexOptions.IgnoreCase);

    public string Chemin { get { return Path.Combine(Parent, Nom); } }
    bool EstDictee { get { return !EstDossier && Dictee.IsMatch(Nom) && !Nom.EndsWith(".xml", StringComparison.OrdinalIgnoreCase); } }

    // Ce qui se renomme, et ce qui reste attaché (extension).
    public string Radical { get { return EstDossier ? Nom : Path.GetFileNameWithoutExtension(Nom); } }
    string Extension { get { return EstDossier ? "" : Path.GetExtension(Nom); } }

    // Chemins présents sur le disque, associés à leur nom pour un radical donné.
    public List<KeyValuePair<string, string>> Fichiers(string radical)
    {
        var liste = new List<KeyValuePair<string, string>>();
        string nouveau = radical + Extension;
        if (EstDossier) { if (Directory.Exists(Chemin)) liste.Add(new KeyValuePair<string, string>(Chemin, nouveau)); return liste; }
        if (File.Exists(Chemin)) liste.Add(new KeyValuePair<string, string>(Chemin, nouveau));
        if (EstDictee && File.Exists(Chemin + ".xml")) liste.Add(new KeyValuePair<string, string>(Chemin + ".xml", nouveau + ".xml"));
        return liste;
    }

    // Regroupe des chemins venus du presse-papiers (de ce lecteur ou de l'Explorateur).
    public static List<Element> DepuisChemins(IEnumerable<string> chemins)
    {
        var elements = new Dictionary<string, Element>(StringComparer.OrdinalIgnoreCase);
        foreach (string chemin in chemins)
        {
            string complet = Path.GetFullPath(chemin).TrimEnd('\\');
            string parent = Path.GetDirectoryName(complet);
            if (parent == null) continue;
            bool dossier = Directory.Exists(complet);
            string nom = Path.GetFileName(complet);
            Match m = Dictee.Match(nom);
            if (!dossier && m.Success) nom = m.Groups[1].Value;
            elements[Path.Combine(parent, nom)] = new Element { Parent = parent, Nom = nom, EstDossier = dossier };
        }
        return elements.Values.ToList();
    }
}

static class Explorateur
{
    const uint Deplacer = 1, Copier = 2, Effacer = 3;
    const ushort PlusieursDestinations = 0x1, SansConfirmation = 0x10, Corbeille = 0x40, CreerDossiers = 0x200, PrevenirSiDefinitif = 0x4000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public IntPtr pFrom, pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public IntPtr hNameMappings, lpszProgressTitle;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
    static extern int SHFileOperation(ref SHFILEOPSTRUCT operation);

    // L'opération est confiée à Windows : barre de progression, corbeille et messages d'erreur habituels.
    static void Executer(IWin32Window parent, uint operation, IList<string> sources, IList<string> destinations, ushort options)
    {
        var s = new SHFILEOPSTRUCT { hwnd = parent.Handle, wFunc = operation, fFlags = options };
        s.pFrom = Marshal.StringToHGlobalUni(string.Join("\0", sources) + "\0\0");
        if (destinations != null) s.pTo = Marshal.StringToHGlobalUni(string.Join("\0", destinations) + "\0\0");
        try { SHFileOperation(ref s); }
        finally
        {
            Marshal.FreeHGlobal(s.pFrom);
            if (s.pTo != IntPtr.Zero) Marshal.FreeHGlobal(s.pTo);
        }
    }

    static bool Existe(string chemin) { return File.Exists(chemin) || Directory.Exists(chemin); }

    static string AvecBarre(string dossier) { return Path.GetFullPath(dossier).TrimEnd('\\') + "\\"; }

    static bool MemeDossier(string a, string b) { return string.Equals(AvecBarre(a), AvecBarre(b), StringComparison.OrdinalIgnoreCase); }

    public static bool MemeVolume(string a, string b)
    {
        return string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase);
    }

    public static void Transferer(IWin32Window parent, List<Element> elements, string destination, bool deplacer)
    {
        var sources = new List<string>();
        var cibles = new List<string>();
        var reservees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Element e in elements)
        {
            if (e.EstDossier && AvecBarre(destination).StartsWith(AvecBarre(e.Chemin), StringComparison.OrdinalIgnoreCase))
            {
                Alerter(parent, "Impossible de placer le dossier « " + e.Nom + " » dans lui-même.");
                continue;
            }
            bool surPlace = MemeDossier(e.Parent, destination);
            if (surPlace && deplacer) continue;

            string radical = e.Radical;
            Func<string, bool> libre = r => e.Fichiers(r).All(f =>
                !Existe(Path.Combine(destination, f.Value)) && !reservees.Contains(Path.Combine(destination, f.Value)));
            if (!libre(radical))
            {
                if (!surPlace)
                {
                    DialogResult choix = MessageBox.Show(parent,
                        "« " + e.Radical + " » existe déjà dans ce dossier.\n\nOui : garder les deux (le nouveau est numéroté)\nNon : ignorer cet élément",
                        "Nom déjà utilisé", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                    if (choix == DialogResult.Cancel) return;
                    if (choix == DialogResult.No) continue;
                }
                string suffixe = surPlace ? " - Copie" : "";
                radical = e.Radical + suffixe;
                for (int n = 2; surPlace ? !libre(radical) : radical == e.Radical || !libre(radical); n++)
                    radical = e.Radical + suffixe + " (" + n + ")";
            }
            foreach (var f in e.Fichiers(radical))
            {
                string cible = Path.Combine(destination, f.Value);
                sources.Add(f.Key);
                cibles.Add(cible);
                reservees.Add(cible);
            }
        }
        if (sources.Count > 0)
            Executer(parent, deplacer ? Deplacer : Copier, sources, cibles, PlusieursDestinations | Corbeille | CreerDossiers);
    }

    // Renvoie null si le nom est accepté, sinon la raison du refus.
    public static string Renommer(Element e, string radical)
    {
        radical = (radical ?? "").Trim();
        if (radical.Length == 0) return "Le nom ne peut pas être vide.";
        if (radical.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || radical.EndsWith(".")
            || Regex.IsMatch(radical, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\..*)?$", RegexOptions.IgnoreCase))
            return "Ce nom n'est pas autorisé par Windows.\nÉvitez les caractères \\ / : * ? \" < > |";
        if (radical == e.Radical) return null;

        var fichiers = e.Fichiers(radical);
        bool casseSeule = string.Equals(radical, e.Radical, StringComparison.OrdinalIgnoreCase);
        if (!casseSeule && fichiers.Any(f => Existe(Path.Combine(e.Parent, f.Value))))
            return "Un élément porte déjà ce nom.";

        var faits = new List<KeyValuePair<string, string>>();
        try
        {
            foreach (var f in fichiers)
            {
                string cible = Path.Combine(e.Parent, f.Value);
                Bouger(f.Key, cible, e.EstDossier);
                faits.Add(new KeyValuePair<string, string>(cible, f.Key));
            }
        }
        catch (Exception ex)
        {
            // La dictée et son fichier d'informations ne doivent pas se retrouver sous deux noms différents.
            foreach (var f in faits) try { Bouger(f.Key, f.Value, e.EstDossier); } catch (IOException) { }
            return "Renommage impossible : " + ex.Message;
        }
        return null;
    }

    static void Bouger(string de, string vers, bool dossier)
    {
        if (!dossier) { File.Move(de, vers); return; }
        if (string.Equals(de, vers, StringComparison.OrdinalIgnoreCase))
        {
            string provisoire = de + "." + Guid.NewGuid().ToString("N");
            Directory.Move(de, provisoire);
            de = provisoire;
        }
        Directory.Move(de, vers);
    }

    // Les lecteurs réseau et amovibles n'ont pas de corbeille : la suppression y est définitive.
    static bool SansCorbeille(string chemin)
    {
        string racine = Path.GetPathRoot(Path.GetFullPath(chemin));
        if (racine.StartsWith(@"\\")) return true;
        try { return new DriveInfo(racine).DriveType != DriveType.Fixed; }
        catch (ArgumentException) { return true; }
    }

    // Renvoie les chemins qui n'existent plus après l'opération.
    public static List<string> Supprimer(IWin32Window parent, List<Element> elements)
    {
        var chemins = elements.SelectMany(e => e.Fichiers(e.Radical)).Select(f => f.Key).ToList();
        if (chemins.Count == 0) return chemins;

        string noms = string.Join("\n", elements.Take(8).Select(e => "• " + e.Radical + (e.EstDossier ? "  (dossier" + Contenu(e.Chemin) + ")" : "")));
        if (elements.Count > 8) noms += "\n… et " + (elements.Count - 8) + " autre(s)";
        bool definitif = chemins.Any(SansCorbeille);
        string texte = (definitif
            ? "SUPPRESSION DÉFINITIVE : cet emplacement n'a pas de corbeille.\n\n"
            : "Envoyer à la corbeille ?\n\n") + noms + (definitif ? "\n\nSupprimer définitivement ?" : "");
        if (MessageBox.Show(parent, texte, "Supprimer", MessageBoxButtons.YesNo,
                definitif ? MessageBoxIcon.Warning : MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return new List<string>();

        Executer(parent, Effacer, chemins, null, (ushort)(Corbeille | SansConfirmation | PrevenirSiDefinitif));
        return chemins.Where(c => !Existe(c)).ToList();
    }

    // Un dossier peut contenir des fichiers que le lecteur n'affiche pas : on en donne le nombre.
    static string Contenu(string dossier)
    {
        try
        {
            int n = Directory.EnumerateFiles(dossier, "*", SearchOption.AllDirectories).Take(1000).Count();
            return n == 0 ? ", aucun fichier" : ", " + (n == 1000 ? "au moins 1000 fichiers" : n + " fichier(s)");
        }
        catch (Exception e)
        {
            if (!(e is IOException || e is UnauthorizedAccessException)) throw;
            return "";
        }
    }

    // Presse-papiers de Windows : on peut copier ici et coller dans l'Explorateur, et inversement.
    public static void Memoriser(List<Element> elements, bool couper)
    {
        var chemins = new StringCollection();
        foreach (Element e in elements)
            foreach (var f in e.Fichiers(e.Radical)) chemins.Add(f.Key);
        if (chemins.Count == 0) return;
        var donnees = new DataObject();
        donnees.SetFileDropList(chemins);
        donnees.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(couper ? 2 : 5)));
        Clipboard.SetDataObject(donnees, true, 5, 100);
    }

    public static List<string> PressePapiers(out bool couper)
    {
        couper = false;
        try
        {
            if (!Clipboard.ContainsFileDropList()) return new List<string>();
            var effet = Clipboard.GetData("Preferred DropEffect") as MemoryStream;
            couper = effet != null && (effet.ToArray().FirstOrDefault() & 2) != 0;
            return Clipboard.GetFileDropList().Cast<string>().ToList();
        }
        catch (ExternalException) { return new List<string>(); }   // presse-papiers occupé
    }

    public static string NouveauDossier(string dans)
    {
        string nom = "Nouveau dossier";
        for (int n = 2; Existe(Path.Combine(dans, nom)); n++) nom = "Nouveau dossier (" + n + ")";
        Directory.CreateDirectory(Path.Combine(dans, nom));
        return nom;
    }

    public static void Alerter(IWin32Window parent, string texte)
    {
        MessageBox.Show(parent, texte, "Lecteur DS2", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
