### Datensicherung der eFinanzer-Anwendungsumgebung auf HVSRV29

### 1\. Sicherungskonzept

Die Datensicherung der Docker-basierten eFinanzer-Anwendungsumgebung erfolgt zweistufig. Zunächst werden auf HVSRV29 anwendungskonsistente Sicherungsdateien erzeugt. Anschließend werden diese durch Duplicati auf NAS03 abgeholt, verschlüsselt, komprimiert und versioniert gespeichert.

Auf HVSRV29 wird ausschließlich die jeweils letzte erfolgreich erstellte Sicherung vorgehalten. Die Verwaltung historischer Sicherungsstände erfolgt durch Duplicati.

### 2\. Sicherungsumfang

Folgende Daten und Konfigurationen werden gesichert:

* PostgreSQL-Datenbanken von eFinanzer und Keycloak einschließlich Datenbankrollen und globaler Objekte.

* Sämtliche Docker-Volumes, wobei die aktiven PostgreSQL-Datenvolumes durch logische Datenbank-Dumps gesichert werden. Neue Volumes müssen in `docker-volume-backup.sh` ergänzt werden.

* Vollständiges Docker-Compose-Projekt einschließlich `.env`-Datei.

* Docker-Container-, Netzwerk-, Volume- und Image-Definitionen einschließlich Image-Digests.

* Nginx- und Docker-Daemon-Konfiguration.

* ASP.NET Data Protection Keys.

* Skripte zur Datensicherung und Wiederherstellung.

### 3\. Zeitlicher Ablauf

| Zeitpunkt                   | System  | Tätigkeit                                                                 |
| --------------------------- | ------- | ------------------------------------------------------------------------- |
| Täglich 02:00 Uhr           | HVSRV29 | Erstellung der anwendungskonsistenten Sicherung                           |
| Täglich ca. 02:01–02:02 Uhr | HVSRV29 | Abschluss der Sicherung und Wiederherstellung der Anwendungsverfügbarkeit |
| Täglich 02:30 Uhr*          | NAS03   | Übernahme der Sicherungsdateien durch Duplicati                           |

Während der lokalen Sicherung werden die Anwendungscontainer kurzzeitig kontrolliert heruntergefahren. Die PostgreSQL-Instanzen bleiben in Betrieb.

Beim ersten Test betrug die Gesamtlaufzeit 69 Sekunden, die Unterbrechung des Reverse-Proxys etwa 45 Sekunden.

### 4\. Relevante Verzeichnisse auf HVSRV29

| Pfad                            | Inhalt bzw. Funktion                                              |
| ------------------------------- | ----------------------------------------------------------------- |
| /home/psetzer/efinanzer/        | Docker-Compose-Projekt und Anwendungskonfiguration                |
| /var/backups/docker/            | Letzte vollständige Sicherung                                     |
| /var/backups/docker/postgresql/ | PostgreSQL-Dumps                                                  |
| /var/backups/docker/config/     | Anwendungs- und Docker-Konfigurationen                            |
| /var/backups/docker/containers/ | Containerspezifische Dateien                                      |
| /var/backups/docker/volumes/    | Aktive Docker-Volumes außerhalb PostgreSQL                        |
| /var/backups/docker/legacy/     | Nicht mehr aktiv verwendete Docker-Volumes                        |
| /var/backups/docker-staging/    | Geschütztes temporäres Arbeitsverzeichnis                         |
| /var/lib/docker-backup/         | Statusinformationen zur automatischen Container-Wiederherstellung |

### 5\. Skripte

Alle Skripte befinden sich unter `/usr/local/sbin/`.

| Skript                      | Funktion                                                                              |
| --------------------------- | ------------------------------------------------------------------------------------- |
| docker-backup.sh            | Zentrale Steuerung, Container-Stopp und -Start, Integritätsprüfung und Bereitstellung |
| docker-postgresql-backup.sh | Erstellung und Validierung der PostgreSQL-Dumps                                       |
| docker-config-backup.sh     | Sicherung der Konfigurationen und containerspezifischen Dateien                       |
| docker-volume-backup.sh     | Konsistente Archivierung der Docker-Volumes                                           |
| docker-restore.sh           | Wiederherstellung einer Sicherung auf einem leeren Server                             |

Eine außerplanmäßige Sicherung kann manuell gestartet werden:

```bash
sudo systemctl start docker-backup.service
```

### 6\. Automatisierung und Protokollierung

