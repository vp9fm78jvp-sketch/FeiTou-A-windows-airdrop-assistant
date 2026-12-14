[简体中文](../README.md) · [English](README.en.md) · [Русский](README.ru.md) · [Español](README.es.md) · [Português](README.pt-PT.md) · [Français](README.fr.md) · [Deutsch](README.de.md) · [日本語](README.ja.md) · [한국어](README.ko.md) · [繁體中文](README.zh-TW.md)

# FeiTou 1.3.1 · AirDrop für Windows

Übertragen Sie Dateien, Fotos, Videos und Text zwischen PC und iPhone. Auf dem iPhone genügt **Teilen → AirDrop**. Sie brauchen weder einen QR-Code noch eine Webseite oder eine zusätzliche App.

> [!WARNING]
> Bei diesem experimentellen Client eines Drittanbieters steht die Überprüfung mit einem echten iPhone noch aus. Er erfordert **Windows 11 x64** und einen kompatiblen PCI-WLAN-Adapter von Intel, Realtek oder MediaTek. Beim Aktivieren von AirDrop wechselt vorübergehend der WLAN-Treiber. **WLAN, Clash Party, Remotedesktop und Downloads können unterbrochen werden.** Lesen Sie zuerst die [Installationshinweise](../installer/Notice.de.txt).

<p align="center">
  <img src="idle.de.png" width="45%" alt="FeiTou im Bereitschaftsmodus" />
  <img src="invite.de.png" width="45%" alt="Empfang von zwei Videos bestätigen" />
</p>

<p align="center"><sub>Offline-Vorschau mit simuliertem Gerät und simulierter Anfrage</sub></p>

## Sprache wählen

Über das Globussymbol oben rechts wechseln Sie sofort zwischen zehn Sprachen. FeiTou speichert die Auswahl für Ihr Windows-Konto. Beim ersten Start verwendet es die Windows-Anzeigesprache. Falls diese nicht verfügbar ist, erscheint die Oberfläche auf Englisch. Das Installationsprogramm hat eine eigene Sprachauswahl. Der auf dem iPhone angezeigte PC-Name bleibt gleich.

## Integrierte Kompatibilitätsprüfung und Aktualisierung

Das Installationsprogramm prüft den PC automatisch. Bei der Prüfung werden keine Treiber installiert und das WLAN wird nicht gewechselt. Wählen Sie **Ergebnis kopieren** oder **Erneut prüfen**. Nach der Installation wählen Sie im FeiTou-Hauptfenster **Gerät prüfen**. Ein separates Programm ist nicht erforderlich.

Beenden Sie vor der Aktualisierung die Übertragung und klicken Sie unten rechts im bisherigen Fenster auf **FeiTou beenden**. Beim Schließen des Fensters bleibt FeiTou im Infobereich aktiv. Deinstallieren Sie die bisherige Version in den Windows-Einstellungen und führen Sie das vollständige Installationsprogramm der neuen Version aus.

## Vom iPhone zum PC

1. Schalten Sie WLAN und Bluetooth auf beiden Geräten ein und deaktivieren Sie den persönlichen Hotspot. Klicken Sie in FeiTou auf **AirDrop starten** und warten Sie auf **Empfangsbereit**.
2. Tippen Sie in „Fotos“ oder „Dateien“ auf **Teilen → AirDrop** und wählen Sie den in FeiTou angezeigten PC-Namen.
3. Prüfen Sie Absender und Dateianzahl. Klicken Sie auf **Annehmen und speichern**. Die Dateien liegen anschließend in `%USERPROFILE%\Downloads\飞投接收`.

## Vom PC zum iPhone

1. Wählen Sie auf dem iPhone für AirDrop **10 Minuten für alle** und lassen Sie das Display eingeschaltet. Klicken Sie am PC auf **AirDrop starten**. Sie können schon vor der Dateiauswahl suchen.
2. Unter **An iPhone senden** ist der Bereich **Empfangsgeräte** immer sichtbar. **Klicken Sie auf den Namen Ihres iPhone**, auch wenn nur ein Gerät angezeigt wird. Fehlt es, klicken Sie auf **Aktualisieren**.
3. Ziehen Sie Dateien in FeiTou oder fügen Sie Text oder einen Link ein. Klicken Sie auf **Senden** und nehmen Sie die Übertragung auf dem iPhone an. Einfacher Text wird als UTF-8-Textdatei gesendet.

Mit **Dateien hinzufügen** können Sie mehrere Dateien auswählen oder sie zusammen oder in Gruppen ins Fenster ziehen. Die Liste zeigt die Gesamtzahl. **×** entfernt einen Eintrag, **Liste leeren** alle Einträge. Die Originaldateien bleiben erhalten.

