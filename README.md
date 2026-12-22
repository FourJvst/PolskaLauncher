# ZERO CLIENT

Automatische Releases werden bei relevanten Pushes auf `main` erzeugt.

## Neue ZERO CLIENT Features

- RAM-Auswahl pro Profil/Instanz mit einem empfohlenen Standard von 4 GB.
- Server-Favoriten mit Statusprüfung und direktem Beitritt über das aktive Profil.
- Profile als ZIP exportieren und importieren; Spielwelten werden nur auf Wunsch geteilt.
- Automatische, begrenzte Sicherungspunkte für Mods und Einstellungen mit Profil-Rollback.
- Spielzeit je Profil erfassen und in der Launcher-Übersicht anzeigen.
- Modrinth-Mods auf verfügbare Updates und Minecraft-/Loader-Kompatibilität prüfen; Downloads mit Fortschritt und Geschwindigkeit anzeigen.
- Zuletzt gestartete Profile in der Profilübersicht nach vorne sortieren.
- Launcher beim Minecraft-Start optional minimieren.
- Aktuelle Release-Änderungen direkt im Info-Bereich des Launchers lesen.

- ZERO CLIENT-Branding in Launcher-Oberfläche, Fenstername, Statusmeldungen und Assets.
- Drei Launcher-Farbschemata, eigenes Hintergrundbild und wählbare Startanimation.
- Automatische Windows-Startup-Option sowie Vollbild-/Normalmodus.
- Ingame-Freundeschat mit Online-Status und Server-Beitritt für bestätigte Freunde.
- Favoriten, ungelesene Nachrichten, Benachrichtigungs-Pop-ups, Gruppenchat und Gruppen-Partys im Spiel.
- Minecraft-Konto-Achievements für Spielzeit, Freunde, Nachrichten, Gruppen und Partys.
- Lokale Crash-Hilfe, die den letzten Crash-Report oder das Spiel-Log nach Mod-Hinweisen durchsucht.
- Fabric-Ingame-Funktionen mit Screenshot-Galerie, Koordinaten-Kopieren,
  HUD-Anordnung, Spielzeit-Anzeige und Resource-Pack-Schnellzugriff.
- Mod-, Profil-, Skin- und Modrinth-Verwaltung mit bestehenden Launcher-Funktionen.
- Clientseitige Cosmetics, Emotes und Cape-Unterstützung für Minecraft 26.3.
- Screenshot-Funktion mit Kopieren-in-Zwischenablage-Ablauf.
- Automatische semantische Versionsbestimmung und GitHub-Release-Erstellung.
- Discord-Release-Benachrichtigungen über GitHub Actions.

## Discord-Update-Benachrichtigungen

GitHub veröffentlicht in `.github/workflows/discord-release.yml` eine Discord-Nachricht,
sobald ein GitHub-Release veröffentlicht wird.

1. Erstelle in Discord einen Kanal-Webhook.
2. Öffne das GitHub-Repository → **Settings** → **Secrets and variables** → **Actions**.
3. Lege das Repository-Secret `DISCORD_WEBHOOK_URL` an.
4. Trage als Wert die Discord-Webhook-URL ein.
5. Veröffentliche ein neues GitHub-Release. Die Workflow-Action sendet dann automatisch eine Embed-Nachricht.

Die Webhook-URL darf nicht in Dateien, Commits, Issues oder Release-Beschreibungen
stehen. Wenn eine Webhook-URL bereits öffentlich geteilt wurde, muss sie in Discord
gelöscht und neu erstellt werden.

ZERO CLIENT ist ein moderner Windows-Desktop-Launcher für Minecraft Java
Edition auf Basis von CmlLib.Core.

