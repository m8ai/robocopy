<img src="src/Backupz/Assets/backupz.png" width="96" align="right" />

# backupz - the robocopy gui

Kleines Windows-Programm (WPF, .NET 11), mit dem robocopy-Befehle über eine
Oberfläche eingestellt, als **Backup-Profile** gespeichert und ausgeführt werden –
z.B. um Daten auf externe Festplatten zu sichern.

Ersetzt das alte Skript `Backup_Skript_-_USB_Festplatten.bat`
(`robocopy F:\ G:\ /MIR /XA:SH /R:6 /W:10`).

## Starten

Voraussetzung: .NET 11 SDK.

```
dotnet run --project src\Backupz
```

Als einzelne `.exe` (benötigt die .NET 11 Desktop Runtime):

```
dotnet publish src\Backupz -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Die Datei liegt dann unter `publish\backupz.exe`.

## Release

Bei jedem Push baut GitHub Actions (`.github/workflows/release.yml`) die EXE mit .NET 11
(framework-dependent, ca. 200 KB – benötigt die .NET 11 Desktop Runtime).
Gibt es zur `<Version>` aus `src/Backupz/Backupz.csproj` noch kein Release, wird
automatisch eines (`v<Version>`) mit `backupz.exe` erstellt. Für eine neue Version die
Nummer im Projekt erhöhen und pushen.

## Funktionen

**Profile** (linke Seite): anlegen, duplizieren, löschen. Jedes Profil zeigt, wann es
zuletzt lief und mit welchem Ergebnis.

**Einstellungen pro Profil**

| Einstellung        | robocopy-Parameter                      |
|--------------------|-----------------------------------------|
| Quelle / Ziel      | Ordner oder Laufwerk, mit Ordnerauswahl |
| Modus Spiegeln     | `/MIR` (löscht im Ziel, was in der Quelle fehlt) |
| Modus Kopieren     | `/E` (löscht nichts)                    |
| Modus Verschieben  | `/E /MOVE` (löscht in der Quelle)        |
| Wiederholungen     | `/R:n`                                  |
| Wartezeit          | `/W:n`                                  |
| Multithreading     | `/MT:n`                                 |
| Ordner auslassen   | `/XD` – Namen, Muster oder Pfade ab der Quelle, mit `;` getrennt |
| Dateien auslassen  | `/XF` – z.B. `*.tmp; Thumbs.db`         |
| Versteckte und Systemdateien auslassen | `/XA:SH`            |
| Logdatei           | `/UNILOG+:<Ordner>\<Profil>_<Datum>.log /TEE` |

`System Volume Information` und `$RECYCLE.BIN` werden immer ausgelassen. Was per `/XD`
oder `/XF` ausgeschlossen ist, wird beim Spiegeln auch im Ziel nicht gelöscht: Schon
gesicherte Dateien bleiben dort liegen.

Zusätzlich setzt das Programm immer `/NP` (keine Prozentanzeige, damit die Ausgabe im
Fenster lesbar bleibt). Der fertige Befehl wird live angezeigt und kann kopiert werden.

**Ausführen**

- **Backup starten**: Prüfung, dann Bestätigungsdialog mit Befehl und Zusammenfassung.
- **Testlauf (/L)**: robocopy zeigt nur an, was passieren würde.
- **Abbrechen**: beendet robocopy sofort.
- Die robocopy-Ausgabe erscheint live im unteren Bereich (Strg+C kopiert sie).
- Der Exitcode wird übersetzt (0–7 = OK, ab 8 = Fehler).

**Sicherheitsprüfungen vor jedem Lauf**

- Quelle vorhanden? Ziellaufwerk angeschlossen?
- Quelle und Ziel nicht identisch und nicht ineinander verschachtelt
- Quelle leer → beim Spiegeln wird **abgebrochen** (sonst würde das Backup gelöscht)
- Beim Spiegeln: Anzahl der Dateien, die im Ziel gelöscht werden; ab 50 deutliche Warnung
- Freier Platz im Ziel: Warnung, wenn er für neue und größer gewordene Dateien nicht reicht.
  Beim Kopieren/Verschieben wird dafür nur gezählt, wenn der Platz knapp werden könnte.
- Beim Verschieben: Hinweis, dass in der Quelle gelöscht wird

## Speicherorte

- Profile: `backupz-profiles.json` im selben Ordner wie `backupz.exe`
- Logs (Standard): Unterordner `logs` neben `backupz.exe` (pro Profil änderbar)

backupz ist damit komplett portabel, z.B. auf einem USB-Stick. Die EXE muss in einem Ordner liegen, in den sie schreiben darf (also z.B. nicht unter
`C:\Programme`). Gibt es neben der EXE noch keine Profildatei, werden Profile älterer
Versionen aus `%APPDATA%` übernommen (dort bleiben sie unverändert liegen).
Eine beschädigte Profildatei wird als `backupz-profiles.json.defekt-<Datum>` gesichert.

## Projektaufbau

```
src/Backupz/
  Assets/backupz.ico/.png       App-Logo (erzeugt mit tools/make_icon.py)
  App.xaml, MainWindow.xaml     Oberfläche
  ViewModels/MainViewModel.cs   Logik der Oberfläche (Profile, Start, Ausgabe)
  Models/BackupProfile.cs       ein Profil
  Services/RobocopyCommand.cs   baut die robocopy-Parameter, übersetzt Exitcodes
  Services/RobocopyRunner.cs    startet robocopy und liest die Ausgabe
  Services/SafetyCheck.cs       Prüfungen vor dem Start
  Services/ExclusionFilter.cs   Ausschlüsse (/XA, /XD, /XF)
  Services/DiskSpace.cs         freier Platz auf dem Laufwerk
  Services/ProfileStore.cs      Laden/Speichern der Profile (backupz-profiles.json)
```
