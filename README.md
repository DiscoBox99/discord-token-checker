# DiscoBox: Discord Token Checker

![accounts](img/Screenshot_1.png)

Windows desktop app for running Discord token accounts at scale: import
token lists, keep them grouped and tagged, check their status through each
account's proxy, browse accounts in per-account Chrome profiles, and run
mass message tasks over the channels those accounts can post in.

## Features

- **Import and export Discord accounts** in different line formats (token,
  email:password:token, token:proxy and a few more), dry-run before apply
- Groups and tags, scope filter, mass actions over the current selection
- **Per-account proxy** (manual) or a shared pool, HTTP and SOCKS5; sticky
  sessions synthesized for rotating residential lines
- **Status checks and account stats** (servers, sendable channels, friends)
  against Discord REST through the account proxy
- Tasks with a worker pool, per-account runs, live trace and retry of failed runs
- **Mass sender**: discovers guilds the account is in, computes effective
  channel permissions from roles and overwrites, shuffles targets, random
  delays between sends, 429 backoff, aborts the run on captcha
- Template pools: named text lists, shuffled-bag random pick per send
- Send safety: optional daily cap per account and cooldown between send
  runs, natural mode (read the channel and post a typing indicator before
  each message)
- **Live account browsing through Chrome** with GOST proxy manager as relay;
  per-account Chrome profile stored as a ZIP, one session at a time
- Logger tab tails the app log; tokens and proxy creds are masked at write time
- All storage lives in %AppData%\DiscoBox

## Token checking

Checks go out through the account's own proxy, so Discord sees the same IP
the account usually sits on. A check hits the users/@me endpoint and maps
the answer to a status; fetch_stats adds the account's servers, sendable
channels and friends. Select a few rows or the whole list and hit Check:
results land in the table and survive restarts.

## Account management

Lines come in as token, email:password:token, token:proxy and a few more
shapes; Analyze shows a dry run before anything is stored. Accounts live in
groups with tags and a scope filter, so a task or a check touches only the
slice you selected. Proxies are manual per account or drawn from a pool at
run time, HTTP and SOCKS5 both.

## Token login in Chrome

Open in Chrome unpacks the account's profile (a zip under %AppData%\DiscoBox)
into a user-data dir, starts Chrome behind a local proxy relay and injects
the session token into the page, so the account is logged in without a
password. If Discord rotates the token during the session, the app stores
the new one back. One session at a time: two browsers on one profile zip
end badly.

## Stack

- .NET 8, WPF
- Plain Discord REST with user tokens (no Discord.Net, no browser automation for sending)
- [PuppeteerSharp](https://github.com/hardkoded/puppeteer-sharp) for session token injection
- Chrome user-data and proxy startup flags to specify session folder and local proxy
- [GOST](https://github.com/go-gost/gost) for relaying a local proxy to a remote one with auth

## Requirements

- Windows 10/11 x64 with .NET 8 (release zips are self-contained)
- Private HTTP/SOCKS5 proxies and Discord tokens
- Optional if you want account browsing: Google Chrome and GOST

## Install

Get the self-contained zip from the [Releases page](../../releases),
unpack, run DiscoBox.exe.

Also you can build from source:

    dotnet build src/DiscoBox.sln
    src\DiscoBox.App\bin\Debug\net8.0-windows\DiscoBox.exe

## First run
0. Install Google Chrome and download latest [GOST](https://github.com/go-gost/gost/releases/) binaries
1. Go to Settings tab and point the Chrome path (the Detect button finds it usualy) and
    gost.exe if you use authenticated proxies.
2. Proxies tab: Add proxy, one line per proxy, lists accepted.
3. Accounts tab: Import, paste your lines, Analyze for the dry-run, then Import.
4. Select accounts and hit Check. Double-click a row for the account card,
    Open in Chrome lives there and in the right-click menu.
5. Actions tab: pick an action and a selection, for sends choose own text or
    a template pool, then Create task. The Tasks tab shows runs and the live
    trace while it works.

## Notes

- All actions with accounts must be done using proxy. Im using paid private proxies with authentication and set them manually for each account. Also maybe you can set pool of paid proxies. **Do not use public/free proxies** - account can be deauthorized or banned.
- We need GOST manager to setup local proxy for Chrome and relay local proxy to remote with authentication. Google Chrome doesnt support proxy with auth.
- Discord rotates the token when you log in by hand in the browser. The app
  watches the open session and stores the rotated token back, but the old
  token is dead either way.
- One Chrome session at a time, on purpose: profiles are zip archives and
  two browsers on one archive end badly
- A captcha on any Discord answer means the account is flagged; the send run
  stops there instead of retrying. Retries on a flagged account finish it.
- Send tasks touch every guild the account belongs to unless you set a guild
  filter in the builder. Scope your runs, fresh accounts in foreign
  communities are the fastest way to lose them.

## License

MIT
