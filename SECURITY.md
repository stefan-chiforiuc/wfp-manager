# Security policy

## Supported versions

Only the [latest release](https://github.com/stefan-chiforiuc/wfp-manager/releases/latest) receives security fixes.

## Reporting a vulnerability

Please don't open a public issue. [Report it privately on GitHub](https://github.com/stefan-chiforiuc/wfp-manager/security/advisories/new) and include:

- the WFP Manager and Windows versions,
- the steps to reproduce the problem,
- what an attacker could do, and what access they need first.

Remove personal data from any logs or snapshots you attach: they can contain user names, SIDs, application paths and IP addresses.

This project is maintained in spare time, so response times vary.

## Known limitations

WFP Manager always runs as administrator. These limitations are known and documented:

- **The data folder is trusted.** Filter backups in `data\disabled` are not signed or checked for tampering. Anyone who can write to the data folder (or to the location in `WFPMANAGER_DATA`) can change what is added to WFP when a filter is re-activated. Keep the app and its data in a folder that only administrators can write to.
- **The exe unpacks native libraries when it starts.** The single-file build extracts them to `%TEMP%\.net` by default, which programs running as the same user can usually write to.
- **Releases are not code-signed.** `SHA256SUMS.txt` detects a corrupted or altered download, but it doesn't prove who published it.

Reports that show an impact beyond these limitations are welcome.
