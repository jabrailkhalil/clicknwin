**macOS 13+ · Apple Silicon und Intel** — [Download](https://github.com/jabrailkhalil/clicknwin/actions/runs/52635496469) · [Anleitung auf Englisch](docs/macOS.md)

<div align="center">
  <img src="Source/Assets/brand.png" alt="" width="84">
  <h1>cliknwin</h1>
  <strong>Eine App für Windows 10 und 11</strong>
  <p>Installiere Apps, finde Dateien und sieh, was auf deiner Festplatte Platz braucht. Speichere deine Auswahl für den nächsten PC.</p>
  <p>Windows 11 x64 · Windows 10 x64 · .NET Framework 4.8 · Kostenlos · 6 Sprachen</p>

[English](README.md) &nbsp; · &nbsp; [Русский](README.ru.md) &nbsp; · &nbsp; **Deutsch** &nbsp; · &nbsp; [Français](README.fr.md) &nbsp; · &nbsp; [Español](README.es.md) &nbsp; · &nbsp; [简体中文](README.zh-CN.md)

[**Windows-Vorschau im neuen Design · 0.22.3 preview 1**](https://github.com/jabrailkhalil/clicknwin/actions/runs/52631762732) · [SHA-256](docs/desktop-builds.md)

Lade **cliknwin-Windows-x64** unter Artifacts herunter. Entpacke die Datei und verwende die MSI oder entpacke das portable ZIP und starte `cliknwin.exe`. **Strg+K** öffnet die Suche in der Titelleiste.

**Stabile Version**

[**MSI herunterladen ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) &nbsp; · &nbsp; [**Portable ZIP ↓**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) &nbsp; · &nbsp; [Versionshinweise](https://github.com/jabrailkhalil/clicknwin/releases/latest) &nbsp; · &nbsp; [clickn.dev](https://clickn.dev/de/clicknwin/)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/home-dark-de.png">
  <img alt="cliknwin · Eine App für Windows 10 und 11" src="docs/home-light-de.png" width="100%">
</picture>
</div>

## Windows-Kompatibilität

cliknwin [erkennt den Windows-Build](Source/Platform.cs) bei jedem Start, auch nach einem Wechsel des PCs mit der portablen Version. Suche und Profile zeigen passende Einstellungen. Beim Import sehen Sie die übersprungenen Optionen, wenn Sie den Mauszeiger über deren Anzahl bewegen.

| Version | Funktionen von cliknwin |
| --- | --- |
| **Windows 10 und 11** | Dateien suchen, Cache leeren, Programme entfernen und aktualisieren, Quellen im Player ausschließen. Auf Wunsch öffnet sich beim Tippen im Startmenü ein eigenes Suchfenster. |
| **[Windows 10](Source/FolderIcons.cs)** | Für normale Ordner, ZIP-Dateien und Explorer-Verknüpfungen werden separate ICO-Dateien verwendet. Für die systemweite Änderung der Ordnersymbole sind Administratorrechte erforderlich. Unter Windows 10 können Sie auch kleine Taskleistenschaltflächen und eine eigene Schaltfläche für jedes Fenster verwenden. |
| **[Windows 11](Source/Catalog.cs)** | Kontextmenü des Explorers und Ausrichtung der Taskleiste anpassen. Der Befehl „Task beenden“ in der Taskleiste ist ab Build `22621.2361` verfügbar. |
| **[Windows 11 Build](Source/TaskbarChoices.cs)** | Separate Schaltflächen für jedes Fenster ab `22621.2361`, kleine Taskleistensymbole ab `26100.4484`. |

**0.22.2** wurde unter Windows 11 mit echten und simulierten Buildnummern getestet. Ein Test direkt unter Windows 10 steht noch aus. Wir haben 0.22.1 nach einer Warnung von Microsoft Defender zur EXE zurückgezogen. Stellen Sie keine Dateien aus der Quarantäne wieder her.

## Erste Schritte

| Windows x64 | Paket wählen |
| --- | --- |
| [**MSI**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-setup.msi) | Fügt cliknwin und die Suche zum Startmenü hinzu und registriert die Deinstallation in Windows. Als normaler Benutzer starten. |
| [**Portable ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-portable.zip) | ZIP vollständig in einen beschreibbaren Ordner entpacken und clicknwin.exe starten. Einstellungen bleiben in Data. Kein automatischer Start und kein Installationseintrag. portable.txt neben der App lassen. |
| [**Offline ZIP**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/clicknwin-offline.zip) | Das erweiterte Archiv enthält Installationsdateien für Click’n’Translate, Visual C++ und DirectX sowie Werkzeuge für .NET Framework. Einige Schritte erfordern weiterhin eine Internetverbindung. |
| [**Search EXE**](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/ClickNWin.Search.exe) | cliknwin Search · *.pdf · *.png · *.docx |

🌐 Im Globusmenü wählst du die Windows-Sprache oder eine feste Sprache. Neue Übersetzungen sind in der Beta.

### cliknwin aktualisieren

Wähle über den Downloadpfeil oben im Fenster einen Modus aus. Standardmäßig prüft cliknwin GitHub beim Start und alle 6 Stunden und meldet neue Versionen. Im automatischen Modus installiert es Updates im Infobereich und kehrt dorthin zurück, sobald Search geschlossen ist. Im manuellen Modus sucht es nur beim Öffnen des Updatefensters nach Updates.

Die portable Version nutzt ZIP, die installierte Version MSI. Search wird mit cliknwin aktualisiert. Vor der Installation prüft die App die Signatur der Dateiliste, die Version und SHA-256.

> [!IMPORTANT]
> Beta mit selbstsigniertem Zertifikat. Windows kann einen unbekannten Herausgeber melden. Prüfe den Download. Bei einer Bedrohungsmeldung abbrechen und melden.
>
> [SHA-256-Prüfsummen](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt) · [SHA256SUMS.txt.p7s](https://github.com/jabrailkhalil/clicknwin/releases/latest/download/SHA256SUMS.txt.p7s) · [VerifyDownload.ps1](Source/VerifyDownload.ps1)

```powershell
.\Source\VerifyDownload.ps1 -File .\clicknwin-setup.msi
```

## 261 Einträge im Store

Wähle Browser, Messenger, Spiele und Tools nach Kategorie aus und installiere sie gemeinsam. Im Katalog siehst du die Quelle jeder App. Xynapse und Xynapse Light beziehen ihre Versionen getrennt von GitHub.

In der Entwicklungsversion steht [Shifrus](https://clickn.dev/de/shifrus/) an erster Stelle der Empfehlungen im Store. Wähle **Portable** und einen Ordner. cliknwin prüft das ZIP-Archiv der neuesten stabilen Windows-Version vor dem Entpacken. Firefox lässt sich optional verbinden.

Auf der Startseite sichert „Einstellungen speichern“ unterstützte Windows-Einstellungen als JSON. Im vollständigen Profil kannst du Apps ergänzen. Vor dem Import siehst du alle Änderungen.

![Empfehlungen im Store nach Kategorie](docs/programs-de.png)

### Deinstallation

Der Katalog vergleicht ausgewählte Registrierungseinträge vor und nach der Installation. Kein ständiger Überwachungsdienst. Prüfe Reste nach der Deinstallation. Ausgewählte Schlüssel werden vor dem Löschen gesichert.

**Test mit PuTTY 0.85** · Windows Installer entfernte alle 10 Dateien und 10 Registrierungsschlüssel der MSI-Liste. cliknwin bestätigte, dass davon nichts übrig war. Ein Schlüssel war beim erweiterten Scan nicht lesbar.

| MSI | Dateien | Schlüssel | übrig |
| :--- | ---: | ---: | ---: |
| PuTTY 0.85 x64 | 10 | 10 | 0 |

> Wähle cliknwin in der Deinstallation für die MSI-Version. Daten bleiben standardmäßig erhalten. Optional wandern Einstellungen, Protokolle und Dateisicherungen in den Papierkorb. Autostart-Sicherungen in der Registrierung werden dauerhaft gelöscht. Das Profil ist gemeinsam. Windows-Designs und andere Apps bleiben. Portable beenden und nur den eigenen Ordner löschen.

## FreeSpace & cliknwin Search

Vergleiche Ordnergrößen und öffne Diagrammsegmente im Explorer. Prüfe den Pfad vor dem Löschen. Suche mit Platzhaltern wie `*.pdf`.

### Wie schnell ist die Suche?

| Windows 11 x64 | *.txt |
| :--- | ---: |
| cliknwin Search | **0.034 ms** |
| Windows Search (OLE DB) | 13.86 ms |

10.000 Dateien, 100 Treffer, Median aus 21 Abfragen auf einem PC mit Windows 11. Warme Indizes ohne UI. cliknwin suchte im Speicher, Windows Search über SQL und OLE DB. Separater Indexaufbau bei uns in 22,95 ms.

[Test wiederholen](Source/Checks/SearchBenchmark.ps1) · [JSON](docs/search-benchmark-0.21.0.json) · [FreeSpace / NTFS](docs/freespace-test.md)

## Ordner farblich sortieren

Markiere einzelne Ordner oder ändere alle. Passe Mauszeiger, Verknüpfungspfeile und Taskleiste an. Erstelle vor dem Ändern der Systemsymbole einen Wiederherstellungspunkt.

![cliknwin · Ordner farblich sortieren](docs/appearance-de.png)

- **Autostart** · Ziehe eine Verknüpfung in den Autostart. Eine Tray-App steuert Wiedergabe, Taskleisteneffekte und Suchindex. Ohne Autostart musst du die Funktionen selbst starten.
- **Bereinigung** · Prüfe zuerst die Cache-Größe. Downloads und Papierkorb erfordern eine Auswahl. Das Leeren ist endgültig. Auch im portablen Modus können Windows-Änderungen und fremde Installer in die Registrierung schreiben.

## Profil übertragen

Exportiere ein JSON-Profil, öffne es auf einem anderen PC und prüfe die Änderungen vor dem Anwenden. Profile lassen sich auch von GitHub laden.

[Explorer + QuickLook](Source/Presets/work.json) · [Dark](Source/Presets/night.json) · [Click’n’Translate + Softbeam](Source/Presets/author.json)

## Erstellen und testen

C# · WPF · .NET Framework 4.8 · Windows PowerShell 5.1 · [WiX 5](Source/Packaging)

```powershell
.\Source\build.ps1 -Destination .\bin
.\Source\Standalone\BuildSearch.ps1 -Destination .\bin
powershell.exe -STA -NoProfile -File .\Source\Checks\Verify.ps1 -Exe .\bin\cliknwin.exe
```

[Checks](Source/Checks) · [Libraries & licenses](Source/Libraries) · [W11 Cursors © Jepri Creations](https://www.deviantart.com/jepricreations) · [Softbeam](Source/Softbeam/README.md) · [GitHub Issues](https://github.com/jabrailkhalil/clicknwin/issues)

---

[clickn.dev](https://clickn.dev/de/clicknwin/) · [@jabrailkhalil](https://github.com/jabrailkhalil)
