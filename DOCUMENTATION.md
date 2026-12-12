# Auto Medias Downloader
<i>Version 2.1<br/>
**Documentation file**<br/>
12/12/2026</i>

*********************************************************************

Auto Medias Downloader is a powerful medias downloading tool. You found a music or a video that you love? This tool helps you easily to download it in the best quality possible! It can even download entire playlists.

**Caution: This tool is intended for personal use only. Always respect the copyright laws in your country, and policies of the websites you download from.**

It uses yt-dlp, an open-source command-line software which downloads medias from lots of audio and video websites.

Please note:<br/>
This program works only on Windows 10 and 11.

-----------------------------

Need to (re)download Auto Medias Downloader? Get the latest version here: 

[[Auto Medias Downloader latest release](https://github.com/GauGoth-Corp/Auto-Medias-Downloader)]

## HOW CAN I RUN THE PROGRAM

To run this program, double-click on the **`Auto-Medias-Downloader.exe`** file.
The application opens in its dedicated dark window with a top Alt menu bar (`File`, `Mode`, `Tools`, `Help`), real-time progress bar, and drag-and-drop support.
For terminal usage or automation, use the companion **`amd.exe`** CLI (you can add it to your Windows user PATH during setup or via `Tools -> Add 'amd' CLI to User PATH`).
The first time you open it, it will guide you through accepting the license, selecting your save folder, and checking for **`yt-dlp`** updates. Everything runs in portable mode without administrator privileges.

## HELP

For information about the license, read the [[LICENSE.md](LICENSE.md)] file, or type **`license`** in the program.

## HOW TO USE

When you are in the program:

- To download a music, copy its URL then press Enter (for example from YouTube) (format: https://www.youtube.com/watch?v=dQw4w9WgXcQ) or ID (format: _dQw4w9WgXcQ_)
- To download an entire playlist, copy its URL then press Enter (format: https://www.youtube.com/playlist?list=PLK2OhNxdYXeAYLV1BpNXLwlHkZXSwfG0t) or ID (format: _PLK2OhNxdYXeAYLV1BpNXLwlHkZXSwfG0t_).
- Full URLs (including **`&`** parameters) are preserved! For YouTube links that contain both a video and a playlist, the program will ask whether you want to download only the video or the entire playlist.
- To batch download multiple URLs, paste or drag-and-drop the path to a **`.txt`** file containing one URL per line (or pass URLs / `.txt` paths as launch arguments).
- **Spotify / Deezer / Apple Music**: paste a track, album, or playlist URL (or short link). The software gets automatically the best matching equivalent! *(Note: we can get only the first 100 tracks of a Spotify playlist.)*

- To switch between audio and video mode, type **`a`**/**`audio`** or **`v`**/**`video`**.
- To open the save folder without exiting, type **`open`**.
- To change audio format, video max quality, or playlist subfolders, type **`format`** (or **`quality`**).
- To exit the program and go to the save folder, type **`exit`**.
- To update yt-dlp, type **`update`**.

- To read the license, type **`license`**.
- To clean the screen, type **`cls`**.
- To verify/repair the portable setup, type **`install`**.
- To remove the Desktop shortcut and local configuration, type **`uninstall`**.
- To get help, type **`help`**.

- To view current settings and `yt-dlp`/`ffmpeg` versions, type **`status`** (or **`info`**).
- To create or remove the Desktop shortcut, type **`shortcut`**.

- To change the saving folder path, type **`saveto`**.
- The default saving folder is **`C:\Users\%USERNAME%\Music`**.

### INFORMATION ABOUT SAVE FORMATS
- Audio mode: **`MP3`** format by default (also supports **`M4A`**, **`FLAC`**, **`OPUS`**, and **`WAV`** via the **`format`** command)
- Video mode: **`MP4`** format (**`Best`** quality by default; **`1080p`**, **`720p`**, **`480p`** available via **`format`**)
- Both formats are downloaded in the best quality possible, with metadata and cover art (if available; except `WAV`).


## Additional information about yt-dlp

### HOW TO INSTALL yt-dlp ###

This program runs in **portable mode**: **`yt-dlp.exe`** and **`ffmpeg.exe`** are stored directly inside **`amd\sources\`** (included in release packages), with no administrator rights and no system `PATH` modification required.

### HOW TO INSTALL yt-dlp manually ###

If you build from source or prefer to place the tools yourself, follow these steps:
   1. Download yt-dlp for Windows (latest release): https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe
   2. Download yt-dlp's custom ffmpeg build (win64-gpl variant): https://github.com/yt-dlp/FFmpeg-Builds/wiki/Latest
   3. Extract **`ffmpeg.exe`** from the archive's `bin\` folder.
   4. Place both **`yt-dlp.exe`** and **`ffmpeg.exe`** inside **`amd\sources\`** (next to `amd-icon.ico`), or anywhere in your system `PATH`.

## NOTE:

For more information about installation and yt-dlp, read the following Reddit post: https://www.reddit.com/r/youtubedl/comments/qzqzaz/can_someone_please_post_a_simple_guide_on_making/<br/>
and the official yt-dlp documentation: https://github.com/yt-dlp/yt-dlp#installation

------------------------------------------------------------------

_Copyright © 2021-2026 GauGoth Corp. All rights reserved._

Visit our website to see our projects: https://gaugoth-corp.pages-perso.free.fr/

If you have any questions or feedback, feel free to contact us. We are always happy to answer. [Contact Us](https://gaugoth-corp.pages-perso.free.fr/en/credits/contact/?subject=Feedback%20about%20Auto%20Medias%20Downloader).