Anmeldung mit dem Apple Account, „Nur für Kontakte“ und AirDrop-Codes werden nicht unterstützt. Die iPhone-Einstellungen finden Sie in der [Anleitung von Apple](https://support.apple.com/119857).

## Wenn das iPhone weiter wartet

Brechen Sie die ausstehende Anfrage auf dem iPhone ab und klicken Sie in FeiTou auf **Aktualisieren**. Dabei startet nur die Übertragungskomponente der App neu. FeiTou schaltet den WLAN-Adapter dabei nicht um. Warten Sie auf **Empfangsbereit**, bevor Sie den PC auf dem iPhone erneut auswählen.

| Anzeige in FeiTou | Vorgehen |
| --- | --- |
| Empfangsbereit | Noch keine Verbindung. Bringen Sie die Geräte näher zusammen und prüfen Sie Bluetooth auf beiden Geräten. |
| Warten auf Dateien | Die Verbindung steht, aber die Anfrage fehlt. Geben Sie dem iPhone Zeit, Videos vorzubereiten. |
| Eingehende Anfrage | Bestätigen Sie den Empfang am PC. Lehnen Sie unerwartete Dateien und Anfragen unbekannter Absender ab. |
| Warten auf Übertragung | Die Anfrage wurde angenommen, aber es sind noch keine Daten eingetroffen. Lassen Sie das Display an, öffnen Sie das Original auf dem iPhone und testen Sie ein einzelnes Foto. |

Falls das Problem weiterhin besteht, wählen Sie **Kompatibilitätsmodus** für eine Verbindung auf dem festen Kanal 6. Mit **Erneut im Automatikmodus** aktivieren Sie wieder die automatische Kanalwahl. **Beim Moduswechsel wird die Funkverbindung unterbrochen.**

Unterbrochene Übertragungen lassen sich in einer neuen Sitzung nicht fortsetzen. Prüfen Sie vor einem erneuten Versand in kleinen Gruppen, welche Dateien bereits vorliegen. Behalten Sie die Originale, bis Sie die Kopien geprüft haben.

## Installation und WLAN-Wiederherstellung

- Sie benötigen Administratorrechte. Das Installationsprogramm erkennt WLAN-Adapter automatisch anhand von 35 PCI-Kennungen. Es prüft auch die Subsystem-ID, soweit erforderlich, sowie Treiber und Firmware. Wenn kein passender Adapter oder mehrere infrage kommende Adapter erkannt werden, stoppt die Installation. USB-WLAN-Adapter werden nicht unterstützt.
- Das Installationsprogramm erstellt ein Codesignaturzertifikat und legt das öffentliche Zertifikat in den lokalen Speichern für vertrauenswürdige Stammzertifizierungsstellen und Herausgeber ab. Nach dem Signieren löscht es den privaten Schlüssel. Es richtet den WinAWDL-Proxytreiber, einen automatisch startenden Systemdienst und zwei eingehende Firewallregeln ein. Diese gelten nur für den Empfangsprozess und verbindungslokale IPv6-Quellen.
- Im Bereitschaftsmodus verwaltet Windows den Adapter und das iPhone sieht den PC nicht. Nach dem Schließen des Fensters bleibt FeiTou im Infobereich. Etwa 5 Sekunden nach einer Übertragung oder nach 4 Minuten Inaktivität versucht FeiTou, den Adapter wieder an Windows zu übergeben. Für eine frühere Freigabe wählen Sie **Stoppen und WLAN aktivieren**.
- Bleibt das WLAN offline, beenden Sie FeiTou und wählen Sie im Startmenü **FeiTou · WLAN im Notfall wiederherstellen**. Dadurch wird der Dienst deaktiviert. Zur Deinstallation öffnen Sie „Installierte Apps“ in den Windows-Einstellungen.

## Entwicklung und Tests

[Erstellen und testen](../BUILD.md) · [Komponenten und Quellen](../THIRD_PARTY.md) · [Lizenz](../LICENSE)

Der Client nutzt C# und WPF, der Funkdienst Rust und die Intel-Komponente C++. Lokale IPv6-Loopback-Tests prüften die SHA-256-Prüfsummen von 17 simulierten Videos, chinesischen Text in Gegenrichtung und das Ablehnen einer Anfrage. Sie decken weder den realen Funkbetrieb noch Treiberwechsel, Videokonvertierung oder Netzwerkwiederherstellung ab.

FeiTou nutzt [nekodrop](https://github.com/zheznanohana/nekodrop) und weitere Open-Source-Komponenten. Für den Client und die lokalen Änderungen gilt GPL-2.0-only. Drittanbieterkomponenten behalten ihre Lizenzen. FeiTou ist unabhängig von Apple und nicht von Apple zertifiziert.
