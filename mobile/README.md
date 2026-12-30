# CGMS for Android

The Android app opens the existing CGMS frontend in a WebView. Account
verification, role permissions, and organization data remain on the CGMS
backend. Use **Organization** in the app to open a named workspace. The main
workspace opens when you leave the slug blank.

## Build and install the demo APK

The APK supports Android 9 (API 28) and newer, including the BlueStacks
Pie 64-bit instance. Use version 0.1.1 or later on Android 9 and keep
Android System WebView up to date. On Android 9, evidence downloads use
the app's own storage and can be opened from the download notification.

Open `mobile/` in Android Studio. Use the Android 17 SDK platform and Android
SDK Build Tools 36.0.0. Use the bundled JDK for Gradle. Start **CGMS Viva Demo**
as described in the [root guide](../README.md). The React server runs on port
5176 and the local Mailpit inbox runs on port 8025.

From `mobile/`, with platform tools on PATH:

```powershell
.\gradlew.bat :app:assembleDebug
adb devices
adb reverse tcp:5176 tcp:5176
adb install -r app/build/outputs/apk/debug/app-debug.apk
```

Launch **CGMS Demo** on the Android phone or emulator. On a physical phone,
enable USB debugging and approve the computer on the device. If more than one
device is connected, add `-s <serial>` after `adb`. The reverse connection
allows the app to reach the computer’s loopback-only development server. Keep
the demo running while testing. Retrieve one-time codes from Mailpit on the
computer. Sign in with a demo staff role or use the student portal.

In BlueStacks, you can install the APK using **Install APK** on the side
toolbar. For the local demo connection, enable **Android Debug Bridge**
under **Settings > Advanced**, connect the instance using its displayed
localhost ADB port, and set up the same reverse connection. For example,
if BlueStacks displays port 5555:

```powershell
adb connect 127.0.0.1:5555
adb -s 127.0.0.1:5555 reverse tcp:5176 tcp:5176
```

Run the Android smoke test with the demo and reverse connection active:

```powershell
.\gradlew.bat :app:assembleDebugAndroidTest
adb install -r app/build/outputs/apk/androidTest/debug/app-debug-androidTest.apk
adb shell am instrument -w org.cgms.mobile.debug.test/org.cgms.mobile.MobileSmokeTest
```

The test checks the allowed origin, organization links, demo administrator
sign-in and the mobile navigation drawer. The demo APK is signed with a debug
key and uses the local demo server.

## Build for a deployed CGMS site

For a release, use the HTTPS origin serving both the CGMS frontend and
its `/api/` routes. Supply the origin during the build. Configure release
signing in Android Studio before distributing an APK or App Bundle.

```powershell
.\gradlew.bat :app:bundleRelease "-PcgmsReleaseUrl=https://cgms.example.org"
```

Use an Android App Bundle for Play distribution. Confirm the app ID,
publisher account, signing configuration and current publication requirements
before uploading. Invitation links currently open in the device browser.
For a roster export generated directly by the website, use the browser.
