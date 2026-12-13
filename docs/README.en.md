[简体中文](../README.md) · [English](README.en.md) · [Русский](README.ru.md) · [Español](README.es.md) · [Português](README.pt-PT.md) · [Français](README.fr.md) · [Deutsch](README.de.md) · [日本語](README.ja.md) · [한국어](README.ko.md) · [繁體中文](README.zh-TW.md)

# FeiTou · AirDrop for Windows

Share files, photos, videos and text between Windows and an iPhone. On the phone, use **Share → AirDrop**. No QR code, website or extra iPhone app is required.

> [!WARNING]
> This experimental third-party client has not been tested on a real iPhone. It targets **Windows 11 x64 on the Lenovo 83D2 with a specific Intel AX203 adapter**. Starting AirDrop temporarily switches the wireless driver. **Wi-Fi, Clash Party, downloads or Remote Desktop may disconnect.** Review the [installation notice](../installer/Notice.en.txt) before installing.

<p align="center">
  <img src="idle.en.png" width="45%" alt="FeiTou in standby" />
  <img src="invite.en.png" width="45%" alt="Confirmation for two incoming videos" />
</p>

<p align="center"><sub>Offline preview with a simulated device and request</sub></p>

## Choose a language

Open the globe menu in the upper right to switch instantly between the ten languages listed above. FeiTou remembers your choice for your Windows account. On first launch it uses the Windows display language, falling back to English if unavailable. Setup has its own language selector. Changing the interface language keeps the PC name shown on your iPhone unchanged.

## Send from iPhone to PC

1. Enable Wi-Fi and Bluetooth on both devices. Turn off Personal Hotspot. In FeiTou, click **Start AirDrop** and wait for **Ready to receive**.
2. In Photos or Files, tap **Share → AirDrop**, then select the PC name shown in FeiTou.
3. Check the sender and file count, then click **Accept and save**. Find your files in `%USERPROFILE%\Downloads\飞投接收`.

## Send from PC to iPhone

Set AirDrop on your iPhone to **Everyone for 10 Minutes**. Keep the screen awake. Drop files into FeiTou or paste text or a link. Start AirDrop, select the phone and click **Send**. Accept the transfer on your iPhone. Plain text travels as a UTF-8 text file.

FeiTou does not support Apple Account authentication, Contacts Only mode or AirDrop codes. See [Apple’s AirDrop guide](https://support.apple.com/119857) for iPhone settings.

## If the iPhone keeps waiting

| FeiTou status | What to do |
| --- | --- |
| Ready to receive | No connection has reached the PC yet. Bring the devices closer, check Bluetooth and select the PC again. |
| Waiting for files | The phone has connected but has not sent a file request. Allow time for video preparation. If nothing changes, cancel on the phone and select **Compatibility mode** on the PC. |
| Incoming request | Review the request on the PC. Decline unexpected files or senders. |
| Waiting for transfer | The request was accepted but no data has arrived. Keep the screen awake, open the original on your phone and try one photo. |

Compatibility mode starts a fresh session on channel 6. Transfers cannot resume across sessions. Check which files were saved before retrying in smaller batches. Keep the originals until you verify the copies.

## Installation and Wi-Fi recovery

- Setup checks the PC model, adapter hardware ID and Intel driver. Keep these checks enabled. Administrator privileges are required.
- Setup creates a local code signing certificate and adds its public certificate to the computer’s Trusted Root Certification Authorities and Trusted Publishers stores. It deletes the private key after signing. Setup also adds the WinAWDL proxy driver, an automatic Local System service and two inbound firewall rules restricted to the receiver and IPv6 link-local sources.
- In standby, Windows controls the adapter and the iPhone cannot discover the PC. Closing the window sends FeiTou to the tray. FeiTou tries to return the adapter about 5 seconds after a transfer or 4 minutes after inactivity. To release it sooner, click **Stop and restore Wi-Fi**.
- If Wi-Fi stays offline, quit FeiTou and run **FeiTou · Emergency Wi-Fi recovery** from Start. This disables the service. To uninstall, open **Installed apps** in Windows Settings.

## Development and testing

[Build and test](../BUILD.md) · [Components and sources](../THIRD_PARTY.md) · [License](../LICENSE)

FeiTou uses C# and WPF for the desktop app, Rust for the wireless service and C++ for the Intel adapter. Local IPv6 loopback tests checked the SHA-256 hashes of 17 simulated videos, a Chinese text file sent in reverse and a declined request. They do not test real-world wireless performance, driver changes, video conversion or network recovery.

FeiTou uses [nekodrop](https://github.com/zheznanohana/nekodrop) and other open-source components. The desktop client and local changes use GPL-2.0-only. Third-party components retain their own licenses. FeiTou is independent of Apple and has no Apple certification.
