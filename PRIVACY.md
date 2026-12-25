# TwinPanel Privacy Policy

*Version française : [CONFIDENTIALITE.md](CONFIDENTIALITE.md)*

Last updated: 25 December 2026. Applies to TwinPanel on Windows (installed or portable) and on Linux.

## In short

- TwinPanel has no advertising, no usage statistics and no tracking, and it requires no TwinPanel account.
- The author runs no server that receives your data. The program never sends your files, passwords, settings or logs to the author.
- TwinPanel only connects to GitHub (updates, download count) and to the servers you choose yourself.

## Who is responsible

TwinPanel is a free personal project by Georges Christophe (chrypox), in Belgium. Contact: **admin@chrypox.be**.

## What leaves your computer

### GitHub: updates and download count

| When | What happens |
|---|---|
| At startup, once a day at most, **only if you agreed to it** | TwinPanel reads the public list of releases |
| When you click "Check for updates" | The same request |
| When you accept an update | TwinPanel downloads the files of the new version |
| When you open "About" | TwinPanel reads the total number of downloads |

These requests use HTTPS. They contain the name "TwinPanel", but no personal identifier and nothing about your files or settings. As with any Internet connection, GitHub sees your IP address. The author does not receive it: the author only sees the total number of downloads of each file.

GitHub processes this data under its own [privacy statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).

### Your servers (SFTP, SCP, FTP, FTPS, WebDAV, SSH terminal)

When you open a connection, TwinPanel sends the chosen server what it needs: your user name, your password or proof that you hold the key (the private key itself is not sent), your commands and the files you transfer. Everything goes to that server, through the jump host or proxy you may have configured, and never through the author. Whoever runs the server is responsible for what they do with it.

**Warning:** plain FTP and WebDAV over HTTP are not encrypted. Your password and files can be read on the network. Prefer SFTP, SCP, FTPS or WebDAV over HTTPS.

If you set up automatic synchronisation, it also copies files to the server or folder you chose, while TwinPanel is open.

### "Report a bug"

This button prepares a report: TwinPanel version, system, environment, changed settings and lines from the activity log. Once you agree, it copies the report to the clipboard and opens a pre-filled GitHub page in your browser. **The content of that page is therefore transmitted to GitHub as soon as it opens**, but nothing is published until you click "Create". A published report is visible to everyone: read it through first.

### What you start yourself

Sharing a file, opening a link, opening a file in another program or running a command passes data to the program or service you chose, under its own rules. Likewise, a configuration synchronisation file placed in an online folder (Nextcloud, OneDrive…) is uploaded by that service, not by TwinPanel.

## What stays on your computer

Everything is in a single folder: `%APPDATA%\TwinPanel` on Windows, `~/.config/TwinPanel` on Linux, `Data` next to the program for the portable version. "About" shows the folder in use.

| Data | Protection | Kept for |
|---|---|---|
| Settings, tabs, folder history, synchronisation profiles | Not encrypted | Until you delete them |
| Connections (address, user name, notes) and known servers | Not encrypted, no passwords | Until you delete them |
| Saved passwords, private keys and secret commands | Encrypted vault | Until you delete them |
| Operations log (file names and paths, connection names) | Not encrypted | 90 days |
| Activity log | Designed to contain no path, file or server name, user name or password | 60 days, 50 MB at most |
| `crash.log` (unexpected errors; an error message may mention a path) | Not encrypted; also next to the program where possible | Until you delete it |

TwinPanel also creates working copies in the system's temporary folder, for example to open a file from a server or an archive. Some may remain after closing; you can delete the `TwinPanel` folder found there.

### Passwords and keys

- A password is only saved if you ask for it.
- The vault is encrypted and tied to your Windows account or to your Linux desktop keyring. A master password can be added; it is mandatory in the portable version, and on Linux without a keyring.
- The author can neither read your vault nor recover your master password.
- Exported connections and settings backups contain no password saved in the vault. The synchronisation file can contain them, if you choose so: it is fully encrypted with your passphrase.
- A terminal command saved without the "Secret" box is kept in plain text: do not put a password in it.

## Your choices

- **Updates:** turn the automatic check on or off in Options → Updates.
- **Passwords:** do not save them, add a master password, or empty the vault.
- **Connections and profiles:** edit or delete them at any time.
- **Logs:** close TwinPanel, then delete the `journaux` folder, `operations-journal.jsonl` or `crash.log`.
- **Erase everything:** close TwinPanel, then delete its settings folder. Uninstalling does not remove it. On Linux, also delete the TwinPanel entry in your keyring. Finally, remember any backups, exports and synchronisation files you created elsewhere.

## If you contact the author

If you write by email or on GitHub, the author receives what you send (your address or GitHub name, and your message). It is only used to reply to you and improve TwinPanel, and is never sold. Public messages on GitHub stay online until they are deleted; an email is kept for as long as the exchange requires.

You can ask to see, correct or erase this data by writing to **admin@chrypox.be**. You can also contact the data protection authority of your country (in Belgium: [Data Protection Authority](https://www.dataprotectionauthority.be)).

## Changes

If TwinPanel changes the way it handles data, this page will be updated with a new date. Earlier versions remain visible in the GitHub history.
