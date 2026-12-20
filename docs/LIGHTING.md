# Optional lighting

[Setup](SETUP.md) · [Operations and recovery](OPERATIONS.md) · [Hardware test results](PILOT.md#startup-and-recovery)

Linux hosting works without lighting hardware. HWM uses two independent providers. You can run either one or both.

| What you want to control | What HWM needs |
| --- | --- |
| Case, motherboard and headers | The ASUS Aura SDK and a running `LightingService`. Only the zones the SDK exposes are available. |
| Selected USB keyboards and mice | The [OpenRGB integration](#set-up-openrgb) with distinct device names and both **Static** and **Off** modes. |

HWM does not install hardware drivers. A listed position can control several lights or an unused output. Other motherboard brands, individual LED layouts and additional peripheral models need hardware validation. The [test results](PILOT.md) describe the machines checked so far.

## Identify lights and save a profile

Use **Install service** in Linux setup first. You can also [install the service from PowerShell](OPERATIONS.md#manage-the-windows-service) without creating a VM. Open **Lighting** and approve the administrator prompt. Settings apply to the whole PC.

![Lighting window with Identify next, Toggle always off, the desktop color and Apply and save highlighted](images/lighting.png)

1. Choose **Identify next**. On Aura, one position turns white for four seconds and the others go dark. Hover over tiles to see their original labels. Hold Ctrl or Shift to select several lights, then choose **Identify** to test them together. A generic LED number describes a controller position. Use the visible response to map it.
2. To label a set, enter a group name and choose **Set group**. Use **Select group** to recall it. Select any lights you want to keep dark and choose **Toggle always off**. Identification skips excluded lights.
3. Enter a six-digit desktop color such as `#FFCCAF`.
4. Choose **Apply & save**. The color applies to **every listed light on that provider** except the excluded ones. Sign out of Windows to check blackout. On sign-in, the enabled lights should return to their saved color.

If the device order or count changes, scan again and check the mapping before saving. **Use vendor control** clears the Aura profile and returns control to the vendor. A different RGB application can override HWM while it owns a device.

## Set up OpenRGB

1. Install the HWM service from this release. Get the official [OpenRGB 1.1 portable ZIP for Windows x64](https://openrgb.org/releases.html). Keep the original ZIP.
2. Use a dedicated OpenRGB configuration. Enable HID safe mode and disable every detector except the specific USB keyboard and mouse models you want. Save the configuration and close OpenRGB.
3. In an elevated Windows PowerShell window, open the extracted HWM folder. Supply paths to the original ZIP and the complete OpenRGB settings file. Keep those local files private.

```powershell
$archivePath = Read-Host 'Full path to the OpenRGB ZIP'
$settingsPath = Read-Host 'Full path to OpenRGB.json'
.\OpenRGB.ps1 Enable -Archive $archivePath -Settings $settingsPath
.\Hwm.exe --check-lights openrgb | ConvertFrom-Json
```

HWM verifies the archive and detector list, then installs a dedicated copy under Program Files. It imports the detector selection and uses the CLI. A limited scheduled task runs under the installing account at startup using Windows S4U, so it can handle USB lighting after sign-out. No SDK server is needed.

4. Reopen **Lighting** and select **Peripherals** if needed. HWM opens this provider first when Aura is offline and OpenRGB is configured. Each supported device has one tile. **Save a color before identifying peripherals** so HWM can restore it. Peripheral colors use 50% brightness and have their own exclusions.
5. To stop, choose **Stop managing**. The last device color stays in place. Run `.\OpenRGB.ps1 Disable` to remove the scheduled task and detector selection. Service removal also disables this integration. Its portable files remain available for reuse.

## If the case stays lit

- **No Aura SDK** — Check the vendor software for your hardware. You can skip Aura entirely. To count the zones HWM can see, run `.\Hwm.exe --check-lights | ConvertFrom-Json` in the extracted folder. An unavailable scan exits with code 1.
- **After startup** — The controller waits for one minute of Windows uptime and allows the ASUS service 30 seconds to initialize. Firmware effects may show during this interval.
- **Scan unavailable** — Open Windows Services and check **ASUS AURA SYNC lighting service** (`LightingService`). Start it if stopped, allow time for initialization and select **Scan again**. Check Windows Application event 104 under **HwmPortable**.
- **Worker recovery** — HWM runs Aura separately from Linux control. If the SDK blocks the loop for two minutes, the worker exits. The controller retries after 30 seconds. A stopped vendor service may still need manual recovery. HWM leaves the vendor’s startup and recovery settings alone.
