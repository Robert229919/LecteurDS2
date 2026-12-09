// Pédales de transcription USB (Philips SpeechExec ACC23xx et autres), lues par « Raw Input » :
// elles agissent même quand un autre logiciel est au premier plan.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// Une pédale apprise : quel bit de quel octet du rapport USB déclenche quelle action.
public class Pedale
{
    public string Appareil { get; set; }   // « VID_0911&PID_1844 »
    public int Octet { get; set; }
    public int Masque { get; set; }
    public string Action { get; set; }     // reculer, basculer, avancer
}

class Pedalier
{
    public event Action<string> Action;
    public event Action<string> Message;

    // Fabricants de pédales de dictée : Philips, Olympus, VEC / Infinity.
    static readonly string[] Fabricants = { "VID_0911", "VID_07B4", "VID_05F3" };
    // Réglage d'origine des pédaliers Philips : gauche = 0x04, centre = 0x02, droite = 0x01.
    static readonly string[] PhilipsConnus = { "VID_0911&PID_1844", "VID_0911&PID_091A" };

    readonly Reglages reglages;
    readonly Dictionary<IntPtr, string> appareils = new Dictionary<IntPtr, string>();
    readonly Dictionary<IntPtr, byte[]> precedents = new Dictionary<IntPtr, byte[]>();
    Action<string, int, int> apprentissage;
    IntPtr fenetre;

