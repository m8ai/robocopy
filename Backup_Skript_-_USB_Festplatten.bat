REM Backup der Fotos von LOKAL auf USB HDD mit ROBOCOPY
REM Alexander Mate - 26.08.2018


robocopy F:\ G:\ /MIR /XA:SH /R:6 /W:10
PAUSE


REM /MIR 	= Lauferk spiegeln
REM /XA:SH 	= Keine Systemdateien, keine versteckten Dateien
REM /R /W 	= Anzahl Wiederholungen, Wartezeit in s