Die Spielansicht bietet eine dunkle Navigation mit leuchtenden Akzenten,
eine gestaltete Startfläche und Schnellzugriffe auf Profile, Mods und Skins. Das aktive Profil wird mit
Minecraft-Version und Mod-Loader angezeigt. Während der Spielvorbereitung
animiert sich die Startschaltfläche; der Laufbalken zeigt Aktivität, keinen
geschätzten Fortschritt.
Das Startbild, die Farbschemata und die Einblendanimation lassen sich in den
Einstellungen anpassen. Farbschemata und Startanimation werden nach einem
Neustart angewendet; ein eigenes Hintergrundbild wird sofort übernommen.
Beim Öffnen blendet sich der Launcher standardmäßig sanft ein, sofern Windows-
Oberflächeneffekte aktiviert sind.
Das Design orientiert sich an einer HTML-Vorlage; simulierte Funktionen und
Beispieldaten aus der Vorlage werden nicht als echte Launcher-Funktionen angezeigt.
Beim Vergrößern oder Maximieren nutzt die Ansicht den verfügbaren Platz;
Startknopf und Skinmodell bleiben dabei in einer gut bedienbaren Größe.

## Funktionen

- Offizielle Minecraft-Release-Versionen in getrennten Profilen starten.
- Nach der Microsoft-Anmeldung den Kopf des aktiven Minecraft-Skins neben dem
  Spielernamen anzeigen. Für den Profilabruf wird der Minecraft-Zugriffstoken
  nur an `api.minecraftservices.com` gesendet; das Skin-Bild kommt von
  `textures.minecraft.net`. Ist kein aktiver Skin abrufbar oder das Laden
  fehlgeschlagen, erscheint ein Hinweis am Kontoknopf.
- Vanilla-, Fabric-, Forge- und NeoForge-Profile anlegen. Der jeweilige
  Loader wird beim Start für die ausgewählte Minecraft-Version installiert.
- Server-Favoriten speichern, den Minecraft-Serverstatus abfragen und direkt
  mit dem aktiven Profil beitreten. Favoriten werden lokal in der Profildatei
  gespeichert; die Statusabfrage erfolgt erst nach Auswahl von „Status prüfen“.
- Profile als ZIP-Paket exportieren oder importieren. Launcher-Caches,
  Kontodateien, Multiplayer-Serverlisten und Spielwelten werden standardmäßig nicht geteilt;
  beim Export kann das Einschließen der Welten ausdrücklich gewählt werden.
- Vor Spielstarts und Änderungen an Mods, Ressourcenpaketen oder Shadern
  erstellt ZERO CLIENT bei Bedarf einen Sicherungspunkt. Bis zu fünf
  Sicherungspunkte enthalten Mods, Konfigurationen, Ressourcen,
  Shader und Profilversion, aber keine Spielwelten. Im Profilbereich lässt
  sich ein Stand wiederherstellen; vorher wird der aktuelle Stand gesichert.
- Spielzeit wird lokal pro Profil beim Beenden des Minecraft-Prozesses
  gespeichert und in der Profilübersicht angezeigt. Zusätzlich erfasst der
  verifizierte ZERO CLIENT-Dienst Spielzeit und Social-Aktivität pro
  Minecraft-Konto für die Ingame-Achievements.
- Lokale `.jar`-Mods einem einzelnen Profil hinzufügen, daraus entfernen oder
  den Mods-Ordner öffnen. In der Mod-Liste können sie für den nächsten Start
  aktiviert und deaktiviert werden; deaktivierte Dateien erhalten die Endung
  `.jar.disabled`. Während ein über den Launcher gestartetes Spiel des
  Profils läuft, ist das Umschalten gesperrt. Andere Mods können von einer
  deaktivierten Mod abhängen und dadurch nicht mehr funktionieren.
- Beim Erstellen neuer und beim Spielstart bestehender kompatibler Fabric-, Forge- und NeoForge-Profile
  automatisch stabile Modrinth-Versionen von „Command Keys“ und „UCUtils“ samt
  erforderlichen Abhängigkeiten installiert. Downloads werden per SHA-512
  geprüft; UCUtils ist nur für unterstützte Fabric-Versionen verfügbar.
  Vanilla und Kombinationen ohne stabile Version bleiben unverändert.
  Bereits vorhandene, für das Profil passende stabile Modrinth-Versionen
  werden weiterverwendet. Unbekannte oder nicht passende vorhandene Versionen
  werden nicht überschrieben oder dupliziert; der Start wird mit einem Hinweis
  abgebrochen.   Bei Verbindungs- oder Downloadfehlern wird die Profilerstellung abgebrochen
  beziehungsweise das Spiel nicht gestartet.
  Modrinth-Metadaten können nicht alle Versionsanforderungen und Konflikte
  zwischen Mods garantieren.
