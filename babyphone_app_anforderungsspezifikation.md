# Anforderungsspezifikation: Android Babyphone-App (WebRTC + Lokales WLAN)

Diese Übersicht fasst alle notwendigen Komponenten, Berechtigungen und Architektur-Entscheidungen zusammen, um eine zuverlässige, verschlüsselte Live-Video- und Audio-Übertragung zwischen einem Sender-Gerät (Kinderzimmer) und einem oder mehreren Empfänger-Geräten im lokalen WLAN umzusetzen.

## 1. Kernarchitektur: 1 Sender, mehrere Empfänger (Entschieden: Ansatz A)

* **Ausgewählt: Peer-to-Peer Mesh (für 2–3 Empfänger ideal)**

  * Der Sender baut für jeden gekoppelten Empfänger eine eigene `PeerConnection` auf.

  * **Vorteil:** Keine zusätzliche Server-Hardware nötig, extrem geringe Latenz, echte Ende-zu-Ende-Verschlüsselung.

  * **Nachteil:** Der Sender muss den Video-Stream für jeden Empfänger separat verschlüsseln und senden (erhöhte CPU-, Akku- und WLAN-Upload-Last).

  * **Vorgabe:** Konfigurierbare Obergrenze von maximal 2–3 gleichzeitigen Empfängern, um das Sender-Gerät nicht zu überlasten.

*(Hinweis: Ein lokaler SFU auf einem Raspberry Pi/Router wird für diese Version nicht benötigt.)*

## 2. Android-Systemanforderungen & Hintergrundbetrieb

### Sender-Gerät (Kamera & Mikrofon)

* **Foreground Service:** Zwingend erforderlich, damit Audio und Video bei ausgeschaltetem Display oder App-Wechsel weiterlaufen.

  * Manifest-Deklaration: `android:foregroundServiceType="camera|microphone"`

* **Laufzeit- & Manifest-Berechtigungen:**

  * `CAMERA` & `RECORD_AUDIO`

  * `POST_NOTIFICATIONS` (für die verpflichtende dauerhafte Benachrichtigung)

  * `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_CAMERA`, `FOREGROUND_SERVICE_MICROPHONE`

* **Start-Regel (Android 14+):** Der Service muss zwingend gestartet werden, während die App aktiv im Vordergrund geöffnet ist (z. B. über einen „Starten“-Button).

* **Energie- & Schlaf-Management:**

  * `PowerManager.PARTIAL_WAKE_LOCK`, damit die CPU bei ausgeschaltetem Bildschirm weiterarbeitet.

  * Nutzerführung zum Deaktivieren der **Akku-Optimierung** für die App.

  * Optional: `FLAG_KEEP_SCREEN_ON` mit minimaler Display-Helligkeit, falls das Display dauerhaft dunkel anbleiben soll.

* **Konfigurierbare Bildrate (FPS) & Video-Qualität:**

  * Die Bildrate des Senders muss in den Einstellungen frei wählbar bzw. über sinnvolle Stufen konfigurierbar sein (z. B. **5, 10, 15, 20, 30 fps**).

  * **Standardempfehlung:** 15 fps bei 720p als guter Kompromiss aus Flüssigkeit, Akkuverbrauch, Hitzeentwicklung und WLAN-Last im Mesh-Betrieb.

  * **Vorteil im Mehr-Empfänger-Betrieb:** Durch Reduzieren der FPS (z. B. auf 5–10 fps im Nachtmodus) lässt sich die CPU- und Upload-Last pro zusätzlichem Empfänger deutlich senken.

### Empfänger-Gerät (Eltern)

* **Picture-in-Picture (PiP):** Optionales schwebendes Fenster, damit der Live-Stream sichtbar bleibt, während andere Apps genutzt werden.

* **Audio-Fokus & Benachrichtigungen:** Saubere Handhabung von Audio-Ausgabe (auch bei stummgeschaltetem Gerät oder per Geräusch-Alarm).

## 3. Netzwerk, Übertragung & Verschlüsselung

* **Medienprotokoll: WebRTC**

  * Bietet native Ende-zu-Ende-Verschlüsselung über **DTLS-SRTP**.

  * Sehr niedrige Latenz (typisch unter 500 ms) ohne Cloud-Zwang.

  * **Kein externer STUN/TURN-Zwang:** Im reinen Heimnetz reichen lokale Host-Kandidaten (ICE).

* **Lokales Signaling (SDP & ICE-Austausch):**

  * Kleiner, lokal auf dem Sender laufender WebSocket- oder HTTP-Server (über **TLS**) für den Verbindungsaufbau.

  * Da kein Internet benötigt wird, erfolgt der Austausch direkt über die lokale IP-Adresse des Senders.

