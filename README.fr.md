<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="84">
  <h1>cliknwin 0.23.0</h1>
  <p>Installez vos applications, retrouvez vos fichiers et repérez ce qui prend de la place. Gardez votre sélection dans un profil pour votre prochain PC.</p>
  <p>macOS 13+ · Windows 11 x64 · Windows 10 x64 · Gratuit · 6 langues</p>

[English](README.md) &nbsp; · &nbsp; [Русский](README.ru.md) &nbsp; · &nbsp; [Deutsch](README.de.md) &nbsp; · &nbsp; **Français** &nbsp; · &nbsp; [Español](README.es.md) &nbsp; · &nbsp; [简体中文](README.zh-CN.md)

[**v0.23.0 · GitHub Releases**](https://github.com/jabrailkhalil/clicknwin/releases/tag/v0.23.0) · [Guide en anglais](docs/macOS.md) · [Versions pour Mac](docs/macOS-build.md) · [Installation sous Windows](docs/desktop-builds.md)

</div>

## Installer la version 0.23.0

**Les versions précédentes n’installeront pas ces paquets automatiquement.** Dès la publication, choisissez le fichier pour votre système dans la rubrique **Assets** de la page de la version.

| Système | Fichier |
| --- | --- |
| macOS · Apple Silicon | `cliknwin-macOS-arm64.zip` |
| macOS · Intel | `cliknwin-macOS-x86_64.zip` |
| Windows x64 · installation | `cliknwin-setup.msi` |
| Windows x64 · portable | `cliknwin-portable.zip` |
| Windows x64 · recherche autonome | `cliknwin.Search.exe` |

> [!IMPORTANT]
> L’app Mac porte une signature ad hoc sans notarisation par Apple. Gatekeeper peut bloquer le premier lancement.
>
> Les paquets Windows utilisent un certificat Authenticode temporaire autosigné. Windows peut indiquer un éditeur inconnu. N’installez pas ce certificat. Si votre antivirus signale une menace, arrêtez l’installation.

### macOS 13+

Quittez cliknwin avec **⌘Q**, décompressez le ZIP et déplacez `cliknwin.app` dans **Applications** en remplaçant la copie précédente.

Dans **Préférences → Rechercher des mises à jour**, cliknwin consulte GitHub pour trouver une version stable plus récente pour votre Mac. La vérification au démarrage est désactivée par défaut. Si vous l’autorisez, elle a lieu au plus une fois par jour. Vous pouvez reporter le rappel de 24 heures ou ignorer une version. Le téléchargement et l’installation sont manuels.

### Windows 10 / 11 x64 · .NET Framework 4.8

**MSI** · Quittez cliknwin depuis la zone de notification et fermez Search. Pour mettre à jour une installation, exécutez le nouveau MSI avec votre compte habituel. Le programme ajoute cliknwin et Search au menu Démarrer et enregistre la désinstallation.

**Portable** · Sauvegardez `Data`, décompressez tout le ZIP dans un autre dossier accessible en écriture et copiez-y `Data`. Gardez `portable.txt` à côté de `cliknwin.exe` et lancez l’exécutable. **Ctrl+K** ouvre la recherche de réglages dans la barre de titre.

[**macOS 14+ · Applications natives et compilation**](Source/macOS/README.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark-fr.png">
  <img alt="cliknwin · Une seule application pour Windows 10 et 11" src="docs/home-light-fr.png" width="100%">
</picture>

## Compatibilité Windows

cliknwin [détecte la version de Windows](Source/Platform.cs) à chaque démarrage, même si vous déplacez le dossier portable sur un autre PC. La recherche et les profils proposent les réglages compatibles. Lors de l’importation, survolez le nombre de réglages ignorés pour en voir la liste.

| Version | Fonctions de cliknwin |
| --- | --- |
| **Windows 10 et 11** | Recherche de fichiers, nettoyage du cache, désinstallation et mise à jour des applications, exclusion de sources dans le lecteur. Une option permet d’ouvrir une fenêtre de recherche distincte quand vous tapez dans le menu Démarrer. |
| **[Windows 10](Source/FolderIcons.cs)** | Les dossiers ordinaires, les fichiers ZIP et les raccourcis de l’Explorateur utilisent des fichiers ICO distincts. La modification des icônes de dossiers pour tout le système nécessite des droits administrateur. Sous Windows 10, vous pouvez également utiliser de petits boutons dans la barre des tâches et afficher un bouton par fenêtre. |
| **[Windows 11](Source/Catalog.cs)** | Personnalisation du menu contextuel de l’Explorateur et de l’alignement de la barre des tâches. La commande « Fin de tâche » de la barre des tâches est disponible à partir de la build `22621.2361`. |
| **[Build de Windows 11](Source/TaskbarChoices.cs)** | Boutons distincts pour chaque fenêtre à partir de la build `22621.2361`. Petites icônes de la barre des tâches à partir de la build `26100.4484`. |

Nous avons testé **0.22.2** sous Windows 11 avec des numéros de build réels et simulés. Le test sous Windows 10 reste à faire. Nous avons retiré la version 0.22.1 après une alerte de Microsoft Defender sur son exécutable. Ne restaurez pas les fichiers mis en quarantaine.

## Prise en main

🌐 Le menu du globe permet de suivre Windows ou de choisir une langue. Les nouvelles traductions sont en bêta.

### Mettre à jour cliknwin

Les versions Windows de cette branche conservent le mode de mise à jour choisi. Sans choix enregistré, cliknwin consulte GitHub uniquement à l’ouverture de la fenêtre de mise à jour via la flèche de téléchargement. Choisissez **Me prévenir** pour une vérification au démarrage puis toutes les six heures. Un rappel par jour au maximum s’affiche dans la zone de notification pour une même version. Le mode automatique installe aussi les mises à jour lorsque cliknwin est dans la zone de notification et que Search est fermé.

L’outil exige une liste de fichiers signée par un éditeur de confiance. Installez 0.23.0 manuellement selon les étapes ci-dessus.

GitHub Actions · [macOS 52638048196](https://github.com/jabrailkhalil/clicknwin/actions/runs/52638048196) · [Windows 52638151377](https://github.com/jabrailkhalil/clicknwin/actions/runs/52638151377)

## 261 entrées dans le Store

Choisissez navigateurs, messageries, jeux et outils par catégorie, puis installez votre sélection en une fois. Le catalogue indique la source de chaque appli. Xynapse et Xynapse Light suivent des versions GitHub distinctes.

Dans la version de développement, [Shifrus](https://clickn.dev/fr/shifrus/) arrive en tête des recommandations du Store. Choisissez **Portable** puis un dossier. cliknwin vérifie le ZIP de la dernière version stable pour Windows avant de l’extraire. L’intégration à Firefox est facultative.

Sur la page d’accueil, « Enregistrer les réglages » crée un fichier JSON des réglages Windows pris en charge. Ajoutez des applis au profil complet et vérifiez les changements avant de les appliquer.

![Recommandations du Store par catégorie](docs/programs-fr.png)

### Désinstallation

Le catalogue compare certaines clés du registre avant et après installation, sans service de surveillance permanent. Examinez les résidus après désinstallation. Les clés choisies sont sauvegardées avant suppression.

**Essai avec PuTTY 0.85** · Windows Installer a supprimé les 10 fichiers et 10 clés du MSI. cliknwin a vérifié qu’il ne restait aucun élément de cette liste. Une clé était inaccessible lors du contrôle élargi.

| MSI | fichiers | clés | restants |
| :--- | ---: | ---: | ---: |
| PuTTY 0.85 x64 | 10 | 10 | 0 |

> Sélectionnez cliknwin dans Désinstallation pour retirer la version MSI. Les données sont conservées par défaut. L’option envoie réglages, journaux et sauvegardes de fichiers à la corbeille et efface définitivement les sauvegardes de démarrage du registre. Le profil est partagé. Les thèmes actifs et les autres applications restent. Pour le ZIP, quittez et supprimez uniquement le dossier dédié.

## FreeSpace & cliknwin Search

Comparez les tailles et ouvrez un secteur dans l’Explorateur. Vérifiez le chemin avant la mise à la corbeille. Recherchez avec un motif comme `*.pdf`.

### Quelle vitesse de recherche ?

| Windows 11 x64 | *.txt |
| :--- | ---: |
| cliknwin Search | **0.034 ms** |
| Windows Search (OLE DB) | 13.86 ms |

10 000 fichiers, 100 résultats, médiane de 21 requêtes sur un PC Windows 11. Index prêts, sans affichage. cliknwin cherche en mémoire. Windows Search inclut SQL et OLE DB. Construction de notre index mesurée séparément en 22,95 ms.

[Reproduire le test](Source/Checks/SearchBenchmark.ps1) · [JSON](docs/search-benchmark-0.21.0.json) · [FreeSpace / NTFS](docs/freespace-test.md)

## Distinguez vos dossiers par couleur

Choisissez quelques dossiers ou tous. Personnalisez le curseur, les flèches des raccourcis et la barre des tâches. Créez un point de restauration avant de remplacer les icônes système.

![cliknwin · Distinguez vos dossiers par couleur](docs/appearance-fr.png)

- **Démarrage** · Glissez un raccourci dans Démarrage. Une seule application en zone de notification gère le lecteur, la barre des tâches et l’index. Sans lancement automatique, démarrez ces fonctions manuellement.
- **Nettoyage** · Vérifiez le cache. Téléchargements et corbeille nécessitent une sélection explicite. Vider la corbeille est définitif. Même en mode portable, les réglages Windows et les installateurs tiers peuvent modifier le registre.

## Transférer un profil

Exportez un profil JSON et ouvrez-le sur un autre PC. Vérifiez les changements avant de les appliquer. Vous pouvez aussi charger un profil depuis GitHub.

[Explorer + QuickLook](Source/Presets/work.json) · [Dark](Source/Presets/night.json) · [Click’n’Translate + Softbeam](Source/Presets/author.json)

## Compiler et tester

C# · WPF · .NET Framework 4.8 · Windows PowerShell 5.1 · [WiX 5](Source/Packaging)

```powershell
.\Source\build.ps1 -Destination .\bin
.\Source\Standalone\BuildSearch.ps1 -Destination .\bin
powershell.exe -STA -NoProfile -File .\Source\Checks\Verify.ps1 -Exe .\bin\cliknwin.exe
```

[Checks](Source/Checks) · [Libraries & licenses](Source/Libraries) · [W11 Cursors © Jepri Creations](https://www.deviantart.com/jepricreations) · [Softbeam](Source/Softbeam/README.md) · [GitHub Issues](https://github.com/jabrailkhalil/clicknwin/issues)

---

[clickn.dev](https://clickn.dev/fr/clicknwin/) · [@jabrailkhalil](https://github.com/jabrailkhalil)
