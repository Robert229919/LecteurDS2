// Choix d'un dossier dans la grande fenêtre de l'Explorateur (barre d'adresse, accès rapide, lecteurs réseau),
// à la place de la petite arborescence « Rechercher un dossier » de Windows Forms.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class ChoixDossier
{
    const uint GarderRepertoire = 0x8, ChoisirDesDossiers = 0x20, FichiersReels = 0x40;
    const int Annule = unchecked((int)0x800704C7);

    // Renvoie le dossier choisi, ou null si l'utilisateur annule.
    public static string Demander(IWin32Window parent, string titre, string depart)
    {
        var boite = (IFileDialog)new FileOpenDialog();
        try
        {
            uint options;
            boite.GetOptions(out options);
            boite.SetOptions(options | ChoisirDesDossiers | FichiersReels | GarderRepertoire);
            boite.SetTitle(titre);
            boite.SetOkButtonLabel("Choisir ce dossier");
            if (!string.IsNullOrEmpty(depart) && Directory.Exists(depart))
            {
                IShellItem dossier;
                Guid iid = typeof(IShellItem).GUID;
                if (SHCreateItemFromParsingName(depart, IntPtr.Zero, ref iid, out dossier) == 0) boite.SetFolder(dossier);
            }

            int resultat = boite.Show(parent.Handle);
            if (resultat == Annule) return null;
            Marshal.ThrowExceptionForHR(resultat);

            IShellItem choisi;
            boite.GetResult(out choisi);
            string chemin;
            choisi.GetDisplayName(0x80058000, out chemin);   // chemin complet sur le disque
            return chemin;
        }
        finally { Marshal.ReleaseComObject(boite); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(string chemin, IntPtr contexte, ref Guid iid, out IShellItem element);

    [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
    class FileOpenDialog { }

    // Interfaces de Windows : l'ordre des méthodes est imposé.
    [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr parent);
        void SetFileTypes(uint nombre, IntPtr types);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr evenements, out uint jeton);
        void Unadvise(uint jeton);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem dossier);
        void SetFolder(IShellItem dossier);
        void GetFolder(out IShellItem dossier);
        void GetCurrentSelection(out IShellItem element);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string nom);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string nom);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string titre);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string texte);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string texte);
        void GetResult(out IShellItem element);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr contexte, ref Guid gestionnaire, ref Guid iid, out IntPtr resultat);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint forme, [MarshalAs(UnmanagedType.LPWStr)] out string nom);
    }
}
