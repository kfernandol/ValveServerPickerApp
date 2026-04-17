# ValveServerPickerApp

A Windows desktop application that lets you choose which Valve game servers you connect to by managing Windows Firewall rules — effectively blocking unwanted regions at the OS level.

Supports **Team Fortress 2** and **Counter-Strike 2**.

---

## Features

- **Live server list** — fetches servers in real time from the Steam SDR (Steam Datagram Relay) API
- **Ping monitoring** — continuously measures latency to each server with color-coded indicators
  - Green: ≤ 75 ms
  - Yellow: ≤ 120 ms
  - Red: > 120 ms
  - Gray: timeout
- **Region filtering** — filter servers by continent or search by name/location
- **Firewall management** — creates outbound Windows Firewall rules to block unselected servers at the OS level
- **State persistence** — restores your previous server selection on the next launch
- **Admin privilege detection** — gracefully disables firewall features when not running as administrator

---

## Requirements

| Requirement | Version |
|---|---|
| OS | Windows 10 / 11 |
| .NET SDK | 9.0 or later |
| Privileges | Administrator (for firewall rules) |

---

## Build & Run

```bash
# Clone the repository
git clone https://github.com/KFernandoL/ValveServerPickerApp.git
cd ValveServerPickerApp

# Restore dependencies
dotnet restore

# Build (Release)
dotnet build -c Release

# Run
dotnet run --project ValveServerPicker
```

Or open `ValveServerPicker.sln` in **Visual Studio 2022** and press `F5`.

> The application requires **administrator privileges** to create and remove Windows Firewall rules. If launched without elevation, server selection will work but firewall rules will not be applied.

---

## How It Works

1. On startup the app queries the Steam API for the current SDR server list for the selected game.
2. Servers are grouped by region and displayed with live ping readings.
3. When you toggle the service **ON**, outbound firewall rules are created for every server you did **not** select, preventing your game client from routing traffic through those servers.
4. On the next launch the app reads the existing firewall rules and restores your previous selection automatically.

---

## Tech Stack

| Layer | Technology |
|---|---|
| UI | WPF (.NET 9, Windows) |
| UI Controls | [WPF-UI](https://github.com/lepoco/wpfui) v4 |
| MVVM | [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) v8 |
| DI / Hosting | Microsoft.Extensions.Hosting v9 |
| Firewall API | [WindowsFirewallHelper](https://github.com/falahati/NetworkComms.Net) v2.2 |
| HTTP | Microsoft.Extensions.Http (HttpClientFactory) |

---

## Project Structure

```
ValveServerPickerApp/
├── ValveServerPicker/
│   ├── Views/              # XAML windows and pages
│   ├── ViewModels/         # MVVM view models (CommunityToolkit)
│   ├── Models/             # Data models (ServerItem, ServerEndpoint, …)
│   ├── Services/           # Business logic (Steam API, Ping, Firewall)
│   ├── Converters/         # XAML value converters
│   ├── Behaviors/          # XAML attached behaviors
│   └── Styles/             # Shared XAML resource dictionaries
└── ValveServerPicker.sln
```

---

## License

This project is licensed under the [MIT License](LICENSE.txt).