- Für Fabric-Profile mit Minecraft 26.3 werden ModMenu Badges Lib, Mod Menu und
  benötigte Abhängigkeiten ebenfalls beim Erstellen oder nächsten Start
  automatisch installiert. Ist keine passende stabile Version verfügbar, wird
  das Erstellen beziehungsweise der Start mit einem Hinweis abgebrochen.
  Andere Loader und Versionen bleiben davon unberührt.
- Command Keys, UCUtils, ModMenu Badges Lib, ihre jeweils benötigten Abhängigkeiten sowie die
  für Minecraft 26.3 mit Fabric, Forge oder NeoForge erforderliche Launcher-Mod
  sind als Pflicht-Mods geschützt.
  Manuell deaktivierte Pflicht-Mods müssen vor dem Start wieder aktiviert
  werden; sie werden nicht doppelt installiert.
- Für Minecraft 26.3 mit Fabric, Forge oder NeoForge öffnet `F8` das ZeroClient-Menü;
  im Pause-Menü gibt es ebenfalls einen ZeroClient-Button. Zoom (Taste C halten)
  und FPS Display steuern die vorhandenen Launcher-Funktionen. Unter
  „Settings → Advanced client options“ sind weiterhin Zoom, Smooth Chat,
  Hurtcam, FPS-Anzeige, ein farbwechselnder Blockrand und ein persönlicher
  Nametag einstellbar.
  Hurtcam und Blockrand sind zunächst aus, Zoom und FPS-Anzeige an.
  Der Zoom fährt sanft hinein und heraus; neue Chatnachrichten werden sanft
  eingeblendet. Smooth Chat ist zunächst an und kann im Modmenü ausgeschaltet werden.
  Im Fabric-Modmenü zeigt die Launcher-Mod zusätzlich das Badge „Mein Badge“.
  Der Nametag ist nur lokal am eigenen Charakter in der Drittperson sichtbar;
  andere Spieler sehen ihn nicht. Der Adler 🦅 wird unterstützt, weitere Emojis
  hängen von den verfügbaren Minecraft-Schriftarten ab. Änderungen werden über
  „Speichern“ profilbezogen gesichert; „Abbrechen“ verwirft sie.
- Der Ingame-Freundeschat zeigt bestätigte Freunde, ausstehende Anfragen,
  Online-Status, Favoriten und ungelesene Direktnachrichten. Neue Anfragen und
  Nachrichten erscheinen als Pop-up; der Nachrichtenton lässt sich in den
  ZeroClient-Einstellungen ausschalten. Gruppenchat und Party-Beitritt sind
  auf bestätigte Freunde und Gruppenmitglieder beschränkt. Eine Party kann
  erstellt werden, während der Host auf einem Multiplayer-Server ist; der
  Beitrittslink läuft nach kurzer Zeit ab. Social-Nachrichten werden nach
  30 Tagen entfernt.
- „Achievements“ im Ingame-Schnellmenü zeigt kontogebundene Meilensteine für
  Spielzeit, Freunde, gesendete Nachrichten, erstellte Gruppen und Partys.
  Fortschritt wird serverseitig anhand der über Mojang verifizierten
  Minecraft-Identität erfasst und kann nach einer Anmeldung erneut abgerufen
  werden.
- Unter „Mods & Add-ons → Modrinth durchsuchen“ Mods nach Name suchen und
  installieren. Die Suche filtert nach Minecraft-Version und Loader des
  aktiven Profils und zeigt Bilder, Beschreibungen, Autoren und Downloadzahlen.
  Mod-Bilder werden von `cdn.modrinth.com` geladen; falls ein Bild fehlt oder
  nicht geladen werden kann, erscheint stattdessen ein Platzhalter.
  Vor dem Download werden eine stabile passende Version
  und ihre erforderlichen Abhängigkeiten geprüft und angezeigt. Dateien
  werden per SHA-512 geprüft und nur nach Bestätigung installiert; während
  des Downloads zeigt der Launcher Fortschritt und Geschwindigkeit in MB/s an.
  Vorhandene abweichende Dateien werden dabei nicht überschrieben.
  „Updates & Kompatibilität prüfen“ erkennt installierte Modrinth-Dateien über
  ihren SHA-512-Hash und vergleicht Minecraft-Version, Loader und neueste
  stabile Version. Nicht auf Modrinth erkannte Mods werden als ungeprüft
  ausgewiesen. Verfügbare Updates werden nur angezeigt, nicht automatisch
  installiert. Nach Bestätigung werden nur Hashes an Modrinth gesendet;
  Dateien und Kontodaten werden nicht übertragen. Abhängigkeiten und Konflikte
  zwischen Mods werden nicht bewertet.
