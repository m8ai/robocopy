# UsbBackup

Kleines .NET-11-Programm (mit Oberfläche und als Konsolenversion), das das alte Skript `Backup_Skript_-_USB_Festplatten.bat`
ersetzt (`robocopy F:\ G:\ /MIR /XA:SH /R:6 /W:10`). Kopiert wird weiterhin mit robocopy,
vorher prüft das Programm aber einiges.

## Was das Programm zusätzlich macht

- **Prüft, ob die Laufwerke da sind**: Fehlt die Quelle oder das Ziel, bricht es ab.
- **Schützt vor einer leeren Quelle**: Bei `/MIR` würde sonst das komplette Backup gelöscht.
- **Optional: Markierungsdatei im Ziel**: Fehlt sie, bricht es ab. So landet das Backup nicht auf der falschen Platte.
- **Zeigt vorher eine Übersicht**: wie viele Dateien neu sind, wie viele GB kopiert werden und wie viele Dateien im Ziel gelöscht werden.
- **Fragt nach, bevor viel gelöscht wird** (Grenze einstellbar).
- **Schreibt eine Logdatei** pro Lauf in `logs\`.
- **Erklärt den robocopy-Exitcode** (0–7 = OK, ab 8 = Fehler).
- **Kann mehrere Jobs** nacheinander ausführen (z.B. Fotos und Dokumente).

## Projektaufbau

| Projekt              | Inhalt                                                  |
|----------------------|---------------------------------------------------------|
| `src/UsbBackup.Gui`  | Windows-Oberfläche (WinForms) → `UsbBackupGui.exe`       |
| `src/UsbBackup`      | Konsolenversion, z.B. für die Aufgabenplanung            |
| `src/UsbBackup.Core` | gemeinsame Logik (Konfiguration, Prüfungen, robocopy)    |

## Die Oberfläche

- Links: Liste der Backup-Jobs (Neu / Entfernen)
- Rechts: Quelle, Ziel (mit Ordnerauswahl), Markierungsdatei, Wiederholungen, Wartezeit, Optionen
- **Vorschau**: zeigt nur an, was kopiert und gelöscht würde
- **Testlauf (/L)**: robocopy simuliert den Lauf, es wird nichts verändert
- **Backup starten**: mit Sicherheitsabfrage; **Alle Jobs starten** führt alle nacheinander aus
- **Abbrechen** beendet robocopy sofort
- Die robocopy-Ausgabe erscheint live im unteren Fenster, Einstellungen werden in `backup.json` gespeichert

## Konfiguration

Alles steht in `backup.json` neben der `.exe`:

```jsonc
{
  "LogDirectory": "logs",
  "DeleteWarningThreshold": 50,
  "Jobs": [
    {
      "Name": "Fotos",
      "Source": "F:\\",
      "Target": "G:\\",
      "TargetMarkerFile": "",
      "Retries": 6,
      "WaitSeconds": 10,
      "ExcludeHiddenAndSystem": true,
      "ExtraOptions": []
    }
  ]
}
```

Tipp: Lege auf der USB-Platte eine leere Datei an, z.B. `G:\backup-ziel.txt`, und trage
`"TargetMarkerFile": "backup-ziel.txt"` ein.

## Bauen und starten (Windows, .NET 11 SDK)

```
dotnet run --project src\UsbBackup.Gui   # Oberfläche
dotnet run --project src\UsbBackup       # Konsole
```

GUI als einzelne `.exe` veröffentlichen (läuft ohne installiertes .NET):

```
dotnet publish src\UsbBackup.Gui -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
```

## Parameter

| Parameter         | Bedeutung                                                         |
|-------------------|-------------------------------------------------------------------|
| `--dry-run`       | Nur anzeigen, was robocopy tun würde (`/L`). Es wird nichts geändert. |
| `--yes`, `-y`     | Ohne Rückfragen, z.B. für die Windows-Aufgabenplanung. Bricht ab, wenn zu viel gelöscht würde. |
| `--no-pause`      | Am Ende nicht auf Tastendruck warten.                             |
| `--config <pfad>` | Andere Konfigurationsdatei verwenden.                             |
