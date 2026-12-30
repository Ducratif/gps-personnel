# GPS personnel pour GTA VI

© by Ducratif

Ouvre [Guide-installation.html](Guide-installation.html) dans ton navigateur pour suivre les étapes d’installation de VISE et du GPS.

Guidage vocal, notification déplaçable et conduite automatique en mode Histoire de GTA VI 1.0.2.1 sous Vodka et VISE, sur Windows.

## Installation

1. Installe VISE dans le dossier qui contient `vodka.exe`. [Télécharger VISE](https://github.com/letilav0/VISE/releases/latest) · [Guide VISE](https://github.com/letilav0/VISE/blob/main/docs/getting-started.md)
2. Décompresse ce ZIP dans ce même dossier. `GPS Personnel.exe` et `phrases-gps.json` doivent être à côté de `vodka.exe`. Le script va dans `scripts\GpsPersonnel.luau`.
3. Lance `GPS Personnel.exe` et ouvre GTA VI depuis Vodka. Le compagnon peut rester ouvert entre deux parties. Son icône apparaît dans la zone de notification de Windows.
4. En mode Histoire, active une **destination** sur la carte et monte dans un véhicule. Le jeu doit avoir calculé un itinéraire routier.

## Menu et notification

- **F1** ouvre ou ferme le menu quand GTA VI est au premier plan. Si Windows refuse de réserver cette touche, le compagnon essaie **F8**, puis **F12**. Le raccourci utilisé s’affiche sur l’icône dans la zone de notification. Une manette ne déclenche pas l’ouverture.
- Dans **GPS vocal**, **Activer le GPS personnel** coupe ou réactive le guidage vocal et visuel. Les cases **Annonces vocales** et **Notification à l’écran** se règlent séparément.
- **Voix Windows** liste les voix installées compatibles avec le GPS. Choisis ensuite un **Style de voix** pour modifier le débit ou la hauteur, puis clique sur **Tester la voix**. Le GPS mémorise les deux choix. Après l’installation d’une voix dans Windows, relance seulement le compagnon GPS pour actualiser la liste.
- Déplace la notification avec les curseurs horizontal et vertical. Un aperçu suit les curseurs. Les réglages sont enregistrés pour la prochaine session.
- Les annonces s’adaptent à la vitesse. Le temps affiché correspond à la portion avant la prochaine manœuvre connue ou jusqu’à l’arrivée sur la dernière portion. Le GPS invite à rejoindre le tracé lorsqu’il est trop éloigné.
- Les sorties sont estimées à partir du tracé et du type de route. Selon les données disponibles, une bretelle peut être annoncée comme un virage.
- Pour masquer le bandeau d’origine au-dessus de la mini-carte, utilise **Paramètres → Interface → Navigation → Indicateurs de virage GPS → Désactivé** dans GTA VI. Le bouton **Guidage d’origine** rappelle le chemin. Garde **Itinéraire GPS** activé pour conserver le tracé du jeu. [Options de navigation de GTA VI](https://nerdschalk.com/gta-6-navigation-experience-settings/)
- Si la notification passe derrière le jeu, utilise le mode fenêtré sans bordure. Le menu et la notification sont des fenêtres Windows superposées au jeu.

## Conduite automatique

1. Au volant d’une voiture ou d’une moto, place un point sur la carte et attends que le jeu trace la route.
2. Ouvre **F1 → Conduite automatique** et clique sur **Activer le pilote**. Le bandeau **Pilote auto actif** reste affiché en haut au centre avec la consigne de vitesse et la signature défilante.
3. Règle le limiteur entre **20 et 160 km/h**. **Adapter la vitesse au trafic** demande à l’IA de ralentir derrière les véhicules. **Respecter le code de la route** applique les limitations de l’axe quand elles sont disponibles et utilise le style de conduite prudent du jeu. Le comportement aux feux dépend de l’IA.
4. Pour reprendre la main, freine, accélère, braque ou clique sur **Désactiver le pilote**. Le pilote s’arrête à l’arrivée ou si le repère est supprimé ou déplacé.

Le pilote et le GPS vocal se règlent dans leurs onglets respectifs. Le compagnon transmet ses commandes à VISE via le fichier local `scripts\GpsPersonnelCommande.luau`, créé à la demande.

## Modifier les phrases

Ouvre `phrases-gps.json` dans le Bloc-notes, ou clique sur **Modifier les phrases**. Modifie le texte entre guillemets à droite et enregistre. Le compagnon recharge le fichier automatiquement.

- `{distance}` donne la distance en mètres.
- `{temps}` donne une durée estimée.
- `{route}` donne la route actuelle quand le jeu fournit son nom.
- `{routeSuivante}` donne le nom de la route après le virage, quand le jeu le fournit.
- Les clés `sortieGauche`, `sortieDroite`, `sortieGaucheMaintenant`, `sortieDroiteMaintenant`, `continuerSansDuree` et `rejoindre` sont personnalisables. Si ton fichier est plus ancien, copie les lignes correspondantes du fichier fourni dans le ZIP.

Exemple pour `droite` : « Dans {distance} mètres, prends à droite chef. » Un texte vide rend cette annonce silencieuse. La synthèse s’effectue localement et le choix de la voix ne traduit pas le texte.

Pour arrêter le compagnon, utilise **Quitter le GPS personnel** depuis son icône près de l’horloge. Les sources du compagnon sont incluses dans `source`.

Développé en 2027 · Discord `ducratifoff` · YouTube `@DucraDev`.

Références techniques : [catalogue des fonctions GPS](https://github.com/ragetools/vi-natives), [recherche sur les itinéraires de x3GPS](https://github.com/Alexr03/x3GPS/blob/main/docs/gps-notes.md).