- Unter „Packs & Shader“ Ressourcenpakete und Shader auf Modrinth suchen.
  Die Suche filtert nach der Minecraft-Version des aktiven Profils und zeigt
  Bilder, Beschreibungen, Autoren und Downloadzahlen. Nach Bestätigung wird
  eine stabile ZIP-Version (maximal 512 MB) mit SHA-512-Prüfung in den
  profilbezogenen Ordner `resourcepacks` bzw. `shaderpacks` installiert.
  Während des Downloads zeigt der Launcher Fortschritt und Geschwindigkeit
  in MB/s an.
  Vorhandene abweichende Dateien werden nicht überschrieben. Auf benötigte
  Abhängigkeiten wird hingewiesen; sie werden nicht automatisch installiert.
  Shader benötigen zusätzlich eine passende Shader-Mod wie Iris oder OptiFine;
  deren Vorhandensein und Kompatibilität werden nicht überprüft. Packs müssen
  anschließend im Spiel aktiviert werden. Andere Versionen und Konflikte
  werden nicht automatisch erkannt.
- Ein Performance-Preset für Fabric, Forge oder NeoForge aus kompatiblen
  Modrinth-Releases zusammenstellen. Erforderliche Abhängigkeiten werden
  aufgelöst, Downloads per SHA-512 geprüft und erst nach Bestätigung
  installiert. CurseForge wird derzeit nicht als Download-Quelle verwendet.
- PNG-Skins in den Formaten 64×64 oder 64×32 Pixel als drehbares 3D-Modell
  mit Steve- oder Alex-Armen ansehen. Erfolgreich hochgeladene Skins werden
  zusammen mit ihrem Modell lokal unter `%LOCALAPPDATA%\MinecraftClient\Skins`
  gespeichert und können erneut ausgewählt werden. „Skin verwenden“ lädt
  den ausgewählten Skin nach Bestätigung über die Minecraft-API auf das
  angemeldete Konto hoch. Die Auswahl allein ändert den Konto-Skin nicht.
  Kennwort und Zugriffstoken werden nicht auf dem Datenträger gespeichert.
