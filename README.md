# Monitor PC

Aplicație pentru Windows, Linux și macOS care detectează componentele calculatorului și arată în timp real utilizarea,
temperaturile, frecvențele, consumul și viteza ventilatoarelor.

- Panou cu un card pentru fiecare componentă, inclusiv câte unul pentru fiecare placă video
- Widget mic, deasupra celorlalte ferestre, cu valorile alese în Preferințe
- Listă cu toți senzorii, cu minim și maxim
- °C sau °F, avertizare la temperatură, temă și culoare de accent preluate din sistem

## Descărcare

| Sistem | Fișier |
| --- | --- |
| Windows 10 sau 11, 64 de biți | [PcMonitor.exe](https://github.com/andreilicurici-stack/monitor-pc/raw/download/PcMonitor.exe) |
| Linux, 64 de biți (x86-64) | [MonitorPC-linux-x64.tar.gz](https://github.com/andreilicurici-stack/monitor-pc/raw/download/MonitorPC-linux-x64.tar.gz) |
| Mac cu procesor Apple (M1 sau mai nou), macOS 14+ | [MonitorPC-macos-arm64.zip](https://github.com/andreilicurici-stack/monitor-pc/raw/download/MonitorPC-macos-arm64.zip) |
| Mac cu procesor Intel, macOS 14+ | [MonitorPC-macos-x64.zip](https://github.com/andreilicurici-stack/monitor-pc/raw/download/MonitorPC-macos-x64.zip) |

Varianta pentru macOS este una de probă: pornește pe macOS 26 cu procesor Apple (testată pe un Mac virtual),
dar temperaturile, ventilatoarele și placa video nu au fost verificate pe un Mac real, iar varianta Intel nu a fost încă pornită.

Programul nu este semnat digital cu un certificat plătit, deci Windows și macOS afișează un avertisment la prima pornire.

## Folosire

**Windows.** Pornește `PcMonitor.exe` și acceptă drepturile de administrator. Fără ele, unele temperaturi și ventilatoare
nu pot fi citite. Pentru procesor și placa de bază este nevoie și de driverul [PawnIO](https://pawnio.eu/).

**Linux.** Dezarhivează și pornește `monitor-pc`, sau rulează o dată `./instaleaza.sh` ca să apară în meniul de aplicații.
Nu cere drepturi de administrator. Ventilatoarele plăcii de bază apar doar dacă sistemul are încărcat driverul lor
(`sudo sensors-detect` din pachetul `lm-sensors` îl găsește). Consumul procesoarelor Intel poate fi citit numai de root.
Pentru plăcile NVIDIA este nevoie de driverul NVIDIA, care aduce `nvidia-smi`.

**macOS.** Dezarhivează, mută `Monitor PC` în Applications și deschide-l. Prima dată macOS îl blochează: mergi în
System Settings, Privacy & Security, apasă **Open Anyway** și confirmă. Ce temperaturi apar depinde de modelul de Mac.

Setările se păstrează în `setari.json`, iar erorile în `erori.log`, în folderul `PcMonitor` din:

| Sistem | Setări | Erori |
| --- | --- | --- |
| Windows | `%APPDATA%` | `%LOCALAPPDATA%` |
| Linux | `~/.config` | `~/.local/share` |
| macOS | `~/Library/Application Support` | `~/Library/Application Support` |

## Compilare

Cu .NET SDK 10:

```sh
sh windows/publish.sh "$PWD/out"   # Windows
sh desktop/publish.sh "$PWD/out"   # Linux și macOS; cere și rcodesign și zip
```

Codul din `shared` este comun. `windows` folosește WPF, iar `desktop` folosește Avalonia.

## Opțiuni pentru testare

| Opțiune | Efect |
| --- | --- |
| `--demo` | valori inventate, fără hardware real |
| `--no-elevate` | nu cere drepturi de administrator (Windows) |
| `--theme light` sau `--theme dark` | ignoră tema sistemului |
| `--images FOLDER` | salvează toate paginile ca PNG și se închide |
| `--report FIȘIER` | scrie tot ce a detectat într-un fișier text și se închide |
| `--sysroot FOLDER` | citește senzorii dintr-o copie a folderelor `/proc` și `/sys` (Linux) |

## Biblioteci

Pe Windows, senzorii sunt citiți cu [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (licență MPL-2.0).
Pe Linux și macOS, ferestrele sunt desenate cu [Avalonia](https://github.com/AvaloniaUI/Avalonia) (licență MIT).
