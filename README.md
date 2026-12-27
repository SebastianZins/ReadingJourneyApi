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

Der lokale Start verwendet `http://localhost:5000`. In `Development` erlaubt CORS direkte Anfragen mit Cookies von der Angular-App unter `http://localhost:4200`. Beide Dienste über `localhost` öffnen, damit sie denselben Cookie-Host verwenden.

MongoDB unter 192.168.178.125:27017 enthält credentials (Passwort-Hash, Hash-Historie und Sicherheitskennung), mfaConfigs (geschütztes TOTP-Geheimnis und zuletzt genutzter Zeitschritt), sessions und mfaChallenges. Die API erstellt eindeutige Indizes und TTL-Indizes beim Start. Memgraph nutzt bolt://192.168.178.143:7687. Die HTTP-Adresse http://192.168.178.143:7474/ ist als Referenz konfiguriert. GET /api/v1/health/graph prüft nach erfolgreichem Login die Bolt-Verbindung. Memgraph verwaltet :User-Knoten mit id, name und normalisierter mail. Nur die id verknüpft das Profil mit MongoDB. Beim Start werden eindeutige Constraints und Indizes für id und mail angelegt. Beide Datenbanken müssen verfügbar sein. Bei einem Fehler beim Erstellen des Knotens werden die frisch angelegten Zugangsdaten wieder entfernt. Die getrennten Systeme bieten keine gemeinsame Transaktion.

## Erstes Konto anlegen

Über `/register` kann jeder Gast ein Konto ohne konfigurierte MFA anlegen. `POST /api/v1/auth/register` erwartet name, mail und password sowie den XSRF-Header. Der Aufruf liefert sowohl bei erfolgreicher Anlage als auch bei bereits verwendeter Mailadresse 204. Bestehende Konten bleiben unverändert. Die Anmeldung erfolgt separat. Die E-Mail-Adresse wird bisher nicht verifiziert.

Für die manuelle Einrichtung mit optionalem TOTP steht zusätzlich der CLI-Befehl zur Verfügung.

Einmalig Account__Name, Account__Mail und Account__Password (15 bis 256 Zeichen) setzen. Optional Account__TotpSecret mit einem zufällig generierten Base32-Geheimnis aus mindestens 20 Bytes setzen und im Authenticator hinterlegen. Dann ausführen

```powershell
dotnet run --project ReadingJourneyApi -- --create-user
```

Die Account-Variablen anschließend aus der Umgebung entfernen. Der Befehl erzeugt ausschließlich neue Konten. Benutzerpasswörter werden als Identity-Hash gespeichert, TOTP-Geheimnisse mit ASP.NET Core Data Protection geschützt. Das Schlüsselverzeichnis sichern und in Docker dauerhaft einbinden, für mehrere Instanzen gemeinsam nutzen und die Schlüssel im Ruhezustand schützen. Ohne diese Schlüssel sind vorhandene TOTP-Geheimnisse nicht mehr lesbar.

## Sitzungen

1. GET /api/v1/auth/xsrf setzt ein HttpOnly-Antiforgery-Cookie und RJ-XSRF-TOKEN. Angular sendet den lesbaren Wert im Header X-RJ-XSRF-TOKEN bei allen POSTs.
2. POST /api/v1/auth/check prüft die Sitzung. Ohne gültige Sitzung kommt 401. Interne Navigation löst keinen Check aus.
3. POST /api/v1/auth/login erhält mail, password und rememberMe. Die Antwort enthält status authenticated und user oder status mfaRequired. Die Challenge läuft fünf Minuten und erlaubt fünf Versuche.
4. POST /api/v1/auth/mfa/verify erhält code als sechsstelligen String. POST /api/v1/auth/mfa/cancel verwirft nur die Challenge.
5. POST /api/v1/auth/refresh rotiert den zufälligen Refresh-Token atomar. MongoDB enthält nur seinen SHA-256-Hash. JWTs gelten höchstens 15 Minuten. Jeder geschützte Request prüft zusätzlich die Sitzung. GET /api/v1/users/me liefert das Profil.
6. POST /api/v1/auth/logout löscht die Sitzung und Cookies. Ohne Remember Me gelten Sitzungscookies mit 30 Minuten Refresh-Inaktivität und 12 Stunden absolutem Limit. Mit Remember Me gelten 30 Tage bzw. 90 Tage. Browser können Sitzungscookies wiederherstellen.