- Profile und Spielordner getrennt unter
  `%LOCALAPPDATA%\MinecraftClient\` speichern.
- In den Einstellungen optional eine separate Minecraft-Konsole aktivieren.
  Sie öffnet sich beim nächsten Spielstart und zeigt Standardausgabe und
  Fehlerausgabe des Spiels und seiner Mods. Die Ausgabe bleibt im Arbeitsspeicher
  und wird nicht vom Launcher gespeichert. Das Fenster kann geschlossen werden,
  ohne das Spiel zu beenden; der Launcher muss währenddessen geöffnet bleiben.
- Unter „Einstellungen → Discord-Aktivität“ optional Discord Rich Presence
  einschalten. Die Funktion ist standardmäßig aus. Sie zeigt den geöffneten
  Launcher oder ein darüber gestartetes Minecraft mit Version und Laufzeit.
  Profilnamen und Spielernamen werden nicht übermittelt.
  Das Discord-Logo wird über die Discord-CDN-URL des Art Assets `polen`
  bereitgestellt. Wird das Asset ersetzt, muss seine URL angepasst werden.
  Dafür müssen Discord als Desktop-App und der Launcher geöffnet bleiben;
  in Discord muss außerdem die Anzeige der aktuellen Aktivität erlaubt sein.
  Beim Beenden des Spiels wechselt die Anzeige zum Launcher zurück; beim
  Ausschalten wird sie entfernt. Wird Discord später gestartet oder neu
  gestartet, versucht der Launcher die Verbindung erneut.
  Falls Discord nicht antwortet, Discord vollständig über das Symbol neben
  der Uhr beenden und die Desktop-App erneut starten. Der Verbindungsstatus
  erscheint direkt in den Launcher-Einstellungen.
- Zusätzlich kann dort „Server auf Discord anzeigen“ eingeschaltet werden.
  Die Freigabe ist standardmäßig aus und gilt nach dem nächsten Start eines
  26.3-Profils mit Fabric, Forge oder NeoForge. Bei einem Mehrspieler-Server wird der gespeicherte
  Servername angezeigt, andernfalls die Serveradresse, auch eine private
  Adresse. Andere Discord-Nutzer können diese Information sehen.
  Beim Verlassen des Servers oder Abschalten der Freigabe wird sie entfernt.
  Einzelspieler und andere Versionen oder Vanilla zeigen keinen Server an.
  Die Launcher-Mod übermittelt den Status nur bei aktivierter Freigabe über
  eine lokale, pro Spielstart zufällig geschützte und beidseitig
  authentifizierte Verbindung an den Launcher.

Spielausgaben können persönliche Informationen enthalten. Prüfe sie, bevor du
sie kopierst oder weitergibst.

Der Produktname und die Verknüpfung heißen ZERO CLIENT. Der bisherige
Profil- und Instanzordner bleibt absichtlich unverändert, damit vorhandene
Profile und Spielstände erhalten bleiben.

## Spieler-Badges (in Entwicklung)

Der Launcher verwendet den unter `https://polska-badge-server.onrender.com/`
erreichbaren Render-Dienst. Ältere Launcher-Versionen nutzen weiterhin den
Cloudflare-Dienst unter `https://polskalauncher-presence.fourjusttwitch.workers.dev/`.
Für den geplanten Umzug muss der Betreiber den aktuellen `presence-worker.js`
mit dem `PRESENCE`-Durable-Object-Binding aus `presence-wrangler.jsonc` selbst
veröffentlichen; lokale Änderungen werden nicht automatisch veröffentlicht.

Beim Start eines unterstützten Profils prüft der Dienst das Minecraft-Konto über
den Mojang-Sessionserver und speichert dessen UUID dauerhaft als registriert.
Der Minecraft-Zugriffstoken wird ausschließlich an Mojang, nicht an den Worker
übermittelt. Für Badge-Abfragen übermittelt der Launcher die UUIDs sichtbarer
Spieler an den Badge-Dienst. Die Registrierung erfolgt automatisch; eine Löschung
wird nicht per Launcher angeboten und muss derzeit vom Betreiber vorgenommen
werden. Der Konto-Nachweis bestätigt
nicht, dass tatsächlich ein unveränderter ZERO CLIENT verwendet wird.
Der Betreiber muss Nutzer über diese Datenverarbeitung informieren und vor
öffentlichem Betrieb Zugriffsbeschränkungen, Rate-Limits, Datenschutz und
Kosten prüfen. Die Kontoprüfung wurde bisher nur simuliert getestet.
Die Mojang-Kontoprüfung kann einen gleichzeitig stattfindenden Serverbeitritt
desselben Kontos stören.
Der lokale Worker-Test benötigt Node.js und läuft mit
`node presence-worker.test.mjs` im Verzeichnis `MinecraftClient`.

