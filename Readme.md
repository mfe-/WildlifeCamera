# Get WildlifeCamera

`git clone --recurse-submodules https://github.com/mfe-/WildlifeCamera.git`

## BabyPhone (.NET MAUI)

The Android/Windows baby-monitor MVP is in [BabyPhone](BabyPhone/README.md).

### BabyPhone pairing and trusted devices

- The sender automatically refreshes the displayed pairing QR code shortly before
  the ten-minute QR expiration window ends.
- QR refresh keeps the sender identity and pairing secret stable, so already
  trusted receivers can reconnect after a restart without scanning a new code.
- Receivers keep a persistent list of trusted senders and automatically try the
  selected sender when the receiver page is opened.
- Senders keep a persistent list of receivers that have completed pairing.
- Both sender and receiver can remove individual trusted devices at any time.
- Removing a trusted device changes only local trust data; it does not terminate
  an already active media connection.
- A sender can serve up to two concurrent receivers. Each receiver uses an
  independent WebRTC peer connection.

## Prerequisites
Start this solution with Visual Studio 2017!!!!!!!!!!!!!!!!!!!!!!!!!!
otherwise you will recive compiler errors like

## Capabilities

For TCP sockets you need private Network (Client & Server) capability.
On the mobile phone (Lumia 1020) you need additonal the capability Internet (Client & Server)

## Deploy to Windows Mobile

`WinAppDeployCmd update -ip 192.168.0.19 -file WildlifeCamera_1.0.24.0_Debug_Test\WildlifeCamera_1.0.24.0_arm_Debug.appxbundle   `
