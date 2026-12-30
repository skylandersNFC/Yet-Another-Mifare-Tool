## Linux Build & Run

### 1. Install prerequisites (Debian / Ubuntu)

```bash
sudo apt-get update
sudo apt-get install -y dotnet-sdk-8.0 libnfc-bin libnfc-dev pcscd
```

*(If your distro does not have `dotnet-sdk-8.0` in its default repo, use Microsoft's .NET 8 Linux install instructions first.)*

### 2. Configure NFC reader permissions

- Find your reader's USB Vendor ID and Product ID:

```bash
lsusb
```

  *(Example: ACR122U is typically `072f:2200`.)*

- Add a `udev` rule for your reader so non-root users can access it (replace `idVendor` and `idProduct` with your device's values if different):

```bash
echo 'SUBSYSTEM=="usb", ATTR{idVendor}=="072f", ATTR{idProduct}=="2200", MODE="0660", GROUP="plugdev", TAG+="uaccess"' | sudo tee /etc/udev/rules.d/99-nfc-reader.rules
```

- Reload `udev` rules and apply them (then unplug and re-plug the reader):

```bash
sudo udevadm control --reload-rules
sudo udevadm trigger
```

- If using a PN533 USB dongle and `libnfc` can't claim it, ensure conflicting kernel `nfc` / `pn533` / `pn533_usb` modules are blacklisted so they aren't grabbing the device.

- If your reader is not auto-detected cleanly, configure `libnfc.conf` for your device.

- Verify hardware detection before launching the GUI:

```bash
nfc-list
```

### 3. Build and run

From the repository root:

```bash
dotnet restore YetAnotherMifareTool/YetAnotherMifareTool.Avalonia/YetAnotherMifareTool.Avalonia.csproj
dotnet build -f net8.0 -c Release YetAnotherMifareTool/YetAnotherMifareTool.Avalonia/YetAnotherMifareTool.Avalonia.csproj
dotnet run --no-build -f net8.0 -c Release --project YetAnotherMifareTool/YetAnotherMifareTool.Avalonia/YetAnotherMifareTool.Avalonia.csproj
```
