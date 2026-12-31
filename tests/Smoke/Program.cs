using Backupz.Models;
using Backupz.Services;

int failed = 0;
void Check(string name, bool ok, object? info = null)
{
    Console.WriteLine($"::{(ok ? "notice" : "error")} title={(ok ? "OK" : "FAIL")}::{name} {info}");
    if (!ok) failed++;
}
var root = Path.Combine(Path.GetTempPath(), "bz smoke " + Guid.NewGuid().ToString("N")[..6]);
string S(string p) => Path.Combine(root, "src", p.Replace('\\', Path.DirectorySeparatorChar));
string T(string p) => Path.Combine(root, "dst", p.Replace('\\', Path.DirectorySeparatorChar));
void W(string f, int n = 10) { Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllBytes(f, new byte[n]); }

W(S("a.txt"), 1000); W(S("x.tmp")); W(S(@"Temp\t.txt")); W(S(@"Bilder\Alt\1.jpg")); W(S(@"Bilder\2.jpg"), 500);
W(S(@"Sub\Alt\3.jpg")); W(S(".hidden")); File.SetAttributes(S(".hidden"), FileAttributes.Hidden);
W(S(@"$RECYCLE.BIN\r.bin")); 
// bereits im Ziel: Ausgeschlossenes muss bleiben, Überzähliges muss weg
W(T("a.txt"), 400); W(T("old.tmp")); W(T(@"Temp\keep.txt")); W(T(@"Bilder\Alt\keep.jpg")); W(T(".hidden"), 5);
W(T("extra.txt")); W(T(@"System Volume Information\v.bin")); W(T(@"Weg\e.txt"));

var p = new BackupProfile { Source = Path.Combine(root, "src"), Target = Path.Combine(root, "dst"), Retries = 0, WaitSeconds = 0,
    ExcludeHiddenAndSystem = true, ExcludeFolders = @"temp; Bilder\Alt\".Replace('\\', Path.DirectorySeparatorChar), ExcludeFiles = "*.tmp" };
var args2 = RobocopyCommand.BuildArguments(p, false, null);
Console.WriteLine(RobocopyCommand.ToCommandLine(args2));
var c = await SafetyCheck.RunAsync(p, null, default);
Check("Prüfung", c.IsOk && c.Warnings.Count == 0, string.Join("|", c.Errors.Concat(c.Warnings)));
Check("Quelle 3 Dateien", c.SourceFiles == 3, c.SourceFiles);
Check("2 zu löschen", c.FilesToDelete == 2, c.FilesToDelete);
Check("Platzbedarf 600+500+10", c.RequiredBytes == 1110, c.RequiredBytes);
Check("Freier Platz ermittelt", c.FreeBytes > 0, c.FreeBytes);

Check("genug Platz", SafetyCheck.SpaceWarning(5, 0, 5) is null);
Check("knapp", SafetyCheck.SpaceWarning(10, 6, 5)?.Contains("knapp") == true);
Check("zu wenig", SafetyCheck.SpaceWarning(10, 1, 5)?.Contains("Zu wenig") == true);
Check("unbekannt", SafetyCheck.SpaceWarning(10, 1, null) is null);
var bad = p.Clone(); bad.ExcludeFiles = $"Bilder{Path.DirectorySeparatorChar}*.jpg";
Check("Platzhalter im Pfad abgelehnt", !(await SafetyCheck.RunAsync(bad, null, default)).IsOk);
bad.ExcludeFiles = "*";
Check("alles ausgeschlossen abgelehnt", !(await SafetyCheck.RunAsync(bad, null, default)).IsOk);
bad.Mode = CopyMode.Copy;
Check("Kopieren: nichts zu tun", (await SafetyCheck.RunAsync(bad, null, default)).Warnings.Count == 1);

if (OperatingSystem.IsWindows())
{
    bad.ExcludeFolders = "/MOVE"; bad.ExcludeFiles = "";
    Check("/MOVE nicht als Parameter", !RobocopyCommand.BuildArguments(bad, false, null).Contains("/MOVE"));
    int code = await RobocopyRunner.RunAsync(args2, Console.WriteLine, default);
    Check("robocopy Exitcode < 8", code < 8, code);
    foreach (var f in new[] { "a.txt", @"Bilder\2.jpg", @"Sub\Alt\3.jpg", "old.tmp", @"Temp\keep.txt", @"Bilder\Alt\keep.jpg", ".hidden", @"System Volume Information\v.bin" })
        Check("vorhanden: " + f, File.Exists(T(f)));
    foreach (var f in new[] { "x.tmp", @"Temp\t.txt", @"Bilder\Alt\1.jpg", @"$RECYCLE.BIN\r.bin", "extra.txt", @"Weg\e.txt" })
        Check("nicht vorhanden: " + f, !File.Exists(T(f)));
    Check("versteckte Datei nicht kopiert", new FileInfo(T(".hidden")).Length == 5);
}
Directory.Delete(root, true);
return failed;
