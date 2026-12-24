# Android-Geräte: Deployment und Debugging

- Android-Geräte bevorzugt über ADB über WLAN deployen und debuggen.
- Bei einem neu angeschlossenen Gerät zuerst per USB `adb devices` prüfen.
- Vor dem Umschalten auf WLAN die Geräte-IP per `adb shell ip route` auslesen.
- Danach `adb tcpip 5555` ausführen, mit `<geräte-ip>:5555` verbinden und USB abstecken.
- Für weitere Deployments und Debugging ausschließlich die WLAN-ADB-Verbindung verwenden, solange sie verfügbar ist.

## Verbindlicher Ablauf

1. Android-Gerät per USB-Kabel verbinden und `adb devices -l` ausführen.
2. Die WLAN-Adresse **vor** dem Umschalten auslesen: `adb -s <usb-serial> shell ip route`.
3. ADB über TCP aktivieren: `adb -s <usb-serial> tcpip 5555`.
4. Über WLAN verbinden: `adb connect <wlan-ip>:5555`.
5. Verbindung prüfen: `adb devices -l`; für Installieren, Starten und Debuggen immer `adb -s <wlan-ip>:5555 ...` verwenden.
6. Erst danach das USB-Kabel abziehen.
