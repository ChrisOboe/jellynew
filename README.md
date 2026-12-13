# Jellynew

Jellynew is a post-scan plugin for **Jellyfin Server 12.4**. When Jellyfin treats a replacement file as newly added, Jellynew restores the `Date Added` of the item it already knew. This keeps file upgrades from resurfacing in Recently Added.

## Build and install

Build from source with the .NET 10 SDK:

```bash
dotnet build --configuration Release
```

On x86-64 Linux, `nix build` also builds from source and puts the DLL and `meta.json` manifest in `result/`. Other flakes can consume `packages.x86_64-linux.default`.

Stop Jellyfin, create a `Jellynew` directory inside its server-side `plugins` directory, and copy `bin/Release/net10.0/Jellyfin.Plugin.Jellynew.dll` there (or copy both files from the Nix build, keeping `meta.json` writable by Jellyfin). Start Jellyfin and confirm **Jellynew** appears in Dashboard → Plugins. See [Jellyfin's plugin documentation](https://jellyfin.org/docs/general/server/plugins/) for installation paths.

Run **Scan Media Library** under Dashboard → Scheduled Tasks before replacing files. The first full scan records the dates Jellyfin currently has. Jellynew cannot recover dates that Jellyfin already lost before that scan.

## How it matches items

- History is scoped to the Jellyfin library and item type. Adding the same title to a different library does not inherit its old date.
- Jellynew uses supported provider IDs, such as TMDb for movies, TVDB for TV, and MusicBrainz for music. Numbered TV episodes and seasons can also use their series identity and numbering. Numbered music tracks can use the album identity and disc/track position. When a series or album lacks a provider ID, its Jellyfin item ID still lets Jellynew match a file rename inside that same series or album.
- Other media, including personal videos, photos, books and audiobooks, use provider IDs when present and their exact path otherwise. A replacement at that path keeps the date. If an item has no stable identifier and its path changes, Jellyfin treats it as new. A changed provider ID can also lead to a new date.
- Items that belong to overlapping libraries, virtual entries, and extras are skipped. Removed items stay in history, so a recognized item re-added to the same library keeps its original date.

Jellynew modifies Jellyfin's stored `Date Added` only. It writes no files into your media folders and can work with read-only mounts. A replacement may appear in Recently Added until the next **full library scan** completes; individual refreshes and filesystem watcher updates do not run the post-scan task.

History is saved in `jellynew/date-added-v1.json` inside Jellyfin's internal data directory (the directory containing its database). Keep this file when migrating your server if you want to retain the recorded dates. Jellynew logs how many dates it learned and restored after each full scan.