    [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICELIST { public IntPtr hDevice; public uint dwType; }
    [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint GetRawInputDeviceList([In, Out] RAWINPUTDEVICELIST[] liste, ref uint nombre, uint taille);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetRawInputDeviceInfoW")] static extern uint GetDeviceName(IntPtr h, uint commande, StringBuilder donnees, ref uint taille);
    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")] static extern uint GetDeviceData(IntPtr h, uint commande, byte[] donnees, ref uint taille);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] appareils, uint nombre, uint taille);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint commande, byte[] donnees, ref uint taille, uint tailleEntete);

    public Pedalier(Reglages reglages) { this.reglages = reglages; }

    static string Identifiant(IntPtr appareil)
    {
        uint taille = 0;
        GetDeviceName(appareil, 0x20000007, null, ref taille);
        if (taille == 0) return null;
        var nom = new StringBuilder((int)taille + 1);
        GetDeviceName(appareil, 0x20000007, nom, ref taille);
        Match m = Regex.Match(nom.ToString().ToUpperInvariant(), "VID_[0-9A-F]{4}&PID_[0-9A-F]{4}");
        return m.Success && Array.IndexOf(Fabricants, m.Value.Substring(0, 8)) >= 0 ? m.Value : null;
    }

    // Demande à Windows les rapports des appareils des fabricants ci-dessus ; renvoie leur nombre.
    public int Ecouter(IntPtr cible)
    {
        fenetre = cible;
        uint nombre = 0, tailleElement = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICELIST));
        GetRawInputDeviceList(null, ref nombre, tailleElement);
        var liste = new RAWINPUTDEVICELIST[nombre];
        if (nombre == 0 || GetRawInputDeviceList(liste, ref nombre, tailleElement) == uint.MaxValue) return 0;

        var usages = new Dictionary<uint, RAWINPUTDEVICE>();
        int trouves = 0;
        foreach (var d in liste)
        {
            if (d.dwType != 2 || Identifiant(d.hDevice) == null) continue;   // 2 = périphérique HID
            byte[] info = new byte[32];
            uint taille = 32;
            BitConverter.GetBytes(32).CopyTo(info, 0);
            if (GetDeviceData(d.hDevice, 0x2000000b, info, ref taille) == uint.MaxValue) continue;
            ushort page = BitConverter.ToUInt16(info, 20), usage = BitConverter.ToUInt16(info, 22);
            trouves++;
            usages[(uint)(page << 16 | usage)] = new RAWINPUTDEVICE
                { usUsagePage = page, usUsage = usage, dwFlags = 0x100 | 0x2000, hwndTarget = cible };   // en arrière-plan + branchements
        }
        if (usages.Count > 0)
        {
            var demande = new RAWINPUTDEVICE[usages.Count];
            usages.Values.CopyTo(demande, 0);
            RegisterRawInputDevices(demande, (uint)demande.Length, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        }
        return trouves;
    }

    public void Traiter(ref Message m)
    {
        if (m.Msg == 0x0219 && fenetre != IntPtr.Zero) { appareils.Clear(); Ecouter(fenetre); return; }   // matériel branché
        if (m.Msg != 0x00FF) return;

        uint entete = (uint)(8 + 2 * IntPtr.Size), taille = 0;
        GetRawInputData(m.LParam, 0x10000003, null, ref taille, entete);
        if (taille < entete + 8) return;
        var tampon = new byte[taille];
        if (GetRawInputData(m.LParam, 0x10000003, tampon, ref taille, entete) == uint.MaxValue) return;
        if (BitConverter.ToUInt32(tampon, 0) != 2) return;
        IntPtr appareil = IntPtr.Size == 8 ? (IntPtr)BitConverter.ToInt64(tampon, 8) : (IntPtr)BitConverter.ToInt32(tampon, 8);

        string id;
        if (!appareils.TryGetValue(appareil, out id)) appareils[appareil] = id = Identifiant(appareil);
        if (id == null) return;

        int longueur = BitConverter.ToInt32(tampon, (int)entete), nombre = BitConverter.ToInt32(tampon, (int)entete + 4);
        for (int i = 0; i < nombre; i++)
        {
            int debut = (int)entete + 8 + i * longueur;
            if (longueur <= 0 || debut + longueur > tampon.Length) break;
            var rapport = new byte[longueur];
            Array.Copy(tampon, debut, rapport, 0, longueur);
            byte[] avant;
            if (!precedents.TryGetValue(appareil, out avant) || avant.Length != longueur) avant = new byte[longueur];
            precedents[appareil] = rapport;
            Analyser(id, avant, rapport);
        }
    }

    // L'octet 0 est le numéro de rapport ; un bit qui passe à 1 signifie « pédale enfoncée ».
    void Analyser(string id, byte[] avant, byte[] apres)
    {
        if (apprentissage != null)
        {
            for (int o = 1; o < apres.Length; o++)
            {
                int nouveaux = apres[o] & ~avant[o];
                if (nouveaux != 0) { apprentissage(id, o, nouveaux); return; }
            }
            return;
        }
        foreach (Pedale p in Affectations(id))
            if (p.Octet < apres.Length && (apres[p.Octet] & p.Masque) == p.Masque && (avant[p.Octet] & p.Masque) != p.Masque && Action != null)
                Action(p.Action);
    }

    IEnumerable<Pedale> Affectations(string id)
    {
        if (reglages.Pedales != null)
        {
            var apprises = reglages.Pedales.FindAll(p => p.Appareil == id);
            if (apprises.Count > 0) return apprises;
        }
        if (Array.IndexOf(PhilipsConnus, id) < 0) return new Pedale[0];
        return new[] {
            new Pedale { Octet = 1, Masque = 0x04, Action = "reculer" },
            new Pedale { Octet = 1, Masque = 0x02, Action = "basculer" },
            new Pedale { Octet = 1, Masque = 0x01, Action = "avancer" } };
    }

    // Apprentissage : l'utilisateur appuie tour à tour sur les trois pédales.
    public void Configurer(Form parent)
    {
        if (Ecouter(parent.Handle) == 0)
        {
            MessageBox.Show(parent, "Aucun pédalier détecté.\n\nBranchez la pédale en USB (Philips, Olympus ou Infinity) puis réessayez.",
                "Pédales", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string[] actions = { "reculer", "basculer", "avancer" };
        string[] textes = { "RETOUR (−5 s)", "LECTURE / PAUSE", "AVANCE (+5 s)" };
        var apprises = new List<Pedale>();

        using (var boite = new Form())
        {
            boite.Text = "Pédales";
            boite.Font = SystemFonts.MessageBoxFont;
            boite.AutoScaleMode = AutoScaleMode.Font;
            boite.FormBorderStyle = FormBorderStyle.FixedDialog;
            boite.MaximizeBox = boite.MinimizeBox = false;
            boite.StartPosition = FormStartPosition.CenterParent;
            float echelle;
            using (Graphics g = parent.CreateGraphics()) echelle = g.DpiX / 96f;
            boite.ClientSize = new Size((int)(360 * echelle), (int)(120 * echelle));
            var texte = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
            var annuler = new Button { Text = "Annuler", Dock = DockStyle.Bottom, Height = (int)(34 * echelle), DialogResult = DialogResult.Cancel };
            boite.Controls.Add(texte);
            boite.Controls.Add(annuler);
            boite.CancelButton = annuler;
            Action demander = () => texte.Text = "Appuyez sur la pédale\n" + textes[apprises.Count];
            demander();

            apprentissage = (id, octet, masque) =>
            {
                if (apprises.Exists(p => p.Appareil == id && p.Octet == octet && p.Masque == masque)) return;
                apprises.Add(new Pedale { Appareil = id, Octet = octet, Masque = masque, Action = actions[apprises.Count] });
                if (apprises.Count == actions.Length) { apprentissage = null; boite.DialogResult = DialogResult.OK; }
                else demander();
            };
            try
            {
                if (boite.ShowDialog(parent) != DialogResult.OK) return;
            }
            finally { apprentissage = null; }
        }
        // Les pédales apprises remplacent celles du même appareil, pas celles des autres appareils.
        var ids = new HashSet<string>(apprises.ConvertAll(p => p.Appareil));
        var gardees = reglages.Pedales == null ? new List<Pedale>() : reglages.Pedales.FindAll(p => !ids.Contains(p.Appareil));
        gardees.AddRange(apprises);
        reglages.Pedales = gardees;
        string echec = reglages.Enregistrer();
        if (echec != null)
            MessageBox.Show(parent, "Les pédales fonctionnent pour cette session, mais la configuration n'a pas pu être enregistrée :\n\n" + echec,
                "Pédales", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        else if (Message != null) Message("Pédales configurées et enregistrées");
    }
}
