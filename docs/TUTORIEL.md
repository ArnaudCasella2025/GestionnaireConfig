# Tutoriel — Gestionnaire de configuration

> Avec la multiplication des projet et des fonctionnalités, le dispositif UCA se complexifie. Afin de simplifier l'utilisation et de réduire les erreurs, le Gestionnaire de Configuration permet de créer des profils de lancement d'expérience avec un ensemble d'outils adaptés associé.
> L'objectif de l'outil est de pouvoir vérifier les configurations, installer les outils si nécessaire et lancer les modules nécessaires à une expérience (serveurs, monitoring, daemon etc...)

Sommaire :
1. [Installation et premier lancement](#1-installation-et-premier-lancement)
2. [Paramétrer l'outil (une seule fois)](#2-paramétrer-loutil-une-seule-fois)
3. [Créer et gérer les profils](#3-créer-et-gérer-les-profils)
4. [Deploy](#4-deploy)
5. [Check](#5-check)
6. [Launch](#6-launch)
7. [Lire le journal](#7-lire-le-journal)
8. [Dépannage](#8-dépannage)

---

## 1. Installation et premier lancement

1. Télécharger `GestionnaireConfig.exe` depuis la page
   [Releases](https://github.com/ArnaudCasella2025/GestionnaireConfig/releases/latest) (section *Assets*). 
   Note : Pour le moment c'est un repo perso, donc l'adresse en susceptible de changer quand on refera la review/cleaning/recode complet/redesign du produit au propre dans un environnement Lucid.
2. Lancer.
   Si Windows (SmartScreen / Smart App Control) bloque l'exe, faire Paramètres → Confidentialité et sécurité → Sécurité Windows → Contrôle d'applications et du navigateur → Paramètres du Contrôle intelligent des applications → Désactivé.
3. Pour les casques, installer **ADB** (Android platform-tools) et brancher les casques en USB avec le
   débogage USB autorisé (à confirmer je suis pas sûr).

![Écran principal](tutoriel/01-ecran-principal.png)

L'écran principal se compose de :
- **Profils** (à gauche) : la liste des profils enregistrés ;
- **Profil** (en haut à droite) : le détail du profil sélectionné ;
- la **barre d'actions** : choix des étapes, **Deploy**, **Check**, **Launch** ;
- le **Journal** : le résultat de chaque étape ;
- en haut à droite, la **version** de l'outil et le bouton **Paramètres**.

---

## 2. Paramétrer l'outil (une seule fois)

Bouton **Paramètres** en haut à droite. Toutes les modifications sont enregistrées en cliquant sur **OK**
(**Annuler** les abandonne). **Exporter…/Importer…** en bas à gauche permettent de copier les paramètres
d'un PC à l'autre.

### Général
![Paramètres — Général](tutoriel/10-parametres-general.png)

- **Chemin de adb.exe** : chemin complet (ex. `%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe`), puis **Tester**.
- **Options « adb install »** : `-r -g` par défaut (réinstallation + permissions accordées).
- **Dossier des profils** : vide = dossier par défaut. Un dossier partagé (drive / réseau) permet
  d'utiliser les mêmes profils sur plusieurs PC.
- **Launch disponible (min)** : durée pendant laquelle **Launch** reste actif après un Check réussi. Durée conseillée 5 min.

### Venue
![Paramètres — Venue](tutoriel/11-parametres-venue.png)

Dossier local de destination du fichier Venue, **un pour HTC et un pour PICO**. Le fichier choisi dans le
profil y est copié selon le *Device* du profil.

### Expériences
![Paramètres — Expériences](tutoriel/12-parametres-experiences.png)

La liste des expériences proposées dans le profil. A entrer à la main pour avoir l'ensemble des experiences prises en charge. Attention : le nom de l'expérience doit être le même que celui dans le dossier Config (il va l'utiliser pour reconstituer l'URL).

### Configs
![Paramètres — Configs](tutoriel/13-parametres-configs.png)

Le dossier racine local des configs. Au Deploy, le contenu du dossier *Configs* du profil y est copié, et le
champ `PackageVersion` du fichier `config.global.json` est mis à jour avec la version du build choisi.

### Monitoring, Check-in, Serveur
![Paramètres — Monitoring](tutoriel/14-parametres-monitoring.png)

Les trois onglets fonctionnent de la même façon :
- **Dossier local (cible)** : là où l'application est installée sur ce PC. **Il est vidé** à chaque Deploy
  puis rempli avec la version choisie.
- une ligne par **version** : son dossier sur le drive et le **nom de l'exécutable** (utilisé par Launch).

![Paramètres — Check-in](tutoriel/15-parametres-check-in.png)
![Paramètres — Serveur](tutoriel/16-parametres-serveur.png)

### Builds (APK casques)
![Paramètres — Builds](tutoriel/17-parametres-builds-apk-casques.png)

Une ligne par build : **expérience**, version, dossier sur le drive, nom de l'APK et **package**.
Le package est rempli automatiquement quand on choisit l'APK avec « … » (ou bouton **Lire**).

### Daemon
![Paramètres — Daemon](tutoriel/18-parametres-daemon.png)

- En haut, les **versions du daemon** (même principe que les builds).
- Au milieu, les **commandes de droits** exécutées sur chaque casque après l'installation, dans l'ordre.
  Le préfixe `adb shell` est facultatif. Une commande **Obligatoire** en échec met l'étape en rouge ;
  une facultative (ex. `dpm set-device-owner`, refusée si un compte est déjà présent sur le casque) en orange.
  **Rétablir les commandes d'origine** remet la liste par défaut.
- En bas, la commande **Lancement (Launch)** exécutée sur chaque casque au moment du Launch
  (`{package}` est remplacé par le package du daemon).

### Compatibilité
![Paramètres — Compatibilité](tutoriel/19-parametres-compatibilite.png)

Chaque règle se lit : **SI** [composant] [opérateur] [version] **ALORS** [composant] doit être [opérateur] [version].
Exemples ci-dessus :
- SI Serveur ≥ 0.4.0-dev1 ALORS Monitoring = 2.0.3 ;
- SI Serveur ≥ 0.4.0 ALORS Monitoring = 2.0.4 (pour un serveur 0.4.0, seul ce palier, le plus haut, s'applique) ;
- SI Build Odyssée ≥ 0.8.28 ALORS Daemon ≥ 0.4.0.

Ordre des versions reconnues par le logiciel : `0.3.9 < 0.3.10 < 0.4.0-dev1 < 0.4.0-rc1 < 0.4.0 < 0.4.0f1 < 0.4.1`
(dev < alpha < beta < rc < release < f = fix).

---

## 3. Créer et gérer les profils

![Profils](tutoriel/02-profils.png)

- **Nouveau** crée un profil vide, **Dupliquer** copie le profil sélectionné (pratique pour une variante),
  **Supprimer** le supprime, **Importer…/Exporter…** passent par un fichier `.json`.
- Renseigner :
  - **Nom** ;
  - **Venue (fichier source)** : le **fichier** Venue sur le drive (bouton « … ») ;
  - **Configs (dossier source)** : le **dossier** de configs sur le drive ;
  - **Expérience** et **Device** (HTC / PICO) ;
  - les versions de **Monitoring**, **Check-in**, **Serveur**, **Build (APK)** (liste filtrée selon
    l'expérience) et **Daemon** (vide = pas de daemon).
- **Enregistrer** (Ctrl+S). **Annuler les modifications** revient à la dernière version enregistrée.
  Tant que le profil n'est pas enregistré, le titre de la fenêtre affiche `*`.

---

## 4. Deploy

### Choisir les étapes
![Étapes du Deploy](tutoriel/03-etapes-deploy.png)

La liste à gauche de **Deploy** choisit ce qui est exécuté :
- **Tout déployer** (par défaut) ;
- ou une seule étape : vérification des compatibilités, Venue, Configs, Monitoring, Check-in, Serveur,
  « Casques : build (APK) uniquement », « Casques : daemon uniquement ».

### Déroulé de « Tout déployer »
1. **Vérification des compatibilités.** S'il y a une incompatibilité, une fenêtre liste les problèmes et
   demande de confirmer avant de continuer.
2. **Venue** : copie du fichier dans le dossier HTC ou PICO.
3. **Configs** : copie du dossier, puis mise à jour de `PackageVersion` dans `config.global.json`.
4. **Monitoring, Check-in, Serveur** : le dossier local est vidé puis rempli depuis le drive.
   Si l'application tourne encore, une fenêtre propose de **la fermer** (sinon le dossier ne peut pas être vidé).
   La progression de la copie s'affiche en direct :

![Deploy en cours](tutoriel/04-deploy-en-cours.png)

5. **Casques** : la fenêtre des casques s'ouvre.

![Fenêtre des casques](tutoriel/05-casques.png)

   - En haut : le build et le daemon qui vont être installés.
   - Cocher les casques voulus (seuls les casques **Prêt** peuvent être cochés). Un casque
     « Non autorisé » doit accepter le débogage USB dans le casque, puis **Réactualiser**.
   - **Installer** : pour chaque casque, désinstallation puis installation du build, puis installation du
     daemon et exécution des commandes de droits.
   - **Skip** : passe l'étape casques sans rien installer.

6. Fin du Deploy : toutes les lignes du journal sont vertes.

![Deploy terminé](tutoriel/06-deploy-termine.png)

> Un Deploy invalide le Check précédent : **Launch** redevient gris (« Check nécessaire avant Launch »).

---

## 5. Check

Le bouton **Check** vérifie, sans rien modifier :
- la compatibilité des versions du profil ;
- que le fichier **Venue** local est identique à celui du drive ;
- que le dossier **Configs** local a le même contenu (avec le bon `PackageVersion`) ;
- que **Monitoring, Check-in et Serveur** installés correspondent aux versions du profil ;
- sur chaque **casque branché**, la version du build et du daemon installés.

### Check en échec
![Check en échec](tutoriel/07-check-echec.png)

Les lignes en rouge indiquent ce qui ne correspond pas (fichier différent, version différente, application
manquante…). Corriger (souvent : relancer le Deploy de l'étape concernée), puis refaire un Check.

### Check réussi
![Check réussi](tutoriel/08-check-ok.png)

Si tout est vert, **Launch** devient actif et le texte sous les boutons indique pendant combien de temps
(« Check OK — Launch disponible encore 15 min »). Passé ce délai, ou si le profil ou les paramètres
changent, Launch redevient gris et il faut refaire un Check.

---

## 6. Launch

![Launch](tutoriel/09-launch.png)

**Launch** démarre, dans l'ordre :
1. le **Serveur** ;
2. le **Monitoring** ;
3. le **Check-in** ;
4. le **daemon** sur chaque casque branché et prêt.

---

## 7. Lire le journal

| Icône / couleur | Signification |
|---|---|
| ✓ vert | étape réussie |
| … bleu | étape en cours (progression affichée à droite) |
| ! orange | avertissement : l'étape est passée mais quelque chose mérite attention |
| ✕ rouge | erreur : l'étape a échoué, le message explique pourquoi |
| » gris | étape ignorée (Skip, ou pas de daemon dans le profil) |

Le bouton **Annuler** (à droite de Launch) interrompt le Deploy ou le Check en cours.

---

## 8. Dépannage

| Problème | Solution |
|---|---|
| « Venue introuvable » ou « est un dossier » | Le champ Venue doit pointer vers un **fichier**, pas un dossier. |
| « Accès refusé » sur un `.exe` | L'application tourne encore : la fermer (ou accepter la fermeture proposée). |
| Aucun casque détecté | Vérifier le câble, le chemin d'adb (*Paramètres → Général → Tester*) et le débogage USB. |
| Casque « Non autorisé » | Accepter la demande de débogage USB dans le casque puis **Réactualiser**. |
| `dpm set-device-owner` en orange | Normal si un compte est déjà présent sur le casque, ou si le daemon est déjà device owner. |
| Launch reste gris | Faire un **Check** : il doit être entièrement vert. |
