// Mise à jour : compare la version installée à la dernière « release » GitHub et propose de remplacer le .exe.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class MiseAJour
{
    const string Depot = "Robert229919/LecteurDS2";
    const string Fichier = "LecteurDS2.exe";
    static bool enCours;

    class Publication { public Version Version; public string Adresse, Empreinte; }

    static WebClient Client()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var c = new WebClient();
        c.Headers[HttpRequestHeader.UserAgent] = "LecteurDS2";
        c.Proxy = WebRequest.GetSystemWebProxy();
        c.Proxy.Credentials = CredentialCache.DefaultCredentials;
        return c;
    }

    static Publication Derniere()
    {
        using (WebClient c = Client())
        {
            c.Encoding = System.Text.Encoding.UTF8;
            var r = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                c.DownloadString("https://api.github.com/repos/" + Depot + "/releases/latest"));
            var p = new Publication { Version = new Version(((string)r["tag_name"]).TrimStart('v')) };
            foreach (Dictionary<string, object> a in (IEnumerable)r["assets"])
                if ((string)a["name"] == Fichier)
                {
                    p.Adresse = (string)a["browser_download_url"];
                    object empreinte;
                    if (a.TryGetValue("digest", out empreinte)) p.Empreinte = empreinte as string;
                }
            return p;
        }
    }

    public static async void Verifier(Form parent, bool demandee, Action<string> informer)
    {
        Nettoyer();
        if (enCours) return;
        enCours = true;
        try
        {
            if (demandee) informer("Recherche d'une mise à jour…");
            Publication p = await Task.Run(() => Derniere());
            if (p.Version <= new Version(Programme.Version.ToString(3)))
            {
                if (demandee) informer("Le lecteur est à jour (version " + Programme.Version.ToString(3) + ")");
                return;
            }
            if (MessageBox.Show(parent, "La version " + p.Version + " est disponible (version installée : " + Programme.Version.ToString(3)
                    + ").\n\nMettre à jour maintenant ? Le lecteur redémarrera.", "Mise à jour",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            informer("Téléchargement de la version " + p.Version + "…");
            await Task.Run(() => Installer(p));
            Process.Start(Application.ExecutablePath, "--apres-maj");
            parent.Close();
        }
        catch (Exception e)
        {
            // Au démarrage, une absence de réseau reste silencieuse.
            WebException web = e as WebException;
            HttpWebResponse reponse = web == null ? null : web.Response as HttpWebResponse;
            if (!demandee && web != null) return;
            informer(reponse != null && reponse.StatusCode == HttpStatusCode.NotFound
                ? "Aucune version publiée pour l'instant" : "Mise à jour impossible : " + e.Message);
        }
        finally { enCours = false; }
    }

    static void Installer(Publication p)
    {
        // Seul un fichier de ce dépôt, dont l'empreinte annoncée par GitHub concorde, est installé.
        if (p.Adresse == null || !p.Adresse.StartsWith("https://github.com/" + Depot + "/releases/download/", StringComparison.Ordinal))
            throw new InvalidDataException("la publication ne contient pas " + Fichier + ".");
        if (p.Empreinte == null || !p.Empreinte.StartsWith("sha256:", StringComparison.Ordinal))
            throw new InvalidDataException("la publication n'a pas d'empreinte de contrôle.");

        string actuel = Application.ExecutablePath, nouveau = actuel + ".new", ancien = actuel + ".old";
        using (WebClient c = Client()) c.DownloadFile(p.Adresse, nouveau);
        using (var sha = SHA256.Create())
        using (var flux = File.OpenRead(nouveau))
        {
            string calculee = BitConverter.ToString(sha.ComputeHash(flux)).Replace("-", "");
            if (!calculee.Equals(p.Empreinte.Substring(7), StringComparison.OrdinalIgnoreCase))
            {
                flux.Close();
                File.Delete(nouveau);
                throw new InvalidDataException("le fichier téléchargé est incorrect.");
            }
        }
        // Windows permet de renommer un programme en cours d'exécution, pas de l'écraser.
        File.Delete(ancien);
        File.Move(actuel, ancien);
        try { File.Move(nouveau, actuel); }
        catch (Exception) { File.Move(ancien, actuel); throw; }
    }

    static void Nettoyer()
    {
        try { File.Delete(Application.ExecutablePath + ".old"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
