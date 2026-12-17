# PolskaLauncher

PolskaLauncher ist ein moderner Windows-Desktop-Launcher für Minecraft Java
Edition auf Basis von CmlLib.Core.

Die Spielansicht bietet eine dunkle Navigation mit smaragdgrünen Akzenten,
eine gestaltete Startfläche und Schnellzugriffe auf Profile, Mods und Skins. Das aktive Profil wird mit
Minecraft-Version und Mod-Loader angezeigt. Während der Spielvorbereitung
animiert sich die Startschaltfläche; der Laufbalken zeigt Aktivität, keinen
geschätzten Fortschritt.
Beim Öffnen blendet sich der Launcher sanft ein, sofern Windows-Oberflächen-
effekte aktiviert sind. Das Laden läuft dabei im Hintergrund weiter.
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
- Command Keys, UCUtils, ihre jeweils benötigten Abhängigkeiten sowie die
  für Minecraft 26.3 mit Fabric, Forge oder NeoForge erforderliche Launcher-Mod
  sind als Pflicht-Mods geschützt.
  Manuell deaktivierte Pflicht-Mods müssen vor dem Start wieder aktiviert
  werden; sie werden nicht doppelt installiert.
- Für Minecraft 26.3 mit Fabric, Forge oder NeoForge gibt es im Escape-Menü
  „Client-Mods“. Dort lassen sich Zoom (Taste C halten), Hurtcam, FPS-Anzeige,
  ein farbwechselnder Blockrand und ein persönlicher Nametag ein- und ausschalten.
  Hurtcam und Blockrand sind zunächst aus, Zoom und FPS-Anzeige an.
  Der Nametag ist nur lokal am eigenen Charakter in der Drittperson sichtbar;
  andere Spieler sehen ihn nicht. Der Adler 🦅 wird unterstützt, weitere Emojis
  hängen von den verfügbaren Minecraft-Schriftarten ab. Änderungen werden über
  „Speichern“ profilbezogen gesichert; „Abbrechen“ verwirft sie.
- Unter „Mods & Add-ons → Modrinth durchsuchen“ Mods nach Name suchen und
  installieren. Die Suche filtert nach Minecraft-Version und Loader des
  aktiven Profils und zeigt Bilder, Beschreibungen, Autoren und Downloadzahlen.
  Mod-Bilder werden von `cdn.modrinth.com` geladen; falls ein Bild fehlt oder
  nicht geladen werden kann, erscheint stattdessen ein Platzhalter.
  Vor dem Download werden eine stabile passende Version
  und ihre erforderlichen Abhängigkeiten geprüft und angezeigt. Dateien
  werden per SHA-512 geprüft und nur nach Bestätigung installiert;
  vorhandene abweichende Dateien werden dabei nicht überschrieben.
  Bereits installierte andere Versionen und Konflikte zwischen Mods können
  nicht vollständig erkannt werden und müssen gegebenenfalls geprüft werden.
- Unter „Packs & Shader“ Ressourcenpakete und Shader auf Modrinth suchen.
  Die Suche filtert nach der Minecraft-Version des aktiven Profils und zeigt
  Bilder, Beschreibungen, Autoren und Downloadzahlen. Nach Bestätigung wird
  eine stabile ZIP-Version (maximal 512 MB) mit SHA-512-Prüfung in den
  profilbezogenen Ordner `resourcepacks` bzw. `shaderpacks` installiert.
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

Der Produktname und die Verknüpfung heißen PolskaLauncher. Der bisherige
Profil- und Instanzordner bleibt absichtlich unverändert, damit vorhandene
Profile und Spielstände erhalten bleiben.

## Präsenzdienst (in Entwicklung)

`presence-worker.js` und `presence-wrangler.jsonc` enthalten einen noch nicht
im Launcher verwendeten Cloudflare-Präsenzdienst. Er prüft Minecraft-Konten
über den Mojang-Sessionserver; der Minecraft-Zugriffstoken wird nicht an den
Worker gesendet. Ein Konto-Nachweis bestätigt nicht, dass tatsächlich ein
unveränderter PolskaLauncher verwendet wird.

Die Launcher-Anbindung und die automatische Erkennung fehlen noch. Der Dienst
wurde bei Cloudflare bereitgestellt, aber die Kontoprüfung nur mit einem
simulierten Mojang-Server getestet. Vor öffentlichem Betrieb sind
insbesondere Zugriffsbeschränkung, Rate-Limits, Datenschutz und Kosten zu
prüfen.

Für Fabric-, Forge- und NeoForge-Profile mit Minecraft 26.3 installiert der
Launcher beim Start die passende verpflichtende `polskalauncher-required.jar`
erneut, falls sie fehlt. Vanilla bleibt unverändert. Die
aktuelle Entwicklungsversion der Mod bereitet eine lokale Anzeige beim
eigenen Charakter in der Drittperson vor, erkennt aber keine anderen
Launcher-Nutzer. Sie zeigt einen Adler und den Schriftzug POLSKA in kleinerer
Schrift. Die lokale Anzeige wurde in einer Einzelspielerwelt bestätigt.
In den Einstellungen kann für den nächsten 26.3-Start mit Mod-Loader stattdessen
`PolskaAdmin` ausgewählt werden. Dieser Schalter ist frei wählbar, nur lokal
sichtbar und verleiht oder prüft keine Adminrechte. Eine überprüfte
Admin-Anzeige ist noch nicht verfügbar. Andere Profile bleiben unverändert.
Eine abweichende Datei mit demselben Namen wird nicht überschrieben; der Start
wird stattdessen mit einem Hinweis abgebrochen.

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
dotnet publish .\MinecraftClient\MinecraftClient.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract -o .\MinecraftClient\publish
```

Das PolskaLauncher-Logo für die Oberfläche liegt unter
`Assets\PolskaLauncherLogo.png`; das daraus erstellte Anwendungssymbol liegt
unter `Assets\PolskaLauncher.ico`.
