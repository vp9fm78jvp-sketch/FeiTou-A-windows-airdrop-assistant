[简体中文](../README.md) · [English](README.en.md) · [Русский](README.ru.md) · [Español](README.es.md) · [Português](README.pt-PT.md) · [Français](README.fr.md) · [Deutsch](README.de.md) · [日本語](README.ja.md) · [한국어](README.ko.md) · [繁體中文](README.zh-TW.md)

# FeiTou 1.3.1 · AirDrop for Windows

Share files, photos, videos and text between Windows and an iPhone. On the phone, use **Share → AirDrop**. No QR code, website or extra iPhone app is required.

> [!WARNING]
> This is an experimental third-party client. Transfers with a real iPhone have yet to be verified. It requires **Windows 11 x64** and a compatible Intel, Realtek or MediaTek PCI Wi-Fi adapter. Starting AirDrop temporarily switches the wireless driver. **Wi-Fi, Clash Party, downloads or Remote Desktop may disconnect.** Review the [installation notice](../installer/Notice.en.txt) before installing.

<p align="center">
  <img src="idle.en.png" width="45%" alt="FeiTou in standby" />
  <img src="invite.en.png" width="45%" alt="Confirmation for two incoming videos" />
</p>

<p align="center"><sub>Offline preview with a simulated device and request</sub></p>

## Choose a language

Open the globe menu in the upper right to switch instantly between the ten languages listed above. FeiTou remembers your choice for your Windows account. On first launch it uses the Windows display language, falling back to English if unavailable. Setup has its own language selector. Changing the interface language keeps the PC name shown on your iPhone unchanged.

## Built-in compatibility check and upgrades

Setup checks this PC automatically without installing drivers or switching Wi-Fi during the check. Choose **Copy results** or **Check again**. After installation, select **Check device** in the main FeiTou window. No separate tool is needed.

To upgrade, end the transfer session and click **Quit FeiTou** at the bottom right of the old window. Closing the window only sends it to the tray. Uninstall the old version in Windows Settings and run the new full installer.

## Send from iPhone to PC

1. Enable Wi-Fi and Bluetooth on both devices. Turn off Personal Hotspot. In FeiTou, click **Start AirDrop** and wait for **Ready to receive**.
2. In Photos or Files, tap **Share → AirDrop**, then select the PC name shown in FeiTou.
3. Check the sender and file count, then click **Accept and save**. Find your files in `%USERPROFILE%\Downloads\飞投接收`.

## Send from PC to iPhone

1. Set AirDrop to **Everyone for 10 Minutes** on your iPhone and keep the screen awake. Click **Start AirDrop** on the PC. You can search before choosing files.
2. The **Receiving devices** section is always visible under **Send to iPhone**. **Click your iPhone’s name** even if it is the only phone listed. If it is missing, click **Refresh**.
3. Drag files into FeiTou or paste text or a link. Click **Send** and accept the transfer on your iPhone. Plain text is sent as a UTF-8 text file.

Select several files with **Add files** or drag them in together or in batches. The list shows the total count. Click **×** to remove one item or **Clear all** to empty the list. Your original files stay intact.

FeiTou does not support Apple Account authentication, Contacts Only mode or AirDrop codes. See [Apple’s AirDrop guide](https://support.apple.com/119857) for iPhone settings.

## If the iPhone keeps waiting

Cancel the pending request on the iPhone, then click **Refresh** in FeiTou. This restarts only the app’s transfer engine and leaves the Wi-Fi adapter as it is. Wait for **Ready to receive** before selecting the PC again on the iPhone.

| FeiTou status | What to do |
| --- | --- |
| Ready to receive | The PC has not received a connection yet. Bring the devices closer and check Bluetooth on both. |
| Waiting for files | The phone has connected but has not sent a file request. Give it time to prepare videos. |
| Incoming request | Review the request on the PC. Decline unexpected files or senders. |
| Waiting for transfer | The request was accepted but no data has arrived. Keep the screen awake, open the original on your phone and try one photo. |

If the problem persists, choose **Compatibility mode** to use channel 6. Choose **Retry auto** to restore automatic channel selection. **Switching modes interrupts the wireless connection.**

Transfers cannot resume across sessions. Check which files were saved before retrying in smaller batches. Keep the originals until you verify the copies.

## Installation and Wi-Fi recovery

- Setup requires administrator privileges. It automatically checks the Wi-Fi adapter against 35 PCI hardware IDs. Compatibility also depends on the subsystem ID for some cards, the driver and the firmware. Setup stops if it finds no matching adapter or multiple candidates. USB Wi-Fi adapters are unsupported.
- Setup creates a local code signing certificate and adds its public certificate to the computer’s Trusted Root Certification Authorities and Trusted Publishers stores. It deletes the private key after signing. Setup also adds the WinAWDL proxy driver, an automatic Local System service and two inbound firewall rules restricted to the receiver and IPv6 link-local sources.
- In standby, Windows controls the adapter and the iPhone cannot discover the PC. Closing the window sends FeiTou to the tray. FeiTou tries to return the adapter about 5 seconds after a transfer or 4 minutes after inactivity. To release it sooner, click **Stop and restore Wi-Fi**.
- If Wi-Fi stays offline, quit FeiTou and run **FeiTou · Emergency Wi-Fi recovery** from Start. This disables the service. To uninstall, open **Installed apps** in Windows Settings.

## Development and testing

[Build and test](../BUILD.md) · [Components and sources](../THIRD_PARTY.md) · [License](../LICENSE)

FeiTou uses C# and WPF for the desktop app, Rust for the wireless service and C++ for the Intel adapter. Local IPv6 loopback tests checked the SHA-256 hashes of 17 simulated videos, a Chinese text file sent in reverse and a declined request. They do not test real-world wireless performance, driver changes, video conversion or network recovery.

FeiTou uses [nekodrop](https://github.com/zheznanohana/nekodrop) and other open-source components. The desktop client and local changes use GPL-2.0-only. Third-party components retain their own licenses. FeiTou is independent of Apple and has no Apple certification.
