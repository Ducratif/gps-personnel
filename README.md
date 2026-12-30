<h1 align="center">🧭 GPS Personnel</h1>

<p align="center"><strong>GPS vocal et pilote automatique pour GTA VI</strong></p>

<p align="center">
  <kbd>GTA VI 1.0.2.1</kbd> · <kbd>Mode Histoire</kbd> · <kbd>Windows</kbd> · <kbd>Vodka + VISE</kbd>
</p>

<p align="center">
  <a href="#installation">Installation</a> ·
  <a href="#menu-f1">Menu F1</a> ·
  <a href="#conduite-automatique">Pilote automatique</a> ·
  <a href="#dépannage">Dépannage</a>
</p>

<p align="center">
  <a href="https://discord.gg/sWcw9Gtd36"><strong>Rejoindre le Discord DucraDev</strong></a>
</p>

---

Place un point sur la carte, prends le volant et ouvre le menu avec **F1**. Le GPS annonce les manœuvres à voix haute, affiche les consignes à l’écran et peut confier le trajet à l’IA du jeu. Tu peux utiliser le guidage et le pilote séparément.

| 🎙️ GPS vocal | 🧭 Notifications | 🚘 Pilote automatique |
| --- | --- | --- |
| Voix Windows, cinq styles et [phrases modifiables](#phrases-personnalisées). | Consignes à l’écran et position réglable dans le menu. | Suivi du trajet GPS, consigne de vitesse et reprise manuelle. |

## Compatibilité

| Élément | Configuration |
| --- | --- |
| Jeu | GTA VI **1.0.2.1**, en mode Histoire |
| Système et lanceur | Windows x64, avec Vodka |
| Chargeur de scripts | VISE avec le module Luau `vise-luau.asi`. Le menu optionnel de VISE est facultatif. |
| Affichage | Mode fenêtré sans bordure conseillé pour le menu et les notifications Windows |
| Voix | Voix de synthèse compatibles installées dans Windows |

La configuration utilisée pour le développement et les essais est **Vodka 0.9.0 avec VISE 1.2.0**. La compatibilité avec d’autres builds du jeu ou lanceurs reste à vérifier.

## Installation

> [!IMPORTANT]
> Installe le GPS dans **le dossier qui contient `vodka.exe`**. Les exemples utilisent `D:\vodka`.

Le guide inclus dans l’archive s’ouvre dans ton navigateur, même hors connexion. [Ouvrir le guide d’installation illustré](Guide-installation.html)

### 1. Installer VISE

1. Ferme GTA VI.
2. Télécharge puis extrais le pack `VISE-Runner-Bundle-…-windows-x64.zip` depuis les [versions officielles de VISE](https://github.com/letilav0/VISE/releases).
3. Lance `Install-VISE.cmd` depuis le dossier extrait. Indique le dossier de `vodka.exe`, par exemple `D:\vodka`.
4. Vérifie que le module `plugins\vise-luau.asi` est présent. Si VISE et Luau fonctionnent déjà, passe directement à l’étape suivante.

### 2. Copier le GPS

Extrais `GPS-Personnel-Vodka.zip` et copie les fichiers ci-dessous à l’intérieur du dossier Vodka. Fusionne le dossier `scripts` avec celui qui existe déjà.

```text
D:\vodka\
├── vodka.exe
├── GPS Personnel.exe
├── phrases-gps.json
├── plugins\
│   └── vise-luau.asi
└── scripts\
    └── GpsPersonnel.luau
```

Le ZIP contient aussi le guide HTML et les sources. Ces fichiers servent à l’installation et à la consultation du code.

### 3. Premier trajet

1. Lance **GPS Personnel.exe**. Son icône apparaît dans la zone de notification, près de l’horloge Windows.
2. Lance GTA VI depuis Vodka et entre en mode Histoire.
3. Monte dans un véhicule et place un **point GPS personnel** sur la carte.
4. Attends que le jeu trace l’itinéraire routier, puis appuie sur **F1** au clavier.

Le compagnon peut rester ouvert entre deux parties.

> [!TIP]
> Si **F1** est déjà réservé, le compagnon essaie **F8**, puis **F12**. Retrouve la touche active dans le menu ou dans l’infobulle de l’icône Windows. Le clic droit sur cette icône donne aussi accès à **Ouvrir le GPS personnel**.

## Menu F1

| Onglet | Réglages |
| --- | --- |
| **GPS vocal** | Activation du guidage, annonces vocales, notification, position, voix, style, test et personnalisation des phrases |
| **Conduite automatique** | Activation du pilote, limiteur, adaptation au trafic et code de la route |
| **Crédits** | Signature animée de Ducratif, bouton pour copier le pseudo Discord et lien YouTube |

### Guidage vocal et notification

- **Activer le GPS personnel** active le guidage vocal et visuel. Les annonces et la notification ont aussi leurs propres interrupteurs.
- Les consignes anticipent les virages selon la vitesse. Le GPS peut annoncer un demi-tour, une sortie, un retour au tracé ou l’arrivée.
- La durée affichée estime le temps jusqu’à la prochaine manœuvre connue ou jusqu’à l’arrivée sur la dernière portion. Quand les données sont insuffisantes, une consigne simple prend le relais.
- Les curseurs **Horizontale** et **Verticale** déplacent la notification. L’aperçu permet de choisir l’emplacement directement dans le menu.
- Pour masquer la consigne native au-dessus de la mini-carte, ouvre **Paramètres → Interface → Navigation** dans GTA VI, puis désactive **Indicateurs de virage GPS**. Garde **Itinéraire GPS** activé pour conserver le tracé. Le bouton **Guidage d’origine** rappelle ce chemin.

### Voix et styles

Le menu **Voix Windows** liste les voix compatibles qu’expose la synthèse vocale de Windows. Le GPS privilégie une voix française si elle est disponible. Les styles **Standard**, **Posée**, **Dynamique**, **Grave** et **Aiguë** agissent sur le débit et la hauteur.

Utilise **Tester la voix** pour écouter le résultat. Tu peux ajouter une voix compatible dans les paramètres vocaux de Windows, puis relancer le compagnon pour rafraîchir la liste. La synthèse fonctionne localement et lit la langue du texte que tu as saisi.

## Conduite automatique

1. Prends le volant d’une **voiture ou d’une moto** et place un repère GPS.
2. Une fois l’itinéraire prêt, ouvre **F1 → Conduite automatique** et clique sur **Activer le pilote**.
3. Le bandeau **Pilote auto actif** s’affiche en haut au centre. Il indique la consigne du moment et fait défiler **Developped By Ducratif**.
4. Clique sur **Désactiver le pilote** ou reprends les commandes en freinant, accélérant ou braquant.

| Option | Effet |
| --- | --- |
| **Limiteur de vitesse** | Règle la consigne maximale du pilote de **20 à 160 km/h**, par pas de 5 km/h. La valeur initiale est **65 km/h**. |
| **Adapter la vitesse au trafic** | Demande à l’IA de ralentir derrière les véhicules qui gênent la progression. |
| **Respecter le code de la route** | Utilise le style prudent de l’IA et tient compte de la limitation de l’axe quand le jeu la fournit. L’IA gère le passage aux feux et aux intersections. |

Le pilote se désactive à l’arrivée, si le repère est supprimé ou déplacé, ou si tu quittes le volant. S’il reste bloqué, il peut demander à l’IA de rejoindre le même repère par un autre trajet. Si la progression reste impossible, il rend la main.

> [!NOTE]
> Le pilote reste disponible lorsque le GPS vocal est désactivé. Le bandeau indique la **consigne de vitesse**, qui peut être réduite par la circulation et les réglages du pilote.

## Phrases personnalisées

Dans **F1 → GPS vocal**, clique sur **Modifier les phrases**, ou ouvre `D:\vodka\phrases-gps.json` dans le Bloc-notes. Modifie le texte à droite des clés, puis enregistre le fichier en UTF-8. Le compagnon recharge le fichier automatiquement.

| Clés | Quand elles servent |
| --- | --- |
| `gauche`, `droite`, `demiTour` | Annonce à l’approche d’une manœuvre |
| `gaucheMaintenant`, `droiteMaintenant`, `demiTourMaintenant` | Rappel juste avant la manœuvre |
| `sortieGauche`, `sortieDroite` | Annonce à l’approche d’une sortie détectée |
| `sortieGaucheMaintenant`, `sortieDroiteMaintenant` | Rappel juste avant la sortie |
| `continuer`, `continuerSansDuree` | Indication de poursuite, avec une durée estimée quand elle est disponible |
| `rejoindre`, `recalcul`, `arrivee` | Retour au tracé, recalcul et arrivée |
| `routeInconnue` | Texte affiché quand le nom de la route est indisponible |
| `test` | Phrase du bouton **Tester la voix** |

| Variable | Remplacement |
| --- | --- |
| `{distance}` | Distance en mètres. L’annonce contient déjà le mot « mètres » dans les phrases fournies. |
| `{temps}` | Durée formatée en secondes ou en minutes |
| `{route}` | Route actuelle, lorsque le jeu fournit son nom |
| `{routeSuivante}` | Route après la manœuvre, lorsque son nom est disponible |

**Exemple prêt à copier.** Les clés absentes utilisent le texte par défaut.

```json
{
  "droite": "Dans {distance} mètres, prends à droite chef.",
  "continuer": "Reste sur {route} pendant environ {temps}.",
  "arrivee": "Destination atteinte. Bien joué !"
}
```

Pour rendre une annonce silencieuse, utilise une chaîne vide comme `"recalcul": ""`. Garde les guillemets autour des clés et des textes, et sépare chaque ligne par une virgule sauf la dernière.

## Mise à jour et désinstallation

### Mettre à jour

1. Arrête le pilote s’il tourne, quitte le compagnon via son icône Windows et ferme GTA VI.
2. Remplace `GPS Personnel.exe` et `scripts\GpsPersonnel.luau` par les fichiers de la même version du ZIP.
3. Garde une copie de ton `phrases-gps.json` si tu l’as modifié. Tu peux reprendre les nouvelles clés du fichier fourni en conservant tes textes. Tes options sont dans `gps-personnel-reglages.json`.
4. Relance le compagnon et GTA VI.

### Désinstaller

Quitte le compagnon, puis ferme GTA VI. Retire `GPS Personnel.exe` et `scripts\GpsPersonnel.luau`. Tu peux aussi retirer `scripts\GpsPersonnelCommande.luau`, `scripts\.data\GpsPersonnel.json`, `gps-personnel-reglages.json`, `gps-personnel.log` et `phrases-gps.json` si tu souhaites effacer les réglages et journaux du GPS. VISE reste utilisable par tes autres mods.

## Dépannage

| Symptôme | Vérification |
| --- | --- |
| Le menu ne s’ouvre pas | Vérifie que le compagnon tourne et que GTA est au premier plan. Consulte le raccourci sur l’icône Windows, ou ouvre le menu depuis cette icône. |
| Le menu s’ouvre sans guidage | Vérifie le chargement de `GpsPersonnel.luau` dans `D:\vodka\vise.log`. En jeu, place une destination, monte dans un véhicule et attends que la route soit visible. |
| Le bouton du pilote est grisé | Assieds-toi à la place du conducteur d’une voiture ou d’une moto, puis attends le tracé du point GPS personnel. |
| VISE n’a pas confirmé la commande | Vérifie que les deux composants viennent du même ZIP et que le compagnon peut écrire dans `D:\vodka\scripts`. |
| Aucune voix ou annonce inaudible | Vérifie les interrupteurs du GPS et teste une voix Windows dans le menu. Après l’installation d’une voix, relance le compagnon. |
| La notification est derrière le jeu | Essaie le mode fenêtré sans bordure et remets GTA au premier plan. |
| Les phrases personnalisées semblent ignorées | Vérifie le chemin, l’extension `.json` et la syntaxe du fichier. Corrige les guillemets et les virgules, puis enregistre en UTF-8. |
| Le GPS affiche rarement un nom de rue ou confond une sortie et un virage | Le guidage utilise les données du tracé et du type de route disponibles dans cette version du jeu. Certains noms et certaines manœuvres peuvent être approximatifs. |

Pour obtenir de l’aide, indique le build du jeu, la version de VISE, le réglage utilisé et les étapes pour reproduire le souci. Si tu ajoutes un extrait de `vise.log` ou de `gps-personnel.log`, masque tes informations privées. [Demander de l’aide sur Discord](https://discord.gg/sWcw9Gtd36)

## Sources et compilation

| Fichier du dépôt | Rôle |
| --- | --- |
| [`scripts/GpsPersonnel.luau`](scripts/GpsPersonnel.luau) | Lit le tracé GPS via VISE, déduit les manœuvres et pilote l’IA du véhicule à la demande. |
| [`source/GpsPersonnel.cs`](source/GpsPersonnel.cs) | Compagnon Windows Forms, annonces WinRT, menu F1 et notifications. |
| [`phrases-gps.json`](phrases-gps.json) | Modèles de phrases modifiables. |
| [`Guide-installation.html`](Guide-installation.html) | Guide d’installation autonome. |
| `GPS Personnel.exe` | Compagnon prêt à lancer. |

Les deux composants communiquent localement. VISE publie l’état du trajet et du pilote dans `scripts\.data\GpsPersonnel.json`. Le compagnon écrit les demandes du pilote dans `scripts\GpsPersonnelCommande.luau`, un fichier créé à la demande. Les commandes ciblent la session en cours. Les réglages restent dans le JSON du compagnon et la boucle de synthèse vocale s’exécute sur le PC.

### Recompiler le compagnon sous Windows

Depuis la racine du dépôt, lance ce bloc PowerShell avec le compilateur .NET Framework v4 et le SDK Windows 10 **10.0.26100.0** installés. Si tu utilises un autre SDK compatible, adapte le chemin du fichier `Windows.winmd`.

<details>
<summary>Afficher les commandes PowerShell</summary>

```powershell
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$sdk = "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\10.0.26100.0\Windows.winmd"
$gac = "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL"
$references = @(
    '/r:System.Windows.Forms.dll',
    '/r:System.Drawing.dll',
    '/r:System.Web.Extensions.dll',
    '/r:Accessibility.dll',
    "/r:$sdk"
)

foreach ($name in @('System.Runtime.WindowsRuntime', 'System.Runtime', 'System.Runtime.InteropServices.WindowsRuntime')) {
    $assembly = Get-ChildItem (Join-Path $gac $name) -Recurse -Filter "$name.dll" | Select-Object -First 1
    if (-not $assembly) { throw "Assembly introuvable : $name" }
    $references += "/r:$($assembly.FullName)"
}

& $compiler /nologo /target:winexe /platform:anycpu /optimize+ '/out:GPS Personnel.exe' @references '.\source\GpsPersonnel.cs'
if ($LASTEXITCODE -ne 0) { throw "Compilation échouée : $LASTEXITCODE" }

$test = Start-Process -FilePath '.\GPS Personnel.exe' -ArgumentList '--self-test' -Wait -PassThru -WindowStyle Hidden
if ($test.ExitCode -ne 0) { throw "Test intégré échoué : $($test.ExitCode)" }
```

</details>

L’autotest couvre notamment le déclenchement des annonces, les consignes de sortie et le format des commandes du pilote. Pour un essai d’intégration, vérifie en jeu que F1 ouvre le menu, que le GPS reçoit un trajet, que le pilote s’active au volant et qu’il s’arrête à destination.

## Crédits et références

**GPS Personnel** est un projet communautaire développé en 2027 par **Ducratif** pour le mode Histoire. [YouTube @DucraDev](https://www.youtube.com/@DucraDev)

Discord **`ducratifoff`** · [Serveur DucraDev](https://discord.gg/sWcw9Gtd36)

- [VISE · documentation et versions](https://github.com/letilav0/VISE)
- [x3GPS · notes techniques sur les itinéraires](https://github.com/Alexr03/x3GPS/blob/main/docs/gps-notes.md)
- [Kerosene · documentation technique de la conduite automatique](https://kerosene.gg/research/vehicles/auto-drive/)