* **Discovery (Auffinden im WLAN bei IP-Wechsel):**

  * Lokale Beacons (z. B. UDP-Broadcast/Multicast oder mDNS/NSD), damit der Empfänger den Sender auch dann wiederfindet, wenn der Router ihm am nächsten Tag eine neue IP-Adresse zuweist.

  * **Wichtig:** Broadcasts können im WLAN technisch gesehen von jedem mitgelesen werden. Nur gekoppelte Instanzen dürfen den Sender verifizieren und verbinden können.

## 4. Einmaliges QR-Pairing, Speicherung & Sicherheit

* **QR-Code-Pairing beim ersten Start:**

  * Der Sender generiert einen QR-Code mit folgenden Daten:

    * Eindeutige Geräte-ID (`senderId`) & Anzeigename (`senderName`, z. B. „Kinderzimmer“)

    * Aktuelle lokale IP-Adresse & Signaling-Port

    * Zertifikats-Fingerprint / Public Key (für Certificate Pinning / TOFU)

    * Pairing-Schlüssel / HMAC-Key (für die Verifikation von Discovery-Beacons)

    * Einmal-Pairing-Token (kurzzeitig gültig)

* **Dauerhafte, sichere Speicherung auf dem Empfänger (kein tägliches Scannen):**

  * **Android Keystore:** Hardwaregestützte Ablage für Schlüsselmaterial.

  * **Verschlüsselter Speicher:** `EncryptedSharedPreferences` oder eine verschlüsselte lokale Datenbank (z. B. Room + SQLCipher) für die gepairten Sender-Profile (`senderId`, `senderName`, `certFingerprint`, `hmacKey`, `lastKnownIp`, `lastSignalingPort`, `pairedAt`, `lastSeenAt`).

  * **Backup deaktivieren:** `android:allowBackup="false"` bzw. Ausschluss der sensiblen Daten aus Cloud-Backups.

* **Authentifizierter Handshake & Verwaltung:**

  * Jeder Empfänger weist sich beim Verbindungsaufbau mit dem gespeicherten Schlüssel/Token aus. Unbekannte Geräte werden sofort abgewiesen.

  * Der Sender führt eine Liste der autorisierten Empfänger-Geräte (inkl. Möglichkeit, ein Gerät jederzeit wieder zu entfernen/zu sperren).

  * **Manuelles „Neu koppeln“:** Bei Gerätewechsel, Neuinstallation oder geändertem Zertifikat zeigt der Empfänger eine klare Meldung („Identität geändert – bitte neu per QR koppeln“) statt stumm zu verbinden.

## 5. Reconnect an Folgetagen & Online-/Offline-Status

* **Automatischer Reconnect (z. B. Montag → Dienstag):**

  1. Empfänger lädt beim Start alle gespeicherten Sender-Profile aus dem sicheren Speicher.

  2. Empfänger lauscht auf lokale Beacons und prüft anhand von `senderId` + Signatur/HMAC, ob ein bekannter Sender aktiv ist (IP-unabhängig).

  3. Nach erfolgreicher Fingerprint-/Schlüsselprüfung wird die WebRTC-`PeerConnection` automatisch ohne neuen QR-Code aufgebaut.

* **Zuverlässige Status-Erkennung (`ONLINE` / `CONNECTING` / `OFFLINE` / `PAIRING_REQUIRED`):**

  * **Heartbeat / Beacon-Timeout:** Der Sender sendet im aktiven Betrieb alle 2–5 Sekunden ein kurzes Lebenszeichen. Bleiben 3–4 Intervalle aus, wechselt die UI auf `OFFLINE`.

  * **Sauberes Bye-Signal:** Beendet der Nutzer am Sender den Stream, wird vor dem Stoppen ein Abmeldesignal gesendet – der Empfänger springt sofort auf `OFFLINE`.

  * **WebRTC-Connection-State:** Bei `disconnected` oder `failed` startet der Empfänger ein Backoff-Retry (z. B. 2 s → 5 s → 10 s → 30 s).

  * **Eigenes WLAN getrennt prüfen:** Zeigt getrennt an, ob das eigene Gerät kein WLAN hat oder der Sender wirklich offline ist.

* **Akku-Schonung im Empfänger:** Polling/Discovery läuft aktiv, solange die App geöffnet oder im PiP-Modus ist (kein aggressives Dauer-Polling im tiefen Hintergrund).

## 6. Wichtige Edge-Cases & Tests vor dem Release

* **WLAN-Client-Isolation:** In Gast-WLANs ist die Kommunikation zwischen Geräten oft blockiert – die App sollte eine klare Fehlermeldung anzeigen, falls der Signaling-Port nicht erreichbar ist.

* **Verbindungsabbrüche (Reconnect):** Automatischer Neuaufbau der WebRTC-Verbindung (`ICE Restart`), wenn das WLAN kurz wackelt oder der Empfänger das Display entsperrt.

* **Ressourcen-Limit beim Sender:** Überwachung von Temperatur, Akkuverbrauch und der **konfigurierten Bildrate** (Standard z. B. 720p @ 15 fps statt 4K @ 60 fps, um Überhitzung im Dauerbetrieb zu vermeiden).