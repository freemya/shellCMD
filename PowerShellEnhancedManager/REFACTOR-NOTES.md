# SHELL source cleanup / refactor preview

This branch is a safe cleanup and build-preview pass for
`PowerShellEnhancedManager/src`.

## What changed

- Removed tracked `bin/` and `obj/` build output from the source tree.
- Removed timestamped source backups from the active source directory.
- Added repository-wide .NET/runtime-data ignore rules.
- Added a Windows x64 self-contained publish workflow. The ZIP contains the
  standalone SHELL executable and runtime files.

## Runtime and privacy

The application persists task history and command output. Those files are
runtime state, not source code, and must remain outside version control.
Do not commit real `data/history.json`, settings, logs, or published output.

## Security review notes

The application is explicitly a PowerShell command runner. It launches
Windows PowerShell and uses `Invoke-Expression` for commands entered by its
operator; this is expected functionality but means commands execute with the
current session's privileges. The administrator mode starts an elevated helper
and communicates over a per-session named pipe with a random nonce. Treat
administrator mode as a high-privilege boundary and only run commands you trust.

No unrelated network downloader, remote payload loader, or credential-stealing
behavior was identified in the source files reviewed for this cleanup. This is
a source-level review, not a malware scan or a formal security audit.

## Build

GitHub Actions builds on `windows-latest` using .NET 10 and publishes a
self-contained `win-x64` single-file application. A successful CI build does
not replace a Windows desktop launch and interaction test.
