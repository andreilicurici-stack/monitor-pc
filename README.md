# Monitor PC

Aplicație pentru Windows care detectează componentele calculatorului și arată în timp real utilizarea,
temperaturile, frecvențele, consumul și viteza ventilatoarelor.

- Panou cu un card pentru fiecare componentă, inclusiv câte unul pentru fiecare placă video
- Widget mic, deasupra celorlalte ferestre, cu valorile alese în Preferințe
- Listă cu toți senzorii, cu minim și maxim
- °C sau °F, avertizare la temperatură, temă și culoare de accent preluate din Windows

## Descărcare

[Descarcă PcMonitor.exe](https://github.com/andreilicurici-stack/monitor-pc/raw/download/PcMonitor.exe) (Windows 10 sau 11, 64 de biți).
Nu este nevoie de instalare. Programul nu este semnat digital, deci Windows poate afișa un avertisment la prima pornire.

## Folosire

Pornește `PcMonitor.exe` și acceptă drepturile de administrator. Fără ele, unele temperaturi și ventilatoare
nu pot fi citite. Pentru procesor și placa de bază este nevoie și de driverul [PawnIO](https://pawnio.eu/).

Setările se păstrează în `%APPDATA%\PcMonitor\setari.json`, iar erorile în `%LOCALAPPDATA%\PcMonitor\erori.log`.

## Compilare

Cu .NET SDK 10, pe Windows sau Linux:

```sh
sh publish.sh out
```

Rezultatul este un singur fișier, `out/PcMonitor.exe`.

## Opțiuni pentru testare

| Opțiune | Efect |
| --- | --- |
| `--demo` | valori inventate, fără hardware real |
| `--no-elevate` | nu cere drepturi de administrator |
| `--theme light` sau `--theme dark` | ignoră tema din Windows |
| `--images FOLDER` | salvează toate paginile ca PNG și se închide |
| `--report FIȘIER` | scrie tot ce a detectat într-un fișier text și se închide |

## Biblioteci

Senzorii sunt citiți cu [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (licență MPL-2.0).
