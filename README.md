# ReadingJourneyApi
## Lokal starten

.NET 10 mit aktuellem Sicherheitspatch verwenden. Im Verzeichnis API die Variablen aus [.env.example](.env.example) als Prozessumgebung setzen, beispielsweise in PowerShell über `$env:Mongo__Username`. ASP.NET Core liest keine .env-Datei automatisch. Bei Docker Compose per env_file oder environment übergeben. Keine echten Zugangsdaten einchecken.

| Variable | Inhalt |
| --- | --- |
| Mongo__Username, Mongo__Password | MongoDB-Konto mit Lese-, Schreib- und Indexrechten auf ReadingJourney |
| Mongo__AuthSource | Standard admin, bei Bedarf auf die Datenbank des Kontos ändern |
| Memgraph__Username, Memgraph__Password | Bolt-Zugang mit Rechten für User-Knoten, Indizes und Constraints |
| Auth__SigningKey | Einmalig erzeugter, geheimer Base64-Schlüssel mit mindestens 32 Zufallsbytes. Über Neustarts und Instanzen hinweg gleich halten. |

Beispiel für einen temporären Entwicklungsschlüssel in PowerShell 7

```powershell
$env:Auth__SigningKey = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
dotnet run --project ReadingJourneyApi
```

Der lokale Start verwendet http://localhost:5000. Angular auf http://localhost:4200 spricht über den vorhandenen /api-Proxy mit der API. Daher gibt es keine allgemeine CORS-Freigabe. Lokal localhost verwenden, damit Browser Secure-Cookies über die Loopback-Ausnahme akzeptieren. Falls ein Browser sie verwirft, Angular lokal per HTTPS starten.

MongoDB unter 192.168.178.125:27017 enthält credentials (Passwort-Hash, geschütztes TOTP-Geheimnis und zuletzt genutzter Zeitschritt), sessions und challenges. Die API erstellt eindeutige Indizes und TTL-Indizes beim Start. Memgraph nutzt bolt://192.168.178.143:7687. Die HTTP-Adresse http://192.168.178.143:7474/ ist als Referenz konfiguriert. GET /api/health/graph prüft nach erfolgreichem Login die Bolt-Verbindung. Memgraph verwaltet :User-Knoten mit id, name und normalisierter mail. Nur die id verknüpft das Profil mit MongoDB. Beim Start werden eindeutige Constraints und Indizes für id und mail angelegt. Beide Datenbanken müssen verfügbar sein. Bei einem Fehler beim Erstellen des Knotens werden die frisch angelegten Zugangsdaten wieder entfernt. Die getrennten Systeme bieten keine gemeinsame Transaktion.

## Erstes Konto anlegen

Einmalig Account__Name, Account__Mail und Account__Password (15 bis 256 Zeichen) setzen. Optional Account__TotpSecret mit einem zufällig generierten Base32-Geheimnis aus mindestens 20 Bytes setzen und im Authenticator hinterlegen. Dann ausführen

```powershell
dotnet run --project ReadingJourneyApi -- --create-user
```

Die Account-Variablen anschließend aus der Umgebung entfernen. Der Befehl erzeugt ausschließlich neue Konten. Benutzerpasswörter werden als Identity-Hash gespeichert, TOTP-Geheimnisse mit ASP.NET Core Data Protection geschützt. Das Schlüsselverzeichnis sichern und in Docker dauerhaft einbinden, für mehrere Instanzen gemeinsam nutzen und die Schlüssel im Ruhezustand schützen. Ohne diese Schlüssel sind vorhandene TOTP-Geheimnisse nicht mehr lesbar.

## Sitzungen

1. GET /api/auth/xsrf setzt ein HttpOnly-Antiforgery-Cookie und RJ-XSRF-TOKEN. Angular sendet den lesbaren Wert im Header X-RJ-XSRF-TOKEN bei allen POSTs.
2. POST /api/auth/check prüft die Sitzung. Ohne gültige Sitzung kommt 401. Interne Navigation löst keinen Check aus.
3. POST /api/auth/login erhält mail, password und rememberMe. Die Antwort enthält status authenticated und user oder status mfaRequired. Die Challenge läuft fünf Minuten und erlaubt fünf Versuche.
4. POST /api/auth/mfa/verify erhält code als sechsstelligen String. POST /api/auth/mfa/cancel verwirft nur die Challenge.
5. POST /api/auth/refresh rotiert den zufälligen Refresh-Token atomar. MongoDB enthält nur seinen SHA-256-Hash. JWTs gelten höchstens 15 Minuten. Jeder geschützte Request prüft zusätzlich die Sitzung. GET /api/users/me liefert das Profil.
6. POST /api/auth/logout löscht die Sitzung und Cookies. Ohne Remember Me gelten Sitzungscookies mit 30 Minuten Refresh-Inaktivität und 12 Stunden absolutem Limit. Mit Remember Me gelten 30 Tage bzw. 90 Tage. Browser können Sitzungscookies wiederherstellen.

## Betrieb und Tests

- `dotnet test` startet temporäre MongoDB-Instanzen über Mongo2Go. Für den Graphzugriff verwendet der Test einen isolierten Ersatz. Die Tests benötigen keine LAN-Zugänge.
- `dotnet list package --vulnerable --include-transitive` prüft die Paketabhängigkeiten. Die installierte .NET-Laufzeit separat aktuell halten.
- In Produktion HTTPS bis Kestrel konfigurieren. Die App lehnt unverschlüsseltes HTTP außerhalb der Entwicklung ab. Bei TLS-Terminierung vor Kestrel zunächst vertrauenswürdige Proxy-Adressen und Forwarded Headers explizit konfigurieren. Die IP-Limits gelten pro Instanz und aktuell pro direkter Gegenstelle.
- Für die Datenbankverbindungen sind die LAN-Vorgaben ohne TLS hinterlegt. In ungeschützten Netzen TLS mit Zertifikatsprüfung konfigurieren (Mongo__Tls und Memgraph__BoltUri).
- Die API-CSP gilt für API-Antworten. Die HTML-Seite benötigt weiterhin die Angular-CSP und beim Deployment einen eigenen frame-ancestors-Header. Android benötigt eine separate HTTPS-Origin-Konfiguration.