Für Fabric-, Forge- und NeoForge-Profile mit Minecraft 26.3 installiert der
Launcher beim Start die passende verpflichtende `polskalauncher-required.jar`
erneut, falls sie fehlt. Vanilla bleibt unverändert. Die
Mod zeigt lokal einen Adler und den Schriftzug POLSKA für durch die lokale
Launcher-Bridge als registriert bestätigte Spieler mit sichtbarem Namensschild
und für den eigenen registrierten Charakter in der Drittperson. Das Badge
bleibt auch dann sichtbar, wenn ein registrierter Spieler inzwischen einen
anderen Launcher verwendet. Unsichtbare
Spieler und vom Server versteckte Namensschilder werden nicht zusätzlich
sichtbar gemacht. Die Bridge benötigt `ZERO CLIENT_BADGE_PORT` und
`ZERO CLIENT_BADGE_TOKEN` (32 Byte als Hex); ohne erreichbare Bridge
erscheint nach Ablauf des 30-sekündigen Caches kein POLSKA-Badge. Bei einem
Fehler wird Minecraft nach einem Hinweis ohne Spieler-Badges gestartet. Eine
abgelaufene Verbindung lässt sich durch einen Neustart des Spiels erneuern.
Über „Einstellungen → Badge-Code einlösen“ kann das angemeldete
Minecraft-Konto zusätzlich das vergrößerte dunkelblaue Farbverlauf-`UNC`- oder
`PolskaAdmin`-Badge erhalten.
Pro registriertem Spieler wird nur ein Badge angezeigt: ohne eingelösten Code
`POLSKA`, mit UNC-Code `UNC` und mit Admin-Code `PolskaAdmin`. Falls beide
Sondercodes eingelöst wurden, hat `PolskaAdmin` Vorrang.
Minecraft muss dafür geschlossen sein. Die Zuordnung wird dauerhaft beim Dienst
gespeichert und ist für Launcher-Nutzer mit dieser Version sichtbar. Der Code
wird nicht lokal gespeichert. Das `PolskaAdmin`-Badge verleiht keine Rechte;
ein modifizierter Client kann die Anzeige selbst verändern. Bereits veröffentlichte
ältere Launcher können weiterhin ihren rein lokalen Admin-Schriftzug anzeigen,
übermitteln ihn jedoch nicht an andere Spieler. Andere Profile bleiben unverändert.
Eine abweichende Datei mit demselben Namen wird nicht überschrieben; der Start
wird stattdessen mit einem Hinweis abgebrochen.

Für die Code-Einlösung muss der Betreiber vorab zwei unterschiedliche,
zufällige Codes mit jeweils 32–128 Zeichen aus Buchstaben, Ziffern, `-` oder
`_` als Render-Secrets `UNC_BADGE_CODE` und `ADMIN_BADGE_CODE` setzen.
Keine Codes in Quelltext, Chat, Screenshots oder Versionsverwaltung einfügen.
Wer einen Code kennt, kann das zugehörige Badge ebenfalls einlösen. Der Dienst
begrenzt Einlöseversuche pro Minecraft-Konto, ersetzt aber keine zusätzlichen
zusätzliche Zugriffsbeschränkungen des Dienstes.

### Umzug des Badge-Dienstes

Für den geplanten Umzug nach Render/Supabase enthält der Worker einen
standardmäßig deaktivierten Migrationsexport und `badge-migrate.mjs` das
Übertragungswerkzeug. Die Quelle bleibt unverändert, solange der Betreiber den
angepassten Worker nicht selbst veröffentlicht und kein eigenes, zufälliges
`MIGRATION_SECRET` als Cloudflare-Secret eingerichtet hat. Dieses Geheimnis
muss sich von beiden Badge-Codes unterscheiden und darf niemals im Chat oder
Quelltext stehen.

Der Export pausiert die Registrierung und Code-Einlösung während der
Übertragung; bestehende Daten werden nicht gelöscht. Beim Fehlschlag versucht
das Werkzeug, die Quelle wieder freizugeben. Nach erfolgreicher Übertragung
bleibt die Registrierung in der alten Quelle gesperrt. Ältere Launcher benötigen
daher ein Update, um den neuen Dienst zu nutzen. Mit dem Argument `--check`
lassen sich Quelle, Ziel und Schlüssel vor der Übertragung prüfen, ohne Daten
zu übertragen oder die Quelle zu sperren.

Das neue Backend befindet sich in `badge-server`. Es benötigt `DATABASE_URL`,
`UNC_BADGE_CODE`, `ADMIN_BADGE_CODE` und während der Migration das separate
`MIGRATION_SECRET` als Umgebungsgeheimnisse. Die Datenbankverbindung muss TLS
mit Zertifikatsprüfung unterstützen; für Supabase ist das CA-Zertifikat aus
den Datenbankeinstellungen als `DATABASE_CA_CERT` zu hinterlegen. Die Tabellen
liegen im nicht für die Data API freizugebenden Schema `polska_badges`; dessen
Zugriffsrechte und RLS müssen vor der Nutzung live geprüft werden. Der Import
ist additiv und löscht keine vorhandenen Zuordnungen. Nach einem unterbrochenen
Umzug kann der Betreiber die
Quelle mit `node badge-migrate.mjs https://NAME.onrender.com --unfreeze` und
dem weiterhin gesetzten `MIGRATION_SECRET` wieder freigeben. Dieses Geheimnis
nach Abschluss auf beiden Diensten entfernen. Der neue Dienst und seine
Datenbankverbindung wurden mit synthetischen Testdaten und einem echten
Minecraft-Konto geprüft; ein Mehrspieler-Test steht noch aus.

