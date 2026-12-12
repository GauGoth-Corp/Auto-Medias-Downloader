# CODEDOC - Architecture & Guide Technique (v2.0)

Ce document décrit l'organisation du code source, les choix techniques (sécurité / compatibilité antivirus), le système de versioning automatisé et le fonctionnement interne de **Auto Medias Downloader v2.0**.

---

## 1. Arborescence du projet

```text
Auto-Medias-Downloader/
│   .gitattributes                  # Normalisation des fins de ligne Git
│   .gitignore                      # Ignore dist/, bin/, obj/, config.ini et gros binaires tiers
│   AutoMediasDownloader.csproj     # Fichier projet Visual Studio / MSBuild (.NET Framework 4.8)
│   build.bat                       # Script de compilation autonome via csc.exe natif Windows
│   CODEDOC.md                      # Documentation technique du code (ce fichier)
│   DOCUMENTATION.md                # Manuel utilisateur complet
│   LICENSE.md                      # Conditions d'utilisation et mentions légales
│   README.md                       # Page d'accueil GitHub
│   VERSION.txt                     # Source unique de vérité pour la version et la date
│
├───.github/
│   └───workflows/
│           build.yml               # Pipeline GitHub Actions (build + récupération yt-dlp/ffmpeg + Release ZIP)
│
├───amd/                            # Dossier de données embarqué à côté de l'exécutable
│   │   (config.ini)                # Généré automatiquement au 1er lancement (ignoré par Git)
│   └───sources/
│           amd-icon.ico            # Icône intégrée dans l'exe et utilisée pour le raccourci
│           amd-icon.png            # Logo pour la documentation
│           (ffmpeg.exe)            # Binaire tiers (présent en local/Release, ignoré par Git)
│           (yt-dlp.exe)            # Binaire tiers (présent en local/Release, ignoré par Git)
│
├───dist/                           # Dossier prêt à être distribué, généré par build.bat (ignoré par Git)
│
└───src/                            # Code source C# (compatible C# 5.0 / .NET Framework 4.8)
        AppInfo.g.cs                # Métadonnées d'assemblage générées automatiquement depuis VERSION.txt
        ConfigManager.cs            # Lecture/écriture UTF-8 du fichier INI standard
        DownloaderService.cs        # Résolution des outils, construction sécurisée des arguments, exécution yt-dlp
        Program.cs                  # Point d'entrée, initialisation, menus interactifs et boucle de commandes
        StreamingResolver.cs        # Résolution sans clé API : Spotify, Deezer, Apple Music -> YouTube (+ fallbacks)
        WindowsHelper.cs            # Console couleur, dialogue dossier WinForms, raccourci COM, échappement Win32
```

---

## 2. Pourquoi cette architecture ? (Sécurité & Antivirus)

La version 1.x (Batch encapsulé via *Bat To Exe Converter*) déclenchait de nombreux faux positifs (`Wacatac.B!ml`, `Fuerboos`, `macro-powershell`, `obfuscated`, `self-delete`) à cause du stub chiffré, des appels répétés à PowerShell et des opérations administrateur dans `C:\Program Files`.

La v2.0 élimine ces marqueurs à la racine :
1. **Compilation C# native sans packer :** aucun chiffrement, aucune compression UPX, aucun stub d'extraction dans `%TEMP%`.
2. **Zéro `powershell.exe` et zéro `cmd.exe` :** couleurs console natives, boîte de dialogue Windows Forms directe, INI parsé en C#, raccourci créé via COM (`WScript.Shell`).
3. **100 % portable, sans droits Administrateur :** `yt-dlp.exe` et `ffmpeg.exe` restent dans `amd\sources\`. Aucun accès à `C:\Program Files`, aucun changement de registre (`HKLM`) ni du `PATH`. `yt-dlp -U` fonctionne sans UAC.
4. **Aucun comportement "Dropper" ni "Self-Delete" :** l'exécutable ne télécharge aucun binaire lui-même (seul `yt-dlp -U` gère sa propre mise à jour officielle) et ne supprime jamais son propre dossier.
5. **Protection contre l'injection de commandes :** les processus sont lancés avec `UseShellExecute = false` via `WindowsHelper.QuoteArgument()` et précédés de `--` avant l'URL/ID utilisateur. Ainsi, les caractères spéciaux (`&`, `|`, `"`, `'`, ou un ID YouTube commençant par `-`) ne peuvent ni casser la commande ni injecter d'options malveillantes.