Die zeitgesteuerte Ausführung erfolgt über folgende systemd-Komponenten unter `/etc/systemd/system/`:

* `docker-backup.timer` – täglicher Ausführungszeitpunkt.

* `docker-backup.service` – Ausführung der Sicherung.

* `docker-backup-recovery.service` – automatischer Wiederanlauf der Anwendungscontainer nach einer unterbrochenen Sicherung.

Die Ausführungsprotokolle können wie folgt eingesehen werden:

```bash
sudo journalctl -u docker-backup.service
```

Kann nach einer abgebrochenen Sicherung ein Container nicht wieder gestartet werden, sind alle weiteren Sicherungen blockiert. Nach Behebung der Ursache wird die Blockade wie folgt aufgehoben:

```bash
sudo /usr/local/sbin/docker-backup.sh --recover
```

### 7\. Sicherheit und Konsistenz

Neue Sicherungen werden zunächst in einem geschützten Arbeitsverzeichnis erstellt und mittels SHA-256-Prüfsummen validiert. Erst nach erfolgreichem Abschluss aller Sicherungsschritte wird der vorherige Sicherungsstand atomar ersetzt.

Der lokale Benutzer `duplicati` besitzt ausschließlich lesenden SFTP-Zugriff auf das Sicherungsverzeichnis. Die Authentifizierung erfolgt mittels eines dedizierten SSH-Schlüssels. Interaktive Anmeldung, Schreibzugriffe und Zugriffe außerhalb des Sicherungsverzeichnisses sind unterbunden.

### 8\. Implementierungsstatus

| Komponente                             | Status |
| -------------------------------------- | ------ |
| Lokale anwendungskonsistente Sicherung |        |
| Integritätsprüfung                     |        |
| Automatische tägliche Ausführung       |        |
| Sicherung durch Duplicati              |        |
| Wiederherstellungstest                 |        |

Die erste erfolgreiche Duplicati-Sicherung umfasste 93,34 MB Quelldaten bei einem Speicherverbrauch von lediglich 11,33 MB auf NAS03.

02:30 Uhr ist der vorgesehene Duplicati-Ausführungszeitpunkt. Die genaue Uhrzeit und die Aufbewahrungsrichtlinie in Duplicati wurden noch nicht abschließend verifiziert.

### 9\. Wiederherstellung

Die Wiederherstellung erfolgt mit `docker-restore.sh` auf einem Linux-Server ohne bestehende eFinanzer-Installation. Benötigt werden Docker mit Compose-Plugin, `jq` und die Duplicati-Passphrase.

1. Sicherung mit Duplicati nach `/root/restore` zurückspielen.

2. Skript aus der Sicherung entpacken und als `root` ausführen:

```bash
cd /root
tar -xf restore/config/backup-scripts.tar docker-restore.sh
./docker-restore.sh /root/restore
```

3. Anmeldung, Rollen, Belege mit Anhängen und ältere Logs in der Anwendung prüfen.

4. `/home/psetzer/efinanzer/docker-compose.override.yml` vor dem nächsten Deployment löschen, sonst bleiben die alten Images aktiv.

Das Skript kontrolliert die Prüfsummen, stellt Compose-Projekt, Volumes, Datenbanken und Data Protection Keys mit den gesicherten Image-Versionen wieder her und gleicht die Belegdateien mit der Datenbank ab. Besteht bereits eine Installation, bricht es ab.

**Neuer Server:** Sicherungsskripte (`config/backup-scripts.tar`), systemd-Units und den Benutzer `duplicati` wieder einrichten. Die beiden letzten sind nicht Teil der Sicherung.

**Test auf HVSRV29 (nur vor dem Produktivbetrieb):** Zuvor die Container mit `docker compose down` entfernen, Volumes und Projektverzeichnis an einen sicheren Ort kopieren und erst danach löschen. Die Volumes `app_pgdata` und `app_vl_data` müssen bestehen bleiben, da die Sicherung sie voraussetzt.

**Test auf einer separaten VM:** Die Anwendung greift über die fest hinterlegte Domain auf das produktive Keycloak zu. Das Skript daher zunächst mit `--no-start` ausführen, den ausgehenden Netzwerkverkehr sperren und die Domain im Browser und im Container `efinanzer` auf einen TLS-Proxy der VM umleiten (der Container muss dem Testzertifikat vertrauen). Danach die Anwendung mit `--start` starten. Die VM nach dem Test löschen.