Vor dem .NET-Build müssen die drei Mod-Pakete erstellt werden. Hierfür werden
Java 25 und Gradle-Abhängigkeiten benötigt:

```powershell
cd .\MinecraftClient\RequiredFabricMod
.\gradlew.bat build
.\gradlew.bat -p ..\RequiredForgeMod build
.\gradlew.bat -p ..\RequiredNeoForgeMod build
```

Mods sind ausführbare JAR-Dateien. Verwende nur Mods aus Quellen, denen du
vertraust, und achte darauf, dass Version und Loader zu deinem Profil passen.
Das Preset lädt passende stabile Versionen dynamisch von Modrinth. Wenn es für
eine Kombination aus Minecraft-Version und Loader keine vollständige
kompatible Mod-Auswahl gibt, bricht der Launcher vor dem Download ab.

Der verwendete Forge-Installer kann nach einer Neuinstallation eine externe
Weiterleitungs-/Werbeseite öffnen. Vor dem ersten Forge-Start fragt der
Launcher deshalb ausdrücklich nach.

## Voraussetzungen

- Windows 10 oder neuer
- .NET 10 SDK zum Bauen
- Ein Microsoft-Konto mit Minecraft: Java Edition
- WebView2 Runtime für die Microsoft-Anmeldung

## Starten

Im Workspace-Verzeichnis ausführen:

```powershell
dotnet run --project .\MinecraftClient\MinecraftClient.csproj
```

Zum Erstellen einer eigenständigen Windows-App:

```powershell
dotnet publish .\MinecraftClient\MinecraftClient.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o .\MinecraftClient\publish
```

Das ZERO CLIENT-Logo für die Oberfläche liegt unter
`Assets\ZERO CLIENTLogo.png`; das daraus erstellte Anwendungssymbol liegt
unter `Assets\ZERO CLIENT.ico`.

## Automatische Launcher-Updates

Ab Version 1.0.2 prüft die eigenständige Einzeldatei beim Start die neuesten
stabilen Releases von `FourJvst/ZERO CLIENT` auf GitHub. Eine neuere Version
wird automatisch heruntergeladen und beim nächsten Launcher-Start installiert.
Während des Downloads zeigt ein Fenster den Fortschritt an. Der Launcher muss
bis zum Abschluss geöffnet bleiben, da der Download beim Schließen abgebrochen
und beim nächsten Start erneut begonnen wird.
Der Launcher benötigt dazu Internet und Schreibrechte für seine EXE-Datei.
Schlägt das Herunterladen oder Ersetzen fehl, bleibt die bisherige Version
erhalten; eine Meldung erklärt den Fehler. Debug- und andere Builds ohne
Einzeldatei unterstützen diese Updatefunktion nicht.

Versionen vor 1.0.2 enthalten keinen Updater. Ihre Nutzer müssen die neue EXE
deshalb einmalig manuell herunterladen und ersetzen.

Die Profile und ihre Spielordner liegen unabhängig von der Launcher-EXE unter
`%LOCALAPPDATA%\MinecraftClient\Instances`. Beim Launcher-Update werden sie
nicht ersetzt; dazu gehören auch die Ingame-Einstellungen und Spielstände.
Die benötigte Launcher-Mod wird bei Bedarf separat aktualisiert.

Unter „Profile“ lässt sich ein ausgewähltes Profil duplizieren oder mit einem
eigenen PNG-, JPEG- oder BMP-Bild versehen. Die Kopie erhält einen eigenen
Spielordner einschließlich Einstellungen, Mods, Welten und Profilbild. Vor dem
Kopieren muss Minecraft für das Profil geschlossen werden. Verknüpfungen im
Spielordner werden nicht verfolgt; stattdessen wird das Kopieren mit einer
Meldung abgebrochen.

## ZeroClient Ingame-Menü

