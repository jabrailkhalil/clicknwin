**macOS 13+ · Apple Silicon et Intel** — [Télécharger](https://github.com/jabrailkhalil/clicknwin/actions/runs/52630382794) · [Guide en anglais](docs/macOS.md)

<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="84">
  <h1>cliknwin</h1>
  <strong>Une seule application pour Windows 10 et 11</strong>
  <p>Installez vos applications, retrouvez vos fichiers et repérez ce qui prend de la place. Gardez votre sélection dans un profil pour votre prochain PC.</p>
  <p>Windows 11 x64 · Windows 10 x64 · .NET Framework 4.8 · Gratuit · 6 langues</p>

[English](README.md) &nbsp; · &nbsp; [Русский](README.ru.md) &nbsp; · &nbsp; [Deutsch](README.de.md) &nbsp; · &nbsp; **Français** &nbsp; · &nbsp; [Español](README.es.md) &nbsp; · &nbsp; [简体中文](README.zh-CN.md)

[**Aperçu de la nouvelle interface Windows · 0.22.3 preview 1**](https://github.com/jabrailkhalil/clicknwin/actions/runs/52631762732) · [SHA-256](docs/desktop-builds.md)

Téléchargez **cliknwin-Windows-x64** dans Artifacts. Décompressez le fichier, puis utilisez le MSI ou extrayez le ZIP portable et ouvrez `cliknwin.exe`. **Ctrl+K** active la recherche dans la barre de titre.

**Version stable**

[**Télécharger le MSI ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) &nbsp; · &nbsp; [**Portable ZIP ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) &nbsp; · &nbsp; [Notes de version](https://github.com/jabrailkhalil/clicknwin/releases/latest) &nbsp; · &nbsp; [clickn.dev](https://clickn.dev/fr/clicknwin/)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark-fr.png">
  <img alt="cliknwin · Une seule application pour Windows 10 et 11" src="docs/home-light-fr.png" width="100%">
</picture>
</div>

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

| Windows x64 | Choisir un format |
| --- | --- |
| [**MSI**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) | Ajoute cliknwin et la recherche au menu Démarrer et enregistre la désinstallation dans Windows. Utilisez un compte standard. |
| [**Portable ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) | Extrayez le ZIP dans un dossier accessible en écriture et lancez clicknwin.exe. Les réglages restent dans Data. Aucun démarrage ni enregistrement automatique. Gardez portable.txt à côté de l’application. |
| [**Offline ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-offline.zip) | L’archive étendue inclut les programmes d’installation de Click’n’Translate, de Visual C++ et de DirectX, ainsi que des outils pour .NET Framework. Certaines opérations nécessitent une connexion internet. |
| [**Search EXE**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/ClickNWin.Search.exe) | cliknwin Search · *.pdf · *.png · *.docx |

🌐 Le menu du globe permet de suivre Windows ou de choisir une langue. Les nouvelles traductions sont en bêta.

### Mettre à jour cliknwin

Cliquez sur la flèche de téléchargement en haut de la fenêtre pour choisir un mode. Par défaut, cliknwin consulte GitHub au démarrage puis toutes les 6 heures et signale les nouvelles versions. En mode automatique, la mise à jour se fait dans la zone de notification une fois Search fermé. En mode manuel, la vérification se fait à l’ouverture de la fenêtre de mise à jour.

La version portable utilise le ZIP et la version installée le MSI. Search est mis à jour avec cliknwin. Avant l’installation, l’application vérifie la signature du manifeste, la version et le SHA-256.

> [!IMPORTANT]
> Bêta avec certificat autosigné. Windows peut indiquer un éditeur inconnu. Vérifiez le fichier. Si l’antivirus signale une menace, arrêtez et signalez-la.
>
> [Sommes SHA-256](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt) · [SHA256SUMS.txt.p7s](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt.p7s) · [VerifyDownload.ps1](Source/VerifyDownload.ps1)

```powershell
.\Source\VerifyDownload.ps1 -File .\clicknwin-setup.msi
```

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