## Betrieb und Tests

- `dotnet test` startet temporäre MongoDB-Instanzen über Mongo2Go. Für den Graphzugriff verwendet der Test einen isolierten Ersatz. Die Tests benötigen keine LAN-Zugänge.
- `dotnet list package --vulnerable --include-transitive` prüft die Paketabhängigkeiten. Die installierte .NET-Laufzeit separat aktuell halten.
- In Produktion HTTPS bis Kestrel konfigurieren. Die App lehnt unverschlüsseltes HTTP außerhalb der Entwicklung ab. Bei TLS-Terminierung vor Kestrel zunächst vertrauenswürdige Proxy-Adressen und Forwarded Headers explizit konfigurieren. Die IP-Limits gelten pro Instanz und aktuell pro direkter Gegenstelle.
- Für die Datenbankverbindungen sind die LAN-Vorgaben ohne TLS hinterlegt. In ungeschützten Netzen TLS mit Zertifikatsprüfung konfigurieren (Mongo__Tls und Memgraph__BoltUri).
- Die API-CSP gilt für API-Antworten. Die HTML-Seite benötigt weiterhin die Angular-CSP und beim Deployment einen eigenen frame-ancestors-Header. Android benötigt eine separate HTTPS-Origin-Konfiguration.

## Architektur und Umstieg auf v1

Program.cs lädt Startup.cs. Extensions konfigurieren Dienste und Sicherheitsregeln. Die Controller unter Controllers/V1 übersetzen HTTP in Service-Aufrufe und geben DTOs aus. Repositories kapseln die Persistenz. Database enthält Verbindungen, Schema-Initialisierung, Cypher-Builder und Transaktionen.

Alle fachlichen Zeitwerte sind UTC-Unix-Millisekunden. MongoDB verwendet zusätzlich purgeAt als BSON Date für TTL. Neue IDs sind UUIDv7, in MongoDB als _id vom Subtyp 4 und in Memgraph als id im D-Format. Nur Hard Delete. Bestehende Prototypdaten müssen getrennt migriert werden. Bei erkannten String-IDs in den vier aktuellen Mongo-Collections stoppt der Start. Keine automatische Konvertierung. Vor dem Umstieg beide Systeme sichern, alte Anmeldungen widerrufen, alte Cookies löschen und das Mapping von User-IDs und MFA-Daten prüfen.

POST /api/v1/auth/password erwartet currentPassword und newPassword sowie eine gültige Sitzung und XSRF. Bei Erfolg liefert die API 204 und widerruft die bisherigen Sitzungen. Password__HistoryCount legt die Zahl früherer Hashes fest (Standard 5). Die App bietet dafür noch kein Formular.

Memgraph koordiniert parallele Zugriffe im transaktionalen Betrieb. Der Executor öffnet pro Versuch eine Sitzung und eine Transaktion. Bei vorübergehenden Fehlern vor dem Commit oder explizit abgewiesenen Schreibkonflikten folgen maximal zwei Wiederholungen mit zufällig gestaffelter Pause. Bleibt der Konflikt bestehen, antwortet die API mit HTTP 503. Ein unklarer Commit wird nicht wiederholt. Bei einem konkurrierenden Erstimport wiederholt das LibraryRepository den MERGE einmal, falls Memgraph den Commit ausdrücklich wegen des Unique-Constraints auf LibraryItem.bookId abweist.

## Fehlerdiagnose

Die API schreibt über ILogger auf die Konsole und bei angehängtem Debugger in die Debug-Ausgabe. Bei HTTP-Fehlern den Antwortheader X-Trace-Id im Netzwerk-Tab mit der Trace-ID im Log abgleichen. Ausnahmen enthalten Typ und Stacktrace einschließlich innerer Ausnahmen. Die eigene Protokollierung lässt rohe Exception-Texte, Request-Inhalte, Querystrings und Cookie-Werte aus. Normale 4xx- und 5xx-Antworten ohne Ausnahme erhalten Status, Methode, Routenvorlage und Dauer.