Im Spiel öffnet `F8` das native ZeroClient-Menü; alternativ gibt es im
Pause-Menü den Button „ZeroClient“. Kategorien, Suche, Favoriten, Modul-Schalter,
Slider, Dropdown-Auswahl und reduzierte Animationen werden pro Minecraft-Instanz
in `config\fourmods.properties` gespeichert. `ESC` schließt das Menü, und die
Schaltfläche oben rechts kann es einklappen oder schließen. Zoom, FPS und die
Spielzeit-Anzeige steuern vorhandene Client-Funktionen; das Koordinaten-HUD kann
als Modul aktiviert werden. Weitere Module sind gekennzeichnete Beispiele und
ändern derzeit keine Spielmechanik.

Mit Fabric öffnet `F6` standardmäßig das ZERO CLIENT Schnellmenü. Es bietet
Screenshot-Aufnahme und -Galerie, Koordinaten-Kopieren, Resource-Pack-Auswahl,
Chat, Einstellungen und HUD-Anordnung. Unter „Optionen → Steuerung → ZERO CLIENT“
lassen sich F6/F7/F8 sowie die zunächst unbelegten Galerie-, Koordinaten-,
Resource-Pack- und HUD-Tasten anpassen. Im Pause-Menü gibt es ebenfalls einen
Schnellmenü-Button. HUD-Positionen werden pro Minecraft-Instanz gespeichert;
die Galerie zeigt die neuesten PNG-Screenshots des aktiven Profils.

Unter „Cosmetics“ lassen sich clientseitige Tanz-Emotes (`Dance`, `Wave`) und
ein violettes ZERO CLIENT-Cape auswählen. Die Auswahl wird pro Instanz
gespeichert. Emotes und Cape werden nur lokal im eigenen Minecraft-Client
dargestellt; sie werden nicht an andere Spieler übertragen.

Minecraft-Screenshots werden weiterhin wie gewohnt mit F2 im Instanzordner
gespeichert. Die normale Screenshot-Meldung erhält am Ende den klickbaren
Text `[Copy]`. Erst nach einem Klick auf `[Copy]` wird das gerade erstellte
Bild in die Windows-Zwischenablage kopiert; anschließend kannst du es mit
Strg+V in einem Chat oder Bildbearbeitungsprogramm einfügen.

## ZERO CLIENT Chat

Freunde und Privatnachrichten sind nur im Spiel verfügbar, nicht mehr im
Launcher. In Minecraft 26.3 mit Fabric öffnet F7 den Chat-Overlay; alternativ
gibt es im Pause-Menü die Schaltfläche „Chat“. Der Chat verwendet das
angemeldete Minecraft-Konto, unterstützt Freundschaftsanfragen und
Direktnachrichten und aktualisiert sich alle fünf Sekunden. Bestätigte Freunde
sehen deine Serveradresse während du spielst. Wechseln bestätigte Freunde
zwischen online und offline, erscheint kurz eine Meldung oben rechts. Bei einem
online befindlichen Freund mit Serveradresse kannst du direkt über „Beitreten“
verbinden. Dafür muss der Chat-Dienst mit den Endpunkten `/friends/*` und
`/chat/*` erreichbar sein.

## Crash-Hilfe

Unter „Info“ kann die Crash-Hilfe das aktive Profil lokal untersuchen. Sie liest
den letzten Crash-Report oder `logs/latest.log`, sucht nach Fehlerursachen und
Mod-Kandidaten und lädt keine Logs hoch. Die Zuordnung ist eine Heuristik und
kein sicherer Beweis für die Ursache.

Für jedes neue Release:

1. `<Version>` in `MinecraftClient.csproj` auf die neue Version setzen,
   beispielsweise `1.0.3`.
2. Den eigenständigen Einzeldatei-Build wie oben erstellen.
3. Ein öffentliches, stabiles GitHub-Release mit passendem Tag erstellen,
   beispielsweise `v1.0.3`, und genau eine Datei `ZERO CLIENT.exe` anhängen.
   Die Dateiversion der EXE muss zum Tag passen; die Datei darf höchstens
   512 MiB groß sein.

Der Launcher prüft den von GitHub bereitgestellten SHA-256-Digest und die
Dateiversion vor der Installation. Der Digest ist keine unabhängige digitale
Herausgeber-Signatur: Wer das GitHub-Release-Konto kontrolliert, kann auch
eine manipulierte Version samt passendem Digest veröffentlichen.
