// Flèches gauche, bas et droite réservées pour tout Windows : elles pilotent la lecture
// même quand un autre logiciel (un champ de texte, par exemple) est au premier plan.
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class Fleches
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr fenetre, int id, uint modificateurs, uint touche);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr fenetre, int id);

    const uint SansRepetition = 0x4000;
    static readonly Keys[] Touches = { Keys.Left, Keys.Down, Keys.Right };
    static readonly string[] Actions = { "reculer", "basculer", "avancer" };

    IntPtr fenetre;   // zéro : touches libres

    // Réserve ou libère les touches ; renvoie faux si un autre logiciel en détient déjà une.
    public bool Reserver(IntPtr cible, bool voulu)
    {
        if (voulu == (fenetre != IntPtr.Zero)) return true;
        if (!voulu) { Liberer(); return true; }
        fenetre = cible;
        bool complet = true;
        for (int i = 0; i < Touches.Length; i++)
            // Maintenir ← ou → répète le saut ; maintenir ↓ ne bascule qu'une fois.
            complet &= RegisterHotKey(cible, i + 1, Touches[i] == Keys.Down ? SansRepetition : 0, (uint)Touches[i]);
        return complet;
    }

    void Liberer()
    {
        for (int i = 0; i < Touches.Length; i++) UnregisterHotKey(fenetre, i + 1);
        fenetre = IntPtr.Zero;
    }

    // Renvoie l'action demandée par un message Windows, ou null.
    public string Traiter(ref Message m)
    {
        if (m.Msg != 0x0312) return null;
        int i = m.WParam.ToInt32() - 1;
        return i >= 0 && i < Actions.Length ? Actions[i] : null;
    }
}