---

## 3. Système de versioning automatisé

Le nom du binaire reste fixe (**`Auto-Medias-Downloader.exe`**) ainsi que celui du dossier de données (**`amd\`**), afin d'éviter de devoir renommer des fichiers ou casser les raccourcis entre chaque mise à jour.

Pour publier une nouvelle version :
1. Modifie uniquement **`VERSION.txt`** (`VERSION`, `DISPLAY_VERSION`, `RELEASE_DATE`, `COPYRIGHT_YEAR`).
2. Lance **`build.bat`** :
   - Le script lit `VERSION.txt`.
   - Il régénère **`src\AppInfo.g.cs`** (attributs `[assembly: AssemblyVersion]` + constantes `AppInfo.*` utilisées dans le titre de fenêtre, l'accueil et `status`).
   - Il compile les fichiers `src\*.cs` avec **`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`** (C# 5.0, intégré de base sur Windows 10/11).
   - Il assemble le package complet dans **`dist\`**.
3. Pour une release GitHub automatique, crée et pousse un tag (ex. `git tag v2.0.0 && git push origin v2.0.0`) : le workflow `.github/workflows/build.yml` compile le projet, télécharge les dernières versions officielles de `yt-dlp.exe` et `ffmpeg.exe`, crée le `.zip` nommé `Auto-Medias-Downloader-v2.0-win64.zip` et publie la Release GitHub.

---

## 4. Rôle détaillé des modules (`src/`)

### `AppInfo.g.cs`
Contient les attributs d'assemblage Windows (Titre, Société, Copyright, Version fichier) et la classe statique `AppInfo` exposant `FullVersion`, `DisplayVersion`, `ReleaseDate` et `CopyrightYear`. Écrasé automatiquement à chaque exécution de `build.bat`.

### `ConfigManager.cs`
- **`AppConfig`** : modèle mémoire contenant toutes les préférences (`LicenseAccepted`, `SavePath`, `SavePathChosen`, `MediaType`, `AudioFormat`, `VideoQuality`, `PlaylistSubfolder`, `InstallChecked`).
- **`ConfigManager`** :
  - Calcule les chemins relatifs à `AppDomain.CurrentDomain.BaseDirectory` (`amd\`, `amd\sources\`, `amd\config.ini`).
  - `LoadOrCreate()` : lit `config.ini` en UTF-8 (format `[General]` + `Clé=Valeur`), valide les valeurs connues (`AudioFormat`, `VideoQuality`, `MediaType`) et retombe proprement sur les valeurs par défaut si une ligne est absente ou invalide.
  - `Save(AppConfig)` : écrit le fichier INI en UTF-8 sans BOM.

### `WindowsHelper.cs`
Regroupe les interactions avec Windows sans dépendances externes :
- `WriteColored` / `WriteLineColored` : affichage thread-safe coloré dans la console.
- `PickFolder` : exécute `System.Windows.Forms.FolderBrowserDialog` sur un thread **STA** dédié en utilisant `GetConsoleWindow()` comme fenêtre parente (`IWin32Window`), garantissant que le sélecteur s'ouvre au premier plan.
- `OpenFolderInExplorer` / `OpenWebUrl` : ouvre l'Explorateur Windows ou le navigateur (uniquement pour les schémas `http`/`https` validés).
- `CreateDesktopShortcut` / `RemoveDesktopShortcut` : instancie l'objet COM `WScript.Shell` par réflexion (`Type.InvokeMember`) puis libère proprement les références COM (`Marshal.ReleaseComObject`).
- `QuoteArgument` / `JoinArguments` : implémente l'échappement Win32 standard (`CommandLineToArgvW`) pour passer des chemins/URLs contenant espaces, guillemets ou antislashs sans passer par `cmd.exe`.

### `DownloaderService.cs`
Gère toute la logique métier liée aux outils externes :
- `FindTool(exeName)` : cherche d'abord dans `amd\sources\`, puis à côté de l'exe, puis parcourt les répertoires du `PATH`.
- `AreToolsReady` & `GetToolVersion` : vérifie la présence de `yt-dlp.exe` et `ffmpeg.exe` et interroge `--version` / `-version`.
- `IsYouTubeWatchWithPlaylist` : détecte précisément les URLs YouTube combinant `v=` (ou `youtu.be`) et `list=` afin de laisser l'utilisateur choisir entre média seul et playlist complète, tout en gardant intactes les URLs des autres plateformes.
- `TryResolveBatchFile` : reconnaît les chemins vers un fichier `.txt` (y compris entourés de guillemets lors d'un glisser-déposer).
- `Download(...)` : construit les arguments `yt-dlp` :
  - Injecte `--ffmpeg-location` pointant vers le dossier contenant `ffmpeg.exe`.
  - Mode Audio : `-f bestaudio/best -x --audio-format <format> --embed-metadata` (plus `--embed-thumbnail --convert-thumbnails jpg` sauf pour `wav`).
  - Mode Video : sélecteur adapté à `VideoQuality` (`best`, `1080p`, `720p`, `480p`), fusion MP4, métadonnées et miniature JPG.
  - Sous-dossier playlist optionnel via `%(playlist_title,Playlist)s\%(title)s.%(ext)s`.
  - Passe `-a <fichier.txt>` en mode batch, ou `-- <URL/ID>` en mode normal.

### `StreamingResolver.cs`
Convertit des URLs Spotify, Deezer et Apple Music (morceaux, albums, playlists, liens courts) en URLs YouTube sans aucune clé API, grâce à `System.Web.Extensions` (`JavaScriptSerializer`, `MaxJsonLength = 32 Mo`) :
- **Extraction métadonnées :**
  - *Spotify* : embed public (`__NEXT_DATA__`) -> fallback `oEmbed` / OpenGraph -> fallback Odesli (`api.song.link`).
  - *Deezer* : API publique officielle sans clé (`api.deezer.com`) avec pagination complète -> fallback Odesli.
  - *Apple Music* : API officielle `itunes.apple.com/lookup` (tracks & albums) + parsing `serialized-server-data` / `JSON-LD` (playlists) -> fallback Odesli.
- **Recherche & Scoring YouTube :** YouTube InnerTube (`youtubei/v1/search`) -> fallback HTML `ytInitialData` -> fallback Odesli -> fallback `ytsearch1:` dans `yt-dlp`. Les candidats sont classés par écart de durée (±3s/10s/15s), correspondance titre/artiste sans accents, chaînes officielles et pénalité sur les remixes/covers/lives non demandés.

### `Program.cs`
Orchestre le cycle de vie de l'application (`[STAThread] Main(string[] args)`) :

```text
[Démarrage]
   ├── Configure UTF-8 + Titre + Ctrl+C protégé (e.Cancel = true)
   ├── Charge amd\config.ini
   ├── Si LicenseAccepted == false  --> Affiche LICENSE + demande (y/n) + propose raccourci
   ├── Vérifie yt-dlp.exe & ffmpeg.exe (amd\sources\ ou PATH)
   ├── Si SavePathChosen == false   --> Confirme ou ouvre PickFolder()
   ├── Si InstallChecked == false   --> Lance yt-dlp -U (sans admin)
   ├── Si args[] non vide           --> Télécharge chaque URL / .txt passé en argument
   └── Boucle interactive [AUDIO] / [VIDEO]
          ├── Commandes système (help, status, format, saveto, open, update, shortcut, install, uninstall, cls, license, exit)
          └── Sinon --> ProcessDownloadInput() -> Détection playlist YouTube -> DownloaderService.Download()
```

---

## 5. Guide rapide de maintenance (pour le développeur)

- **Ajouter un format audio :** ajoute le nom dans `ValidAudioFormats` (`ConfigManager.cs`), dans le menu numéroté de `ShowFormatQualityMenu` (`Program.cs`), et vérifie si le conteneur accepte les miniatures dans `DownloaderService.Download()`.
- **Ajouter une commande utilisateur :** ajoute un `case "macommande":` dans le `switch (cmd)` de `RunMainLoop` (`Program.cs`) et documente-la dans `ShowHelp()`.
- **Changer d'éditeur / IDE :** le fichier `AutoMediasDownloader.csproj` est compatible avec Visual Studio 2022+ tout en restant 100 % synchronisé avec `build.bat` (tant que le code dans `src\` reste en syntaxe **C# 5.0**, ce qui est imposé par `<LangVersion>5</LangVersion>`).