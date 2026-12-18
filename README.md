# Spicetify Update 2.0 (Windows)

A lightweight helper tool that automatically runs `spicetify update` for Spotify Desktop on Windows.

> **Security Note:** This is a custom, unsigned utility. You can inspect the complete source code in the `src` folder before running it.

---

## Prerequisites

Make sure **Spotify Desktop** and **Spicetify** are already installed. You can quickly verify this by pasting each path below into the File Explorer address bar:

| Path | Required File |
| :--- | :--- |
| `%APPDATA%\Spotify` | `Spotify.exe` |
| `%LOCALAPPDATA%\spicetify` | `spicetify.exe` |

---

## Installation

1. Extract the `.zip` archive and copy the entire **`SpicetifyUpdateButton`** folder.
2. Open **File Explorer**, paste `%LOCALAPPDATA%` into the address bar, press `Enter`, and paste the folder there.
3. Run `%LOCALAPPDATA%\SpicetifyUpdateButton\SpicetifyUpdate.exe` under a standard user account.

> **Tip:** Right-click `SpicetifyUpdate.exe` and select **Pin to Start** for quicker access later.

---

## Usage

* **Auto-update (ON):** Automatically runs `spicetify update` whenever you launch Spotify via its Desktop or Start menu shortcut. Your setting is saved locally.
  * *How it works:* The tool backs up and redirects `Spotify.lnk` shortcuts that point directly to `Spotify.exe` with no arguments (at least one standard shortcut is required). Launching `Spotify.exe` directly or opening Spotify through a track link may bypass the automatic update check.
* **Auto-update (OFF):** Restores the original shortcut(s) and stops automatic updates. This toggle only manages Spicetify; Spotify itself may still update separately.
* **Update now:** Runs a manual update at any time. Spotify may restart during the update process.

---

## Uninstall

1. Open the tool and turn **Auto-update** OFF.
2. Confirm that your Spotify shortcut opens normally again.
3. Unpin the app from the Start menu (if pinned) and delete the `%LOCALAPPDATA%\SpicetifyUpdateButton` folder.
