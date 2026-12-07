# Lecteur DS2

Petit lecteur Windows pour les dictées `.ds2` et `.dss` (avec leur fichier d'informations `.ds2.xml` ou `.dss.xml`).

**[Télécharger LecteurDS2.exe](https://github.com/Robert229919/LecteurDS2/releases/latest/download/LecteurDS2.exe)**

Un seul fichier, sans installation. Placez-le dans un dossier où vous pouvez écrire (Bureau, Documents…),
sinon la mise à jour automatique ne pourra pas le remplacer.

## Utilisation

- **Choisir un dossier** : ses sous-dossiers et ses dictées s'affichent (double-clic pour entrer ou lire,
  **Retour** pour remonter) ; le dossier choisi est retenu au démarrage suivant.
- **Deux emplacements** : deux dossiers côte à côte.
- **Gestion des fichiers**, comme dans l'Explorateur (clic droit, raccourcis ou glisser-déposer) : renommer (F2),
  couper / copier / coller (Ctrl+X / C / V), supprimer (Suppr), nouveau dossier. La dictée et son `.xml`
  sont toujours traités ensemble et rien n'est écrasé. Le contenu du `.xml` n'est pas modifié.
  Sur un lecteur réseau ou amovible, la suppression est définitive.
- **Archivage** : choisissez le **Dossier d’archives** (modifiable à tout moment), puis clic droit sur une ou plusieurs
  dictées, **Archiver**. Elles sont déplacées avec leur `.xml` dans `ARCH_AAAAMMJJ` (date du jour) ; celles d'un dossier
  `Lettre` vont dans `ARCH_AAAAMMJJ\Lettre`.
- **Vitesse** : 0,5×, 1×, 1,5× ou 2×.
- **Mini-fenêtre** : reste au premier plan ; un bouton ramène au lecteur, l'autre la ferme.

| Touche | Action |
|---|---|
| Flèche bas | Lecture / pause |
| Flèche gauche | Retour de 5 s |
| Flèche droite | Avance de 5 s |
| Espace (lecteur ou mini-fenêtre active) | Lecture / pause |

La case **Flèches du clavier** les rend actives même quand un autre logiciel est au premier plan. Tant qu'elle
est cochée et qu'une dictée est chargée, ces trois touches ne sont plus transmises aux autres logiciels :
décochez-la pour retrouver les flèches (déplacement du curseur dans un texte, par exemple).

### Pédales

Les pédaliers USB agissent même quand un autre logiciel est au premier plan. Les pédaliers Philips
ACC23xx ont un réglage par défaut (gauche : retour, centre : lecture / pause, droite : avance).
Pour un autre modèle, ou si les pédales sont inversées : **Configurer les pédales**.
Si un autre logiciel de dictée est ouvert, il peut réagir aux mêmes pédales.

## Prérequis

Windows 10 ou 11 en 64 bits, avec le composant Microsoft Edge WebView2 (présent d'origine sur Windows 11).

## Confidentialité

Les dictées sont lues et décodées sur le poste. La page du lecteur n'a pas accès au réseau.
La seule connexion de l'application interroge GitHub pour savoir si une nouvelle version existe.

## Publier une mise à jour

1. Modifier le code.
2. Augmenter le numéro dans le fichier `VERSION` (par exemple `1.1.1`).
3. Envoyer sur la branche `main`.

GitHub compile le `.exe` et crée la publication. Au démarrage suivant, le lecteur propose de se mettre à jour.

L'application installe sans autre contrôle que l'empreinte annoncée par GitHub : toute personne pouvant
écrire dans ce dépôt peut distribuer un programme aux postes. Protégez le compte (double authentification).

## Compiler soi-même

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Le résultat est dans `dist\`. Le compilateur C# fourni avec Windows suffit.

## Composants tiers

- Décodage DSS / DS2 : [dss-codec](https://github.com/gaspardpetit/dss-codec-wasm) 0.1.8, licence MIT
  ([vendor/LICENSE](vendor/LICENSE)). Décodeur libre, sans lien avec les fabricants de ces formats.
- [Microsoft Edge WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2)
  ([vendor/WebView2-LICENSE.txt](vendor/WebView2-LICENSE.txt)), téléchargé à la compilation.

Philips et SpeechExec sont des marques de leurs propriétaires.
