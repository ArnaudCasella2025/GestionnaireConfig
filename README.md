# Gestionnaire de configuration

Utilitaire Windows (WPF / .NET 8) pour déployer en un clic un **profil** complet : fichier Venue, configs,
applications PC (Monitoring, Check-in, Serveur) et build de l'expérience sur les casques VR (HTC / PICO) via ADB.

> 📖 **[Tutoriel illustré (captures d'écran)](docs/TUTORIEL.md)**

## Installation

Télécharger `GestionnaireConfig.exe` (artefact **GestionnaireConfig-win-x64** du workflow GitHub Actions
« Build Windows »). C'est un exécutable unique et autonome : aucune installation de .NET n'est nécessaire.

Prérequis pour l'installation sur casques : **ADB** (Android platform-tools). Indiquer le chemin de `adb.exe`
dans *Paramètres → Général* (bouton **Tester** pour vérifier).

## Utilisation

### Profils
Liste à gauche : **Nouveau**, **Dupliquer**, **Supprimer**, **Importer…/Exporter…** (fichier `.json`).
Un profil contient :

| Champ | Description |
|---|---|
| Nom | Nom du profil (= nom du fichier) |
| Venue | Fichier Venue source |
| Configs | Dossier source des configs |
| Expérience | Expérience / app casque (liste définie dans les paramètres) |
| Device | HTC ou PICO |
| Monitoring / Check-in / Serveur | Version de chaque application PC |
| Build (APK) | Version de l'APK de l'expérience sélectionnée (liste filtrée par expérience) |
| Daemon | Version du daemon installé sur les casques après le build (vide = pas de daemon) |

Modifier les champs puis **Enregistrer** (Ctrl+S). Le titre de la fenêtre affiche `*` tant que le profil n'est pas enregistré.

### Deploy
La liste déroulante à gauche du bouton **Deploy** choisit ce qui est exécuté : **Tout déployer** (par défaut)
ou une seule étape (Vérification des compatibilités, Venue, Configs, Monitoring, Check-in, Serveur, Casques : build, Casques : daemon),
pratique pour tester étape par étape. En mode « une étape », aucune confirmation de compatibilité n'est demandée
et **Launch** ne s'active qu'après un « Tout déployer » réussi.

1. **Vérification des compatibilités** : versions absentes des paramètres + règles de l'onglet *Compatibilité*.
   En cas d'incompatibilité, la liste est affichée et une confirmation est demandée.
2. **Venue** : le fichier source est copié dans le dossier Venue HTC ou PICO selon le Device
   (renommé si un *nom de fichier cible* est défini).
3. **Configs** : le contenu du dossier source est copié dans `[dossier de config]\[Nom de l'expérience]`
   (les fichiers existants sont écrasés ; les autres sont conservés).
   Ensuite, dans la **copie** de `config.global.json` (à la racine, sinon dans un sous-dossier), le champ `PackageVersion` reçoit la version de Build du profil ; le reste du fichier n'est pas modifié, et le fichier sur le drive n'est jamais touché. Fichier ou champ absent : avertissement orange.
4. **Monitoring, Check-in, Serveur** : le dossier local est **vidé**, puis rempli avec le contenu du dossier drive
   de la version choisie. Par sécurité, rien n'est supprimé si le dossier drive est introuvable, et les chemins
   dangereux (racine d'un lecteur, dossiers système/utilisateur) sont refusés.
   Si un de ces programmes tourne encore (même sans fenêtre), l'outil propose de le fermer ; sinon l'étape s'arrête **sans rien supprimer**. L'avancement de la copie (%, fichiers, Mo) s'affiche en direct dans le journal.
5. **Casques** : une fenêtre liste les casques connectés (**Réactualiser**, cases à cocher).
   - **Installer** : lecture du nom de package dans l'APK (le champ Package des paramètres sert de secours si l'APK est illisible), désinstallation de l'app existante si présente,
     installation du nouvel APK, sur chaque casque sélectionné.
   - **Skip** : étape ignorée.
6. **Daemon** (si une version est choisie dans le profil), sur les mêmes casques, après le build :
   - installation de l'APK du daemon en **mise à jour sur place** (pas de désinstallation préalable : un daemon
     « device owner » ne peut pas être désinstallé) ; si la mise à jour est refusée (signature différente…),
     désinstallation puis réinstallation ;
   - **droits** : les commandes `adb shell` de l'onglet *Daemon* des paramètres, dans l'ordre (device owner — facultatif —,
     `appops` SYSTEM_ALERT_WINDOW et GET_USAGE_STATS, service d'accessibilité). Une commande obligatoire en échec = rouge,
     une facultative = orange.

Chaque étape s'affiche dans le **Journal** : vert = OK, rouge = erreur, orange = avertissement.
Une étape en erreur n'arrête pas les suivantes (elles sont indépendantes).

### Check
Le bouton **Check** vérifie, sans rien modifier, que ce qui est en place correspond au profil :

1. **Compatibilité des versions** (comme à l'étape de Deploy).
2. **Venue** : le fichier local est identique (octet par octet) au fichier en ligne.
3. **Configs** : chaque fichier du dossier en ligne est présent et identique en local ; pour `config.global.json`,
   la comparaison tient compte du `PackageVersion` remplacé au déploiement. Fichiers en plus en local : avertissement.
4. **Monitoring, Check-in, Serveur** : le dossier local correspond à la version du profil sur le drive
   (même liste de fichiers, même taille et même date — le déploiement conserve la date d'origine). Les exécutables
   Unity ne portent pas le numéro de version de l'app, d'où cette comparaison avec le drive.
5. **Casques connectés** : la version du build et du daemon installés (lue sur le casque : versionName / versionCode)
   est comparée à celle des APK du profil. Aucun casque branché : avertissement.

Rouge = non conforme, orange = à regarder (n'empêche pas Launch).

### Launch
Disponible uniquement après un **Check réussi** (aucune erreur), pendant une durée réglable dans les paramètres
(onglet *Général*, 15 min par défaut). Ensuite, ou si le profil / les paramètres changent, ou après un Deploy,
Launch se regrise et un nouveau Check est nécessaire. Lance le **Serveur**, puis le **Monitoring** et le **Check-in**
depuis leurs dossiers locaux avec le nom d'exécutable de la version choisie.
Si le profil a un daemon, celui-ci est ensuite **démarré sur chaque casque branché** (commande réglable dans
l'onglet *Daemon* des paramètres ; par défaut `monkey -p {package} -c android.intent.category.LAUNCHER 1`,
comme un appui sur l'icône de l'app).

## Paramètres

| Onglet | Contenu |
|---|---|
| Général | Chemin d'ADB, options `adb install` (défaut `-r -g`), dossier des profils (peut être un dossier partagé) |
| Venue | Dossiers cibles HTC et PICO, nom de fichier cible optionnel |
| Expériences | Liste des expériences |
| Configs | Dossier local racine des configs |
| Monitoring / Check-in / Serveur | Dossier local cible + versions (version, dossier drive, nom de l'exe) |
| Builds (APK casques) | Versions par expérience : dossier drive, nom de l'APK (« … » pour choisir le fichier), package Android (rempli automatiquement depuis l'APK, ou bouton « Lire » de la ligne) |
| Daemon | Versions du daemon (dossier drive, APK, package) + liste des commandes de droits (`adb shell …`, obligatoire / facultative, modifiables, « Rétablir les commandes d'origine ») |
| Compatibilité | Règles `SI [composant] [op] [version] ALORS [composant] doit être [op] [version]` |

Exemples de règles :
- `SI Monitoring = 2.1 ALORS Serveur ≥ 3.0` (version minimale du serveur)
- `SI Build (Space) ≥ 1.5 ALORS Serveur ≤ 4.2` (version maximale du serveur pour une expérience)
- Opérateur `*` côté condition = la règle s'applique à toutes les versions.
- **Paliers** : `SI Serveur ≥ 0.4.0-dev1 ALORS Monitoring = 2.0.3` et `SI Serveur ≥ 0.4.0 ALORS Monitoring = 2.0.4`.
  Quand plusieurs règles « ≥ » (ou « ≤ ») portent sur les mêmes composants (et expériences) avec le même opérateur
  cible, seule celle au seuil le plus haut (le plus bas pour « ≤ ») s'applique : un serveur 0.4.0 exige Monitoring 2.0.4,
  un serveur 0.4.0-dev2 exige 2.0.3. Des opérateurs cibles différents restent cumulés.

Ordre des versions (notation maison) : segments comparés numériquement, puis le qualificatif éventuel :
`dev` < `alpha`/`a` < `beta`/`b` < `rc` < **release** (version nue) < `f` (fix), puis son numéro.
`0.3.9 < 0.3.10 < 0.4.0-dev1 < 0.4.0-rc1 < 0.4.0 < 0.4.0f1 < 0.4.0f2 < 0.4.1` — séparateur libre (`0.4.0-f1` = `0.4.0f1`),
majuscules ignorées, `v` initial ignoré, `0.4` = `0.4.0`. Un qualificatif inconnu est traité comme une pré-release (avant `rc`).
Dans une règle, l'expérience n'est modifiable que pour le composant Build.

Les paramètres sont enregistrés dans `%AppData%\GestionnaireConfig\settings.json` et les profils dans
`%AppData%\GestionnaireConfig\Profiles\` (par défaut). **Importer/Exporter** dans la fenêtre des paramètres
permet de recopier la configuration sur un autre PC. La variable d'environnement `GESTIONNAIRECONFIG_DATA`
permet de changer ce dossier (installation portable).

## Développement

```
src/GestionnaireConfig.Core    logique métier (modèles, compatibilité, copies, ADB, lecture APK) — net8.0
src/GestionnaireConfig.App     interface WPF — net8.0-windows
tests/GestionnaireConfig.Core.Tests   tests unitaires xUnit
```

```bash
dotnet test tests/GestionnaireConfig.Core.Tests
```

```bash
dotnet publish src/GestionnaireConfig.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

`GestionnaireConfig.exe --smoke <dossier>` ouvre toutes les fenêtres avec des données d'exemple (dans un dossier
temporaire), vérifie l'absence d'erreurs et enregistre des captures d'écran : c'est le contrôle exécuté en CI.