POST /api/v1/auth/register ist anonym und benötigt XSRF. Bei unerwartetem 401 den laufenden API-Build prüfen. Ein älterer Stand hat unbekannte Routen über die Fallback-Policy mit 401 beantwortet. Mit gültigem XSRF liefert ein unbekannter Pfad jetzt 404. Ein 401 auf /api/v1/auth/check ohne aktive Sitzung ist erwartbar.

## Memgraph mit dem Fluent-Client abfragen

`GraphClient` ist über Dependency Injection verfügbar. Jede Abfrage startet mit `client.Cypher`. Die Methoden geben jeweils eine neue Abfrage zurück. Bei optionalen Filtern das Ergebnis wieder zuweisen.

```csharp
CypherQuery<IRecord> query = client
    .Cypher.Match("(u:User)-[rel:HAS_IN_LIBRARY]->(item:LibraryItem)")
    .Where("u.id = $userId")
    .WithParam("userId", userId);

var entry = await query
    .AndWhere("item.bookId = $bookId")
    .With("item, properties(rel) AS userData")
    .Return((item, userData) => Tuple.Create(item.As<LibraryItem>(), userData.As<HasInLibrary>()))
    .WithParams(new { bookId })
    .Limit(2)
    .SingleOrDefaultAsync(ct);

var total = await query.Return<long>("count(item)").SingleAsync(ct);
var progress = await query
    .Return("item.title AS title, rel.readPages AS pages",
        row => new { Title = row.Read<string>("title"), Pages = row.Read<int>("pages") })
    .OrderBy("pages DESC, title ASC")
    .ToListAsync(ct);
```

Die Lambda-Kurzform übernimmt ein bis drei Parameternamen als vorhandene Cypher-Aliase. Der Lambda-Rumpf läuft lokal. Für beliebig viele Spalten, Ausdrücke oder Aggregationen gibt es `Return("...", row => ...)`. Ohne Mapper liefert `Return("...")` die Treiber-Records. `Return<T>("...")` erwartet eine Spalte. `ResultsAsync` startet bei jedem Zugriff eine Ausführung, `ToListAsync(ct)` akzeptiert zusätzlich einen CancellationToken. `Build()` liefert den Befehl für Tests.

```csharp
await query.AndWhere("item.bookId = $bookId")
    .Set("rel.comment = $comment, rel.updatedAt = $now")
    .WithParams(new { bookId, comment, now })
    .ExecuteWithoutResultsAsync(ct);
```

Cypher-Fragmente stammen aus dem Code. Benutzereingaben mit `WithParam` oder `WithParams` binden und Sortierfelder über eine feste Auswahl zuordnen. `Raw` ergänzt freie Klauseln oder eine komplette Abfrage. Für `Raw` und `Call` gilt standardmäßig Schreibzugriff. Bei reinen Leseoperationen `write: false` angeben. Ergebnis-Mapper müssen wiederholbar sein, da sie bei einem Transaktionskonflikt erneut aufgerufen werden können.

### Datenmodell der Bibliothek

Listen verwenden das Hinzufügedatum der persönlichen Beziehung. Nur die Richtung wird über `orderAscending` gewählt (Standard aufsteigend). Bei Gleichstand entscheidet `item.bookId` aufsteigend.

`bookId` ist die eindeutige Anbieterkennung des gemeinsamen LibraryItem. Pro Nutzer und Buch wird eine HAS_IN_LIBRARY-Kante per MERGE angelegt oder wiederverwendet. MongoDB speichert mehrere Lesesitzungen pro Paar aus userId und bookId. Die UUID der Sitzung identifiziert die einzelne Sitzung.

Vor einem Update von alten Datenbeständen persönliche Felder auf Kanten übertragen und doppelte Bücher sowie doppelte Nutzer-Buch-Kanten prüfen. Der Initializer setzt einen Unique-Constraint auf LibraryItem.bookId. Es erfolgt keine automatische Datenmigration.
