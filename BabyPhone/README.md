# BabyPhone MVP

Android builds use a local WebRTCme source checkout because WebRTCme 26.11.2 does not implement all Android `PeerConnection.Observer` callbacks. An ICE connection otherwise aborts the Android process with `AbstractMethodError`. The same local patch exposes live front/back camera switching and keeps remote video tracks from being mistaken for local camera tracks when their IDs collide with device camera IDs.

From the repository root, recreate the patched checkout if `.webrtcme-src` is missing:

```powershell
git clone https://github.com/melihercan/WebRTCme.git .webrtcme-src
git -C .webrtcme-src checkout a0940963aea28cc6f1b6fbea2c1383ac44d74794
git -C .webrtcme-src apply ../BabyPhone/patches/webrtcme-android-fixes.patch
```

Build for the 32-bit test phone:

```powershell
dotnet build BabyPhone/BabyPhone.csproj -f net10.0-android -p:RuntimeIdentifier=android-arm -p:EmbedAssembliesIntoApk=true
```

The Windows target uses the published WebRTCme packages and builds independently:

```powershell
dotnet build BabyPhone/BabyPhone.csproj -f net10.0-windows10.0.22621.0
```

For deployment and debugging, follow the repository's ADB-over-WLAN instructions.

## CI and app versions

The [BabyPhone workflow](../.github/workflows/babyphone-maui.yml) validates Windows and Android on pushes and pull requests. The Android job recreates the pinned WebRTCme checkout with the tracked patch and retains an installable 32-bit debug APK. It uses the same version scheme as `t`: `yyMMdd.<workflow run number>.<run attempt>` for the visible Android version and `<run number> * 100 + <run attempt>` for the Android version code (offset 0 for this new app). The build fixes assembly and file versions at `1.0.0.0` because the date component is too large for an assembly version. See [Get-AppVersion.ps1](../scripts/Get-AppVersion.ps1).

The Google Play internal-test job runs after both builds pass on pushes to `main` when `BABYPHONE_PLAY_MAIN_ENABLED` is set to `true`, or on a manual run from any branch with `publish_internal` selected. Keep `BABYPHONE_PLAY_ENABLED` disabled because older branches use it to publish every push. The job uses the `store-signing` GitHub environment; its Azure OIDC credential is restricted to `repo:mfe-/WildlifeCamera:environment:store-signing`. The Android package ID is `get.the.solution.babyphone`. The repository variables and a dedicated BabyPhone upload key (`babyphone-upload-keystore`, `babyphone-upload-password`, alias `babyphone-upload`) are configured in `getkeyvault`. The existing `google-play-service-account` secret is shared with `t`. Before the first release, create the app with this ID in Play Console and grant the shared service account permission to release this app to internal testing. The workflow verifies the package ID, signs and checks the AAB, retains it as an artifact, and then publishes to the internal track.

## Share a pairing code

On the sender, long-press either the QR code or the printed code to copy the complete pairing string. **Copy code** does the same; **Share code** opens the system share sheet so the string can be sent through a messenger. The receiver can use the pasted string instead of scanning the QR code. Treat the pairing string as a private access code.

## Switch the sender camera from the receiver

Start the Android sender, pair and connect the receiver, then use **Front camera** or **Back camera** below the receiver's Connect button. The receiver sends an authenticated command over the local signaling connection. The sender switches its existing video track without renegotiating the call; its own camera picker and saved camera preference update too.

## Sound controls

**Transmit sound** on the sender mutes or unmutes its microphone track without stopping video. **Play sound** on the receiver mutes or unmutes only that device's incoming audio track; it does not change what the sender transmits. Both choices are saved across app restarts and apply when a stream starts or reconnects.

On Android, receiver audio is routed to the phone's loudspeaker while the receiver page is active (rather than the quiet earpiece). Check both sound switches and the receiver's call volume if video arrives but no sound is audible.

## Sender screen and lock

While the Android sender is capturing, the app keeps its screen awake to prevent the normal idle timeout from locking it. The sender can choose an idle dim delay of 30 seconds, 1 minute (default), 2 minutes, 5 minutes, or Never. Dimming lowers the actual display brightness; the first touch restores normal brightness without activating a control. Stopping capture restores the device's normal screen timeout and brightness. Pressing the power button can still lock the phone; the existing camera/microphone foreground service is intended to keep capture running in the background, but lock-screen behavior depends on the device and should be tested separately.

## Sender battery

After connecting, the receiver shows the sender's battery percentage and whether it is charging. It refreshes every 30 seconds through the authenticated local signaling connection. If the sender reports no battery level (for example, on a desktop) or cannot be reached, the box shows that the value is unavailable rather than displaying a stale percentage.

Android declares `android.permission.BATTERY_STATS` in its manifest because .NET MAUI's battery API requires that declaration.
