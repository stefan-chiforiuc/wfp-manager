# WFP Manager

[![CI](https://github.com/stefan-chiforiuc/wfp-manager/actions/workflows/ci.yml/badge.svg)](https://github.com/stefan-chiforiuc/wfp-manager/actions/workflows/ci.yml)
[![Release](https://github.com/stefan-chiforiuc/wfp-manager/actions/workflows/release.yml/badge.svg)](https://github.com/stefan-chiforiuc/wfp-manager/actions/workflows/release.yml)

A portable Windows app for inspecting and controlling the **Windows Filtering Platform** (WFP): browse every filter, layer, sublayer, provider, callout and provider context; see **who** changes filters; **deactivate / activate** filters; take **snapshots** and diff them to see exactly what an application changed; and view/change **filter engine options**.

Built with .NET 10 WPF (Fluent theme), CsWin32-generated P/Invoke into `fwpuclnt.dll`, CommunityToolkit.Mvvm and the .NET generic host.

> [!WARNING]
> WFP Manager runs as administrator and changes the filters that Windows Firewall, VPNs and security software rely on. Deactivating a filter **deletes it from the system** after saving a backup, and some filters can't be restored by this app (see [How deactivate / activate works](#how-deactivate--activate-works)). It can expose your computer or cut its network connection. Try it on a test machine first, and only change filters you understand. The software comes with [no warranty](LICENSE).

## Download

Grab `WfpManager-<version>-win-x64.exe` from the [Releases](https://github.com/stefan-chiforiuc/wfp-manager/releases) page (checksums in `SHA256SUMS.txt`). It's a single self-contained file for Windows 10/11 x64, with no .NET install needed.

The exe is **not code-signed**, so Windows SmartScreen may warn about an unknown publisher. Download it only from the Releases page, and compare its hash with the matching line in `SHA256SUMS.txt` before you run it:

```powershell
(Get-FileHash .\WfpManager-<version>-win-x64.exe -Algorithm SHA256).Hash.ToLower()
```

This detects a corrupted or altered download, but it doesn't prove who published it. You can also [build it from source](#build-from-source).

## Build from source

```powershell
dotnet publish src/WfpManager.App -p:PublishProfile=Portable
# -> artifacts\portable\WfpManager.exe  (single self-contained file, no install)
```

Copy `WfpManager.exe` to a folder that only administrators can write to (see [Where to keep it](#where-to-keep-it)) and run it. It asks for elevation, since the Base Filtering Engine and the Security log require administrator rights. All state is kept in a `data\` folder next to the exe (`WFPMANAGER_DATA` overrides the location):

| Folder | Contents |
|---|---|
| `data\disabled` | Full definitions of deactivated filters (JSON), used to re-activate them |
| `data\snapshots` | Saved snapshots |
| `data\exports` | Default location for exported diffs |
| `data\logs` | Daily log files |

### Where to keep it

The app runs as administrator and trusts the files in `data\`. If other programs can write to that folder, they could alter a saved filter that you later re-activate, or replace the exe itself. Keep the app in a folder that only administrators can write to, such as `C:\Program Files\WfpManager`, and not in Downloads, on the desktop or on a shared drive. If you set `WFPMANAGER_DATA`, the same applies to that folder. If you run it from a USB stick, check a filter's conditions on the *Disabled filters* page before you activate it.

Snapshots, backups, exports and logs can contain user names, SIDs, application paths and IP addresses. Review them before you share them, for example in a GitHub issue.

## Pages

- **Filters**: all filters with search (`id:1234`, `key:{guid}`, free text over name/app/layer/provider), layer/action/provider facets, decoded conditions (IP addresses, app paths, protocols, SIDs), owner and SDDL. Live add/delete notifications (`FwpmFilterSubscribeChanges0`) auto-refresh the list.
- **Disabled filters**: filters deactivated by this app. **Activate** re-adds them with the same GUID key.
- **Who changed (audit)**: enables the *Filtering Platform Policy Change* audit subcategory (and *Other Policy Change Events*, under which event 5447 is documented). It then reads or watches Security events 5440-5450, resolving the process (including the services hosted in a `svchost.exe`) and the user behind each change.
- **Snapshots & diff**: take a *before* snapshot, run or install an app, then compare with the live state or an *after* snapshot. You get added/removed/modified objects with field-level changes, and audit events from that time window are matched to each change ("Changed by"). Export as JSON or CSV.
- **Network events**: recent drops (or allows) from `FwpmNetEventEnum5` with the filter responsible. *Show filter* jumps to it.
- **Layers / Sublayers / Providers / Callouts / Provider contexts**: searchable lists.
- **Settings**: filter engine options (net event collection and keywords, IPsec connection monitoring, packet queuing, transaction watchdog), plus theme and data folder.

## How deactivate / activate works

WFP has no "disabled" switch for filters (`FWPM_FILTER_FLAG_DISABLED` is set only by BFE itself). Deactivating therefore:

1. reads the filter (`FwpmFilterGetByKey0`) and its security descriptor,
2. writes the full definition to `data\disabled\{key}.json` (atomically). If that fails, nothing is deleted,
3. deletes the filter inside a transaction.

Activating rebuilds the native `FWPM_FILTER0` from the backup and adds it in a transaction with the same key. It tries the original security descriptor first and falls back to the default one.

**Limitation:** filters created by another program's *dynamic* session that reference that session's objects (most notably **Windows Defender Firewall / MPSSVC** filters and their provider context) cannot be re-added from another session. WFP returns `FWP_E_WRONG_SESSION`. The app warns about this before deactivating such filters and explains it if activation fails. The owner re-creates them when it re-applies its policy (for the firewall: disable and re-enable the rule, or reboot).

## Notes

- The app enumerates with no template, so it lists slightly more filters than `netsh wfp show filters` (e.g. callout and boot-time filters that netsh omits by default).
- Auditing is off by default in Windows. Without it, *Who changed* has no data, but snapshots and diffs still work.

## CI / releases

- **CI** (`.github/workflows/ci.yml`): every push/PR to `main` restores, builds, runs the tests (including the read-only live WFP tests, since hosted Windows runners are elevated) and uploads the portable exe as an artifact.
- **Release** (`.github/workflows/release.yml`): pushing a tag `vX.Y.Z` runs the tests, publishes the exe with that version stamped in, and creates a GitHub release with the `.exe`, a `.zip` (exe + README + LICENSE + third-party notices), the license files and `SHA256SUMS.txt`. Tags with a suffix (`v0.2.0-beta.1`) become pre-releases.

```powershell
git tag v0.1.1; git push origin v0.1.1
```

- **Dependabot** keeps NuGet packages and Actions up to date weekly.

## Development

```powershell
dotnet build WfpManager.slnx
dotnet test --project tests/WfpManager.Core.Tests          # live engine tests run when elevated
$env:WFPMANAGER_LIVE_WRITE_TESTS = 1                        # opt-in: add/deactivate/activate a temporary TEST-NET filter
```

| Project | Purpose |
|---|---|
| `src/WfpManager.Core` | CsWin32 interop (`NativeMethods.txt`), WFP session/marshalling, snapshot diff, backups, audit service |
| `src/WfpManager.App` | WPF UI (MVVM, generic host, Fluent `ThemeMode`) |
| `tools/make-icon.ps1` | Regenerates `src/WfpManager.App/Assets/app.ico` (all sizes drawn natively) |
| `tests/WfpManager.Core.Tests` | xUnit v3 on Microsoft.Testing.Platform: value/filter marshalling round-trips, diff, audit XML parsing, live engine tests |

## Security

Please report vulnerabilities privately, as described in [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE). The released exe bundles third-party components, listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
