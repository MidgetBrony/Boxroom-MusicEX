# MusicEX - Music Expansion

MusicEX 2.0 adds playable vinyl and cassette collections to BOXROOM. It also expands the Albums library with nested folder scanning, optional embedded metadata, and more artwork sources.

## Install with BoxMate

1. Close BOXROOM.
2. Open BoxMate and use the official BOXROOM mods catalogue.
3. Find **MusicEX - Music Expansion** and install or update it on the **Stable** channel. BoxMate installs its required **ModsPanel** dependency.
4. Start BOXROOM, open **Media > CDs**, select your music-library folder, and apply the choice. Use **Refresh** when you add albums or change the files in a folder.

For a manual install, use MelonLoader 0.7.0 or later and ModsPanel 2.7.3 or later. Extract the release ZIP into your BOXROOM game folder so `Boxroom_MusicEX.dll` is in `Mods`. An existing MusicEX installation updates in place.

## Organize your music

Use one folder per album under your selected music-library folder. MusicEX scans nested folders and recognizes WAV, MP3, FLAC, and OGG files.

```text
Music/
  Artist Name/
    Album Name/
      01 - First Track.flac
      02 - Second Track.flac
      cover.jpg
      booklet.png
```

### Choose the case format

Inspect an album and open the gear tab to the left of the case. Use **Case format** to pick **CD**, **Record**, or **Cassette**. The choice is saved for that album and applies to its case, storage compatibility, and dedicated player. Pick up an album from a format-specific shelf or box before switching it to an incompatible format.

**Automatic** uses marker files from the album folder. You can use these instead of setting each case by hand:

| To display | Add this empty file beside the tracks |
| --- | --- |
| Vinyl record | `record.txt` |
| Cassette | `cassette.txt` |
| CD | Leave both markers out |

When both files are present, **Automatic** uses the cassette. An explicit case choice takes precedence. Choose **Automatic** again to follow the files.

## Vinyl

- In inspection, **Open** slides the record out of the sleeve, and **Close** slides it back in. The cover and record label use the album artwork, and the back shows the track list.
- **Record Player (White)** and **Record Player (Black)** are in the build catalogue's **Mods** tab. Put one on furniture or the floor. Hold a record, aim at the player, and use **Play Record**, or use **Play** from the album inspection screen.
- While the record is playing, aim at the player with empty hands to use **Next Track** or **Stop Record**.
- **Record Box** holds nine LPs. **Record Shelf** holds 36 across two rows. Both store vinyl at full size. The stock **Game Stand** displays one full-size sleeve upright with its cover facing out. Standard CD racks use compact sleeves.

## Cassettes

- **Inspect** shows a clear case with album artwork on the front and a matching rear insert with the track list. The tape shows the album title, and the black spine lists the title above the artist.
- Place a **Cassette-Corder** from the **Mods** catalogue. Hold a cassette and use **Play Cassette**, or use **Play** in the inspection screen. The tape slides into the guides, and the reels turn through the closed door.
- Use **Next Track** with empty hands or while holding the case for the tape already playing. With empty hands, **Stop Cassette** stops playback and ejects the tape.
- **Cassette Box** holds eight tapes. **Cassette Shelf** holds 24 across two rows. Both accept cassette albums.

## Furniture finishes

Use BOXROOM's normal furniture paint tool on MusicEX shelves and storage boxes to apply colors, wood, or fabric. The record players accept solid colors and wood finishes on the housing. Finishes are saved with the furniture.

## Library settings

The **MusicEX** section under **Media > CDs** contains two settings:

- **Use embedded music metadata** reads album, artist, track title, and track number tags and uses them for display and playback order. It is off by default so playlist folders retain their folder names and filename order. Changing the setting rescans the library.
- **Radio / album audio distance** sets the listening distance from 1 to 25 metres. The default is 8 metres.

With metadata enabled, MusicEX can infer names from `Artist/Album` or `Artist - Album` folders when tags are missing. Mixed playlists with multiple album tags retain their folder names and track order. Untagged tracks use their filenames as titles.

### Artwork

Use a conventional image name such as `cover.jpg`, `folder.png`, `front.jpg`, or `albumart.jpg` for the front. With embedded metadata enabled, MusicEX can use embedded cover artwork when a cover file is unavailable. Extra PNG and JPEG files such as `back.jpg`, `booklet.png`, or the game's `extra_0.jpg` sequence can supply interior images in the stock CD case.

If a changed album still shows the old case or artwork, refresh the library and inspect it again. Check **Case format** when a folder marker seems to have no effect.

## Build from source

Install the .NET SDK and MelonLoader, and build [ModsPanel](https://github.com/MidgetBrony/ModsPanel) in a sibling checkout. Point `GamePath` in `Directory.Build.props` at the BOXROOM game folder, or pass it on the command line:

```powershell
dotnet build .\Boxroom-MusicEX.csproj -c Release -p:GamePath='D:\SteamLibrary\steamapps\common\My Game Room' -p:SkipGameDeploy=true
```

The managed mod DLL is built into `bin/Release/netstandard2.1`. Omit `SkipGameDeploy` to let the project copy it into the configured game's `Mods` folder after closing BOXROOM.

## Credits and license

MusicEX code is distributed under the [MIT License](LICENSE.txt). See [third-party notices](THIRD-PARTY-NOTICES.md) for model and font credits.
