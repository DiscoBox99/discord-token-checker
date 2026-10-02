# DiscoBox Profile Manager

Windows desktop app for managing Discord accounts: import token lists,
keep them grouped and tagged, check their status through the account
proxy, and open any account in its own Chrome profile behind a proxy
bridge.

Built this because juggling tokens, proxies and browser profiles in text
files stopped being manageable past a couple dozen accounts.

## What it does

- account import from paste or file with format auto-detect (token,
  email:password:token, token:proxy and a few more), dry-run report before
  anything touches storage
- groups and tags, scope filter, mass actions over the current selection
- status check against Discord REST through the account proxy:
  valid, invalid, locked, rate-limited
- proxy pool with http, https and socks5 lines; lines that fail checks get
  marked dead and stop being handed out
- per-account Chrome profile stored as a zip, opened behind a gost bridge
  with token injection into the page, one session at a time
- tasks with a worker pool, live trace and retry of failed runs
- storage lives in %AppData%\DiscoBox; tokens and proxy credentials are
  masked in every log line

## Requirements

- Windows 10/11 x64 with .NET 8 (release zips are self-contained)
- Google Chrome for account sessions
- gost.exe if your proxies carry login/password, Chrome wont send proxy
  auth from flags on its own

## Install

Download the self-contained zip from the Releases page, unpack, run
DiscoBox.ProfileManager.exe.

From source:

    dotnet build src/DiscoBox.sln
    src\DiscoBox.ProfileManager\bin\Debug\net8.0-windows\DiscoBox.ProfileManager.exe

## First run

1. Settings: point the Chrome path (the Detect button finds it usualy) and
   gost.exe if you use authenticated proxies.
2. Proxies: Add proxy, one line per proxy, lists accepted.
3. Accounts: Import, paste your lines, Analyze for the dry-run, then
   Import.
4. Select accounts and hit Check. Double-click a row for the account card,
   Open in Chrome lives there and in the right-click menu.

## Notes and rough edges

- Discord rotates the token when you log in by hand in the browser. The app
  watches the open session and stores the rotated token back, but the old
  token is dead either way.
- one Chrome session at a time, on purpose: profiles are zip archives and
  two browsers on one archive end badly
- task history and per-job logs are capped at 20 entries so the data folder
  stays small over months of use

## License

MIT
