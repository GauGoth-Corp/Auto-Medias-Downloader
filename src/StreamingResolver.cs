using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AutoMediasDownloader
{
    internal sealed class ResolvedTrack
    {
        public string Title;
        public string Artist;
        public int? DurationSeconds;
        public string SourceUrl;
        public string DirectYouTubeUrl;
    }

    internal sealed class ResolvedCollection
    {
        public string PlatformName;
        public bool IsPlaylistOrAlbum;
        public string CollectionTitle;
        public string Notice;
        public readonly List<ResolvedTrack> Tracks = new List<ResolvedTrack>();
    }

    internal sealed class YouTubeCandidate
    {
        public string VideoId;
        public string Title;
        public string Channel;
        public string DurationText;
        public int? DurationSeconds;
        public string Url;
    }

    internal static class StreamingResolver
    {
        private const string BrowserUserAgent =
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        static StreamingResolver()
        {
            try
            {
                // TLS 1.2 (3072) requis par Spotify, Deezer, Apple et YouTube
                ServicePointManager.SecurityProtocol =
                    (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            }
        }

        public static bool IsSupportedStreamingUrl(string rawInput)
        {
            if (string.IsNullOrWhiteSpace(rawInput))
            {
                return false;
            }

            string input = rawInput.Trim().Trim('"');
            if (input.StartsWith("spotify:", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            Uri uri;
            if (!Uri.TryCreate(input, UriKind.Absolute, out uri))
            {
                return false;
            }

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }

            string host = uri.Host.ToLowerInvariant();
            return host.Contains("spotify.com") || host == "spotify.link" || host == "spoti.fi"
                || host.Contains("deezer.com") || host == "dzr.page.link"
                || host == "music.apple.com" || host == "apple.co";
        }

        public static ResolvedCollection ResolveStreamingInput(string rawInput)
        {
            string url = NormalizeInputUrl(rawInput);

            // Expansion des liens courts (spotify.link, link.deezer.com, dzr.page.link, apple.co)
            if (IsShortRedirectHost(url))
            {
                url = ExpandShortUrl(url);
            }

            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                throw new InvalidOperationException("Invalid streaming URL: " + url);
            }

            string host = uri.Host.ToLowerInvariant();
            if (host.Contains("spotify.com"))
            {
                return ResolveSpotify(url);
            }
            if (host.Contains("deezer.com"))
            {
                return ResolveDeezer(url);
            }
            if (host == "music.apple.com")
            {
                return ResolveAppleMusic(uri);
            }

            throw new NotSupportedException("Unsupported streaming host: " + host);
        }

        public static YouTubeCandidate FindBestYouTubeMatch(ResolvedTrack track)
        {
            if (!string.IsNullOrEmpty(track.DirectYouTubeUrl))
            {
                YouTubeCandidate direct = new YouTubeCandidate();
                direct.Url = track.DirectYouTubeUrl;
                direct.Title = FormatQuery(track);
                direct.Channel = "Odesli Direct";
                return direct;
            }

            string query = FormatQuery(track);
            List<YouTubeCandidate> candidates = null;

            // 1. Endpoint principal : YouTube InnerTube (sans clé API)
            try
            {
                candidates = SearchYouTubeInnerTube(query);
            }
            catch
            {
                candidates = null;
            }

            // 2. Fallback 1 : Scraping HTML de youtube.com/results (ytInitialData)
            if (candidates == null || candidates.Count == 0)
            {
                try
                {
                    candidates = SearchYouTubeHtmlFallback(query);
                }
                catch
                {
                    candidates = null;
                }
            }

            if (candidates != null && candidates.Count > 0)
            {
                return PickBestCandidate(track, candidates);
            }

            // 3. Fallback 2 (piste unique) : API publique Odesli / Songlink
            if (!string.IsNullOrEmpty(track.SourceUrl))
            {
                ResolvedTrack odesliTrack = TryResolveViaOdesli(track.SourceUrl);
                if (odesliTrack != null && !string.IsNullOrEmpty(odesliTrack.DirectYouTubeUrl))
                {
                    YouTubeCandidate odesliCand = new YouTubeCandidate();
                    odesliCand.Url = odesliTrack.DirectYouTubeUrl;
                    odesliCand.Title = string.IsNullOrEmpty(odesliTrack.Title) ? query : odesliTrack.Title;
                    odesliCand.Channel = "Odesli Fallback";
                    return odesliCand;
                }
            }

            return null;
        }

        public static string FormatQuery(ResolvedTrack track)
        {
            if (string.IsNullOrWhiteSpace(track.Artist))
            {
                return (track.Title ?? string.Empty).Trim();
            }
            if (string.IsNullOrWhiteSpace(track.Title))
            {
                return track.Artist.Trim();
            }
            return track.Artist.Trim() + " - " + track.Title.Trim();
        }

        private static string NormalizeInputUrl(string rawInput)
        {
            string cleaned = rawInput.Trim().Trim('"');
            Match uriMatch = Regex.Match(
                cleaned,
                @"^spotify:(track|album|playlist):([a-zA-Z0-9]{22})$",
                RegexOptions.IgnoreCase);

            if (uriMatch.Success)
            {
                return "https://open.spotify.com/" + uriMatch.Groups[1].Value.ToLowerInvariant() + "/" + uriMatch.Groups[2].Value;
            }

            return cleaned;
        }

        private static bool IsShortRedirectHost(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                return false;
            }
            string host = uri.Host.ToLowerInvariant();
            return host == "spotify.link" || host == "spoti.fi"
                || host == "link.deezer.com" || host == "dzr.page.link"
                || host == "apple.co";
        }

        private static string ExpandShortUrl(string shortUrl)
        {
            HttpWebRequest req = CreateRequest(shortUrl, "GET");
            req.AllowAutoRedirect = true;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                return resp.ResponseUri.AbsoluteUri;
            }
        }

        // =====================================================================
        // SPOTIFY (Embed __NEXT_DATA__ -> oEmbed / OG -> Odesli)
        // =====================================================================
        private static ResolvedCollection ResolveSpotify(string url)
        {
            Match m = Regex.Match(
                url,
                @"(?:open|play)\.spotify\.com/(?:intl-[a-z-]+/)?(track|album|playlist)/([a-zA-Z0-9]{22})",
                RegexOptions.IgnoreCase);

            if (!m.Success)
            {
                throw new NotSupportedException("Only Spotify track, album, and playlist URLs are supported.");
            }

            string kind = m.Groups[1].Value.ToLowerInvariant();
            string id = m.Groups[2].Value;
            string canonicalUrl = "https://open.spotify.com/" + kind + "/" + id;

            ResolvedCollection result = new ResolvedCollection();
            result.PlatformName = "Spotify";
            result.IsPlaylistOrAlbum = (kind != "track");

            // 1. Méthode principale : page embed Spotify (__NEXT_DATA__)
            try
            {
                string embedHtml = HttpGet("https://open.spotify.com/embed/" + kind + "/" + id);
                Match jsonMatch = Regex.Match(
                    embedHtml,
                    @"<script[^>]*id=[""']__NEXT_DATA__[""'][^>]*>(.*?)</script>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);

                if (jsonMatch.Success)
                {
                    object root = ParseJson(jsonMatch.Groups[1].Value);
                    object entity = NavigatePath(root, "props", "pageProps", "state", "data", "entity");

                    if (entity != null)
                    {
                        if (kind == "track")
                        {
                            ResolvedTrack t = ParseSpotifyTrackEntity(entity, canonicalUrl);
                            if (!string.IsNullOrEmpty(t.Title))
                            {
                                result.Tracks.Add(t);
                                return result;
                            }
                        }
                        else
                        {
                            result.CollectionTitle = FirstNonEmpty(GetString(entity, "name"), GetString(entity, "title"), "Spotify " + kind);
                            IList trackList = GetList(entity, "trackList");
                            if (trackList != null && trackList.Count > 0)
                            {
                                for (int i = 0; i < trackList.Count; i++)
                                {
                                    object item = trackList[i];
                                    string tTitle = CleanSpotifyText(FirstNonEmpty(GetString(item, "title"), GetString(item, "name")));
                                    string tArtist = CleanSpotifyText(GetString(item, "subtitle"));
                                    long? durMs = GetNullableLong(item, "duration");

                                    if (!string.IsNullOrEmpty(tTitle))
                                    {
                                        ResolvedTrack t = new ResolvedTrack();
                                        t.Title = tTitle;
                                        t.Artist = tArtist;
                                        if (durMs.HasValue && durMs.Value > 0)
                                        {
                                            t.DurationSeconds = (int)Math.Round(durMs.Value / 1000.0);
                                        }
                                        result.Tracks.Add(t);
                                    }
                                }

                                if (kind == "playlist" && trackList.Count >= 100)
                                {
                                    result.Notice = "Spotify's keyless embed limits playlists to the first 100 tracks.";
                                }

                                if (result.Tracks.Count > 0)
                                {
                                    return result;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Passe aux fallbacks
            }

            // 2. Fallback pour track : Odesli + oEmbed/OG
            if (kind == "track")
            {
                ResolvedTrack odesliTrack = TryResolveViaOdesli(canonicalUrl);
                if (odesliTrack != null)
                {
                    result.Tracks.Add(odesliTrack);
                    return result;
                }

                ResolvedTrack oembedTrack = TrySpotifyOembedFallback(canonicalUrl);
                if (oembedTrack != null)
                {
                    result.Tracks.Add(oembedTrack);
                    return result;
                }
            }

            throw new InvalidOperationException("Unable to extract metadata from this Spotify URL (it may be private or region-locked).");
        }

        private static ResolvedTrack ParseSpotifyTrackEntity(object entity, string canonicalUrl)
        {
            ResolvedTrack track = new ResolvedTrack();
            track.SourceUrl = canonicalUrl;
            track.Title = CleanSpotifyText(FirstNonEmpty(GetString(entity, "name"), GetString(entity, "title")));

            List<string> artistNames = new List<string>();
            IList artists = GetList(entity, "artists");
            if (artists != null)
            {
                for (int i = 0; i < artists.Count; i++)
                {
                    string name = CleanSpotifyText(GetString(artists[i], "name"));
                    if (!string.IsNullOrEmpty(name))
                    {
                        artistNames.Add(name);
                    }
                }
            }

            track.Artist = string.Join(", ", artistNames.ToArray());
            if (string.IsNullOrEmpty(track.Artist))
            {
                track.Artist = CleanSpotifyText(GetString(entity, "subtitle"));
            }

            long? durMs = GetNullableLong(entity, "duration");
            if (durMs.HasValue && durMs.Value > 0)
            {
                track.DurationSeconds = (int)Math.Round(durMs.Value / 1000.0);
            }
            return track;
        }

        private static ResolvedTrack TrySpotifyOembedFallback(string canonicalUrl)
        {
            try
            {
                string json = HttpGet("https://open.spotify.com/oembed?url=" + Uri.EscapeDataString(canonicalUrl));
                object root = ParseJson(json);
                string title = CleanSpotifyText(GetString(root, "title"));
                if (string.IsNullOrEmpty(title))
                {
                    return null;
                }

                ResolvedTrack t = new ResolvedTrack();
                t.SourceUrl = canonicalUrl;
                t.Title = title;

                // Essaie d'obtenir l'artiste depuis la balise og:description de la page
                try
                {
                    string html = HttpGet(canonicalUrl);
                    string ogDesc = ExtractMetaContent(html, "og:description");
                    if (!string.IsNullOrEmpty(ogDesc))
                    {
                        // Format usuel : "Listen to <Song> on Spotify. <Artist> · Song · <Year>"
                        int dotIdx = ogDesc.IndexOf("Spotify.", StringComparison.OrdinalIgnoreCase);
                        if (dotIdx >= 0)
                        {
                            string tail = ogDesc.Substring(dotIdx + 8).Trim();
                            string[] parts = tail.Split(new[] { '·' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length > 0)
                            {
                                t.Artist = parts[0].Trim();
                            }
                        }
                    }
                }
                catch { }

                return t;
            }
            catch
            {
                return null;
            }
        }

        private static string CleanSpotifyText(string text)
        {
            return string.IsNullOrEmpty(text) ? string.Empty : text.Replace('\u00A0', ' ').Trim();
        }

        // =====================================================================
        // DEEZER (API publique officielle sans clé -> HTML OG / Odesli)
        // =====================================================================
        private static ResolvedCollection ResolveDeezer(string url)
        {
            Match m = Regex.Match(
                url,
                @"deezer\.com/(?:[a-z]{2}/)?(track|album|playlist)/(\d+)",
                RegexOptions.IgnoreCase);

            if (!m.Success)
            {
                throw new NotSupportedException("Only Deezer track, album, and playlist URLs are supported.");
            }

            string kind = m.Groups[1].Value.ToLowerInvariant();
            string id = m.Groups[2].Value;
            string canonicalUrl = "https://www.deezer.com/" + kind + "/" + id;

            ResolvedCollection result = new ResolvedCollection();
            result.PlatformName = "Deezer";
            result.IsPlaylistOrAlbum = (kind != "track");

            try
            {
                object root = ParseJson(HttpGet("https://api.deezer.com/" + kind + "/" + id));
                if (GetDict(root, "error") != null)
                {
                    throw new InvalidOperationException(GetString(GetDict(root, "error"), "message") ?? "Deezer API error");
                }

                if (kind == "track")
                {
                    ResolvedTrack t = ParseDeezerTrackObj(root, canonicalUrl);
                    if (!string.IsNullOrEmpty(t.Title))
                    {
                        result.Tracks.Add(t);
                        return result;
                    }
                }
                else
                {
                    result.CollectionTitle = FirstNonEmpty(GetString(root, "title"), "Deezer " + kind);
                    long totalExpected = GetNullableLong(root, "nb_tracks") ?? 0;

                    // Pagination propre (100 titres par page) pour récupérer 100% d'une playlist ou album
                    string tracksEndpoint = "https://api.deezer.com/" + kind + "/" + id + "/tracks?limit=100&index=";
                    int index = 0;

                    while (true)
                    {
                        object pageObj = ParseJson(HttpGet(tracksEndpoint + index));
                        IList data = GetList(pageObj, "data");
                        if (data == null || data.Count == 0)
                        {
                            break;
                        }

                        for (int i = 0; i < data.Count; i++)
                        {
                            ResolvedTrack t = ParseDeezerTrackObj(data[i], null);
                            if (!string.IsNullOrEmpty(t.Title))
                            {
                                result.Tracks.Add(t);
                            }
                        }

                        index += data.Count;
                        string nextUrl = GetString(pageObj, "next");
                        if (string.IsNullOrEmpty(nextUrl) || (totalExpected > 0 && index >= totalExpected))
                        {
                            break;
                        }
                    }

                    if (result.Tracks.Count > 0)
                    {
                        return result;
                    }
                }
            }
            catch
            {
                // Passe aux fallbacks si API Deezer indisponible
            }

            if (kind == "track")
            {
                ResolvedTrack odesliTrack = TryResolveViaOdesli(canonicalUrl);
                if (odesliTrack != null)
                {
                    result.Tracks.Add(odesliTrack);
                    return result;
                }
            }

            throw new InvalidOperationException("Unable to extract metadata from this Deezer URL.");
        }

        private static ResolvedTrack ParseDeezerTrackObj(object obj, string sourceUrl)
        {
            ResolvedTrack t = new ResolvedTrack();
            t.SourceUrl = sourceUrl;
            t.Title = FirstNonEmpty(GetString(obj, "title"), GetString(obj, "title_short"));

            object artistObj = GetDict(obj, "artist");
            t.Artist = GetString(artistObj, "name");

            long? durSec = GetNullableLong(obj, "duration");
            if (durSec.HasValue && durSec.Value > 0)
            {
                t.DurationSeconds = (int)durSec.Value;
            }
            return t;
        }

        // =====================================================================
        // APPLE MUSIC (iTunes Lookup API -> serialized-server-data / JSON-LD -> Odesli)
        // =====================================================================
        private static ResolvedCollection ResolveAppleMusic(Uri uri)
        {
            string url = uri.AbsoluteUri;
            Match ccMatch = Regex.Match(uri.AbsolutePath, @"^/([a-z]{2})/", RegexOptions.IgnoreCase);
            string country = ccMatch.Success ? ccMatch.Groups[1].Value.ToLowerInvariant() : "us";

            // 1. Piste individuelle : .../album/.../123?i=456 ou .../song/.../456
            string trackId = ExtractQueryParam(uri.Query, "i");
            if (string.IsNullOrEmpty(trackId))
            {
                Match songMatch = Regex.Match(uri.AbsolutePath, @"/song/(?:[^/]+/)?(\d+)", RegexOptions.IgnoreCase);
                if (songMatch.Success)
                {
                    trackId = songMatch.Groups[1].Value;
                }
            }

            if (!string.IsNullOrEmpty(trackId))
            {
                ResolvedCollection trackRes = new ResolvedCollection();
                trackRes.PlatformName = "Apple Music";
                trackRes.IsPlaylistOrAlbum = false;

                ResolvedTrack t = LookupAppleTrackById(trackId, country, url);
                if (t == null && country != "us")
                {
                    t = LookupAppleTrackById(trackId, "us", url);
                }
                if (t == null)
                {
                    t = TryResolveViaOdesli(url);
                }

                if (t != null)
                {
                    trackRes.Tracks.Add(t);
                    return trackRes;
                }
                throw new InvalidOperationException("Unable to extract metadata for this Apple Music track.");
            }

            // 2. Album complet : .../album/.../123456
            Match albumMatch = Regex.Match(uri.AbsolutePath, @"/album/(?:[^/]+/)?(\d+)", RegexOptions.IgnoreCase);
            if (albumMatch.Success)
            {
                string albumId = albumMatch.Groups[1].Value;
                ResolvedCollection albumRes = LookupAppleAlbumById(albumId, country);
                if ((albumRes == null || albumRes.Tracks.Count == 0) && country != "us")
                {
                    albumRes = LookupAppleAlbumById(albumId, "us");
                }
                if (albumRes != null && albumRes.Tracks.Count > 0)
                {
                    return albumRes;
                }
            }

            // 3. Playlist : .../playlist/.../pl.xxx (ou fallback album HTML)
            if (uri.AbsolutePath.IndexOf("/playlist/", StringComparison.OrdinalIgnoreCase) >= 0 || albumMatch.Success)
            {
                ResolvedCollection pageRes = ScrapeAppleMusicPage(url);
                if (pageRes != null && pageRes.Tracks.Count > 0)
                {
                    return pageRes;
                }
            }

            throw new InvalidOperationException("Unable to extract metadata from this Apple Music URL.");
        }

        private static ResolvedTrack LookupAppleTrackById(string trackId, string country, string sourceUrl)
        {
            try
            {
                string apiUrl = "https://itunes.apple.com/lookup?id=" + Uri.EscapeDataString(trackId)
                    + "&country=" + Uri.EscapeDataString(country) + "&entity=song";
                object root = ParseJson(HttpGet(apiUrl));
                IList results = GetList(root, "results");
                if (results == null || results.Count == 0)
                {
                    return null;
                }

                for (int i = 0; i < results.Count; i++)
                {
                    object item = results[i];
                    string name = GetString(item, "trackName");
                    string artist = GetString(item, "artistName");
                    if (!string.IsNullOrEmpty(name))
                    {
                        ResolvedTrack t = new ResolvedTrack();
                        t.SourceUrl = sourceUrl;
                        t.Title = name.Trim();
                        t.Artist = (artist ?? string.Empty).Trim();
                        long? durMs = GetNullableLong(item, "trackTimeMillis");
                        if (durMs.HasValue && durMs.Value > 0)
                        {
                            t.DurationSeconds = (int)Math.Round(durMs.Value / 1000.0);
                        }
                        return t;
                    }
                }
            }
            catch { }

            return null;
        }

        private static ResolvedCollection LookupAppleAlbumById(string albumId, string country)
        {
            try
            {
                string apiUrl = "https://itunes.apple.com/lookup?id=" + Uri.EscapeDataString(albumId)
                    + "&country=" + Uri.EscapeDataString(country) + "&entity=song&limit=200";
                object root = ParseJson(HttpGet(apiUrl));
                IList results = GetList(root, "results");
                if (results == null || results.Count == 0)
                {
                    return null;
                }

                ResolvedCollection col = new ResolvedCollection();
                col.PlatformName = "Apple Music";
                col.IsPlaylistOrAlbum = true;
                col.CollectionTitle = "Apple Music Album";

                for (int i = 0; i < results.Count; i++)
                {
                    object item = results[i];
                    string wrapper = GetString(item, "wrapperType");
                    if (string.Equals(wrapper, "collection", StringComparison.OrdinalIgnoreCase))
                    {
                        col.CollectionTitle = FirstNonEmpty(GetString(item, "collectionName"), col.CollectionTitle);
                    }
                    else if (string.Equals(wrapper, "track", StringComparison.OrdinalIgnoreCase))
                    {
                        string title = GetString(item, "trackName");
                        if (!string.IsNullOrEmpty(title))
                        {
                            ResolvedTrack t = new ResolvedTrack();
                            t.Title = title.Trim();
                            t.Artist = (GetString(item, "artistName") ?? string.Empty).Trim();
                            long? durMs = GetNullableLong(item, "trackTimeMillis");
                            if (durMs.HasValue && durMs.Value > 0)
                            {
                                t.DurationSeconds = (int)Math.Round(durMs.Value / 1000.0);
                            }
                            col.Tracks.Add(t);
                        }
                    }
                }

                return col;
            }
            catch
            {
                return null;
            }
        }

        private static ResolvedCollection ScrapeAppleMusicPage(string url)
        {
            string html = HttpGet(url);
            ResolvedCollection col = new ResolvedCollection();
            col.PlatformName = "Apple Music";
            col.IsPlaylistOrAlbum = true;
            col.CollectionTitle = ExtractMetaContent(html, "og:title") ?? "Apple Music Playlist";

            // 1. serialized-server-data (contient titre + artistName + parfois durée)
            Match ssdMatch = Regex.Match(
                html,
                @"<script[^>]*id=[""']serialized-server-data[""'][^>]*>(.*?)</script>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);

            if (ssdMatch.Success)
            {
                try
                {
                    object root = ParseJson(ssdMatch.Groups[1].Value);
                    ExtractAppleTrackLockups(root, col.Tracks);
                    if (col.Tracks.Count == 0)
                    {
                        ExtractAppleOgSongs(root, col.Tracks);
                    }
                }
                catch { }
            }

            // 2. Fallback JSON-LD (schema.org MusicPlaylist / MusicAlbum)
            if (col.Tracks.Count == 0)
            {
                MatchCollection ldMatches = Regex.Matches(
                    html,
                    @"<script[^>]*type=[""']application/ld\+json[""'][^>]*>(.*?)</script>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);

                for (int i = 0; i < ldMatches.Count; i++)
                {
                    try
                    {
                        object ldObj = ParseJson(ldMatches[i].Groups[1].Value);
                        string ldType = GetString(ldObj, "@type");
                        if (ldType == "MusicPlaylist" || ldType == "MusicAlbum")
                        {
                            col.CollectionTitle = FirstNonEmpty(GetString(ldObj, "name"), col.CollectionTitle);
                            IList tracks = GetList(ldObj, "track");
                            if (tracks != null)
                            {
                                for (int j = 0; j < tracks.Count; j++)
                                {
                                    object tr = tracks[j];
                                    string name = GetString(tr, "name");
                                    if (string.IsNullOrEmpty(name))
                                    {
                                        continue;
                                    }

                                    ResolvedTrack t = new ResolvedTrack();
                                    t.Title = name.Trim();
                                    t.Artist = ExtractJsonLdArtist(tr);
                                    t.DurationSeconds = ParseIsoDuration(GetString(tr, "duration"));
                                    col.Tracks.Add(t);
                                }
                            }
                            if (col.Tracks.Count > 0)
                            {
                                break;
                            }
                        }
                    }
                    catch { }
                }
            }

            return col;
        }

        private static void ExtractAppleTrackLockups(object node, List<ResolvedTrack> output)
        {
            if (node == null) return;

            IList list = node as IList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    ExtractAppleTrackLockups(list[i], output);
                }
                return;
            }

            IDictionary<string, object> dict = node as IDictionary<string, object>;
            if (dict == null) return;

            object kindObj;
            object itemsObj;
            if (dict.TryGetValue("itemKind", out kindObj)
                && string.Equals(Convert.ToString(kindObj), "trackLockup", StringComparison.OrdinalIgnoreCase)
                && dict.TryGetValue("items", out itemsObj)
                && itemsObj is IList)
            {
                IList items = (IList)itemsObj;
                for (int i = 0; i < items.Count; i++)
                {
                    object item = items[i];
                    string title = GetString(item, "title");
                    string artist = GetString(item, "artistName");
                    if (string.IsNullOrEmpty(artist))
                    {
                        artist = ExtractAppleSubtitleArtist(item);
                    }
                    if (!string.IsNullOrEmpty(title))
                    {
                        ResolvedTrack t = new ResolvedTrack();
                        t.Title = title.Trim();
                        t.Artist = (artist ?? string.Empty).Trim();
                        long? durMs = GetNullableLong(item, "duration");
                        if (durMs.HasValue && durMs.Value > 0)
                        {
                            t.DurationSeconds = (durMs.Value > 10000)
                                ? (int)Math.Round(durMs.Value / 1000.0)
                                : (int)durMs.Value;
                        }
                        output.Add(t);
                    }
                }
                return;
            }

            foreach (KeyValuePair<string, object> kv in dict)
            {
                ExtractAppleTrackLockups(kv.Value, output);
            }
        }

        private static void ExtractAppleOgSongs(object node, List<ResolvedTrack> output)
        {
            if (node == null) return;

            IList list = node as IList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    ExtractAppleOgSongs(list[i], output);
                }
                return;
            }

            IDictionary<string, object> dict = node as IDictionary<string, object>;
            if (dict == null) return;

            object ogSongsObj;
            if (dict.TryGetValue("ogSongs", out ogSongsObj) && ogSongsObj is IList)
            {
                IList ogSongs = (IList)ogSongsObj;
                for (int i = 0; i < ogSongs.Count; i++)
                {
                    object attr = GetDict(ogSongs[i], "attributes") ?? ogSongs[i];
                    string title = GetString(attr, "name");
                    string artist = GetString(attr, "artistName");
                    if (!string.IsNullOrEmpty(title))
                    {
                        ResolvedTrack t = new ResolvedTrack();
                        t.Title = title.Trim();
                        t.Artist = (artist ?? string.Empty).Trim();
                        long? durMs = GetNullableLong(attr, "durationInMillis");
                        if (durMs.HasValue && durMs.Value > 0)
                        {
                            t.DurationSeconds = (int)Math.Round(durMs.Value / 1000.0);
                        }
                        output.Add(t);
                    }
                }
                return;
            }

            foreach (KeyValuePair<string, object> kv in dict)
            {
                ExtractAppleOgSongs(kv.Value, output);
            }
        }

        private static string ExtractAppleSubtitleArtist(object trackItem)
        {
            IList links = GetList(trackItem, "subtitleLinks");
            if (links == null || links.Count == 0)
            {
                return string.Empty;
            }
            List<string> names = new List<string>();
            for (int i = 0; i < links.Count; i++)
            {
                string title = GetString(links[i], "title");
                if (!string.IsNullOrEmpty(title))
                {
                    names.Add(title.Trim());
                }
            }
            return string.Join(", ", names.ToArray());
        }

        private static string ExtractJsonLdArtist(object trackObj)
        {
            IDictionary<string, object> dict = trackObj as IDictionary<string, object>;
            if (dict == null) return string.Empty;

            object artistNode;
            if (!dict.TryGetValue("byArtist", out artistNode) && !dict.TryGetValue("author", out artistNode))
            {
                return string.Empty;
            }

            if (artistNode is string)
            {
                return ((string)artistNode).Trim();
            }
            if (artistNode is IDictionary<string, object>)
            {
                return GetString(artistNode, "name") ?? string.Empty;
            }
            IList arr = artistNode as IList;
            if (arr != null)
            {
                List<string> names = new List<string>();
                for (int i = 0; i < arr.Count; i++)
                {
                    string n = (arr[i] is string) ? (string)arr[i] : GetString(arr[i], "name");
                    if (!string.IsNullOrEmpty(n)) names.Add(n.Trim());
                }
                return string.Join(", ", names.ToArray());
            }
            return string.Empty;
        }

        // =====================================================================
        // ODESLI / SONGLINK FALLBACK (Public, sans clé API, ~10 req/min)
        // =====================================================================
        private static ResolvedTrack TryResolveViaOdesli(string sourceUrl)
        {
            try
            {
                string apiUrl = "https://api.song.link/v1-alpha.1/links?url=" + Uri.EscapeDataString(sourceUrl);
                object root = ParseJson(HttpGet(apiUrl));

                object linksByPlatform = GetDict(root, "linksByPlatform");
                string ytUrl = null;
                string ytEntityId = null;

                object ytObj = GetDict(linksByPlatform, "youtube");
                if (ytObj != null)
                {
                    ytUrl = GetString(ytObj, "url");
                    ytEntityId = GetString(ytObj, "entityUniqueId");
                }

                if (string.IsNullOrEmpty(ytUrl))
                {
                    object ytmObj = GetDict(linksByPlatform, "youtubeMusic");
                    if (ytmObj != null)
                    {
                        ytUrl = GetString(ytmObj, "url");
                        ytEntityId = GetString(ytmObj, "entityUniqueId");
                    }
                }

                ResolvedTrack track = new ResolvedTrack();
                track.SourceUrl = sourceUrl;
                track.DirectYouTubeUrl = ytUrl;

                object entities = GetDict(root, "entitiesByUniqueId");
                string primaryId = FirstNonEmpty(GetString(root, "entityUniqueId"), ytEntityId);
                if (entities != null && !string.IsNullOrEmpty(primaryId))
                {
                    object ent = GetDict(entities, primaryId);
                    if (ent != null)
                    {
                        track.Title = GetString(ent, "title");
                        track.Artist = GetString(ent, "artistName");
                    }
                }

                if (string.IsNullOrEmpty(track.DirectYouTubeUrl) && string.IsNullOrEmpty(track.Title))
                {
                    return null;
                }
                return track;
            }
            catch
            {
                return null;
            }
        }

        // =====================================================================
        // RECHERCHE YOUTUBE SANS CLÉ API (InnerTube -> HTML ytInitialData)
        // =====================================================================
        private static List<YouTubeCandidate> SearchYouTubeInnerTube(string query)
        {
            JavaScriptSerializer serializer = CreateSerializer();
            Dictionary<string, object> payload = new Dictionary<string, object>();
            Dictionary<string, object> context = new Dictionary<string, object>();
            Dictionary<string, object> client = new Dictionary<string, object>();
            client["clientName"] = "WEB";
            client["clientVersion"] = "2.20260101.00.00";
            client["hl"] = "en";
            client["gl"] = "US";
            context["client"] = client;
            payload["context"] = context;
            payload["query"] = query;

            string body = serializer.Serialize(payload);
            string json = HttpPostJson("https://www.youtube.com/youtubei/v1/search?prettyPrint=false", body);
            object root = serializer.DeserializeObject(json);

            List<YouTubeCandidate> results = new List<YouTubeCandidate>();
            CollectVideoRenderers(root, results);
            return results;
        }

        private static List<YouTubeCandidate> SearchYouTubeHtmlFallback(string query)
        {
            string html = HttpGet("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(query));
            Match m = Regex.Match(
                html,
                @"(?:var\s+ytInitialData|window\[[""']ytInitialData[""']\])\s*=\s*(\{.*?\});\s*</script>",
                RegexOptions.Singleline);

            if (!m.Success)
            {
                return new List<YouTubeCandidate>();
            }

            object root = ParseJson(m.Groups[1].Value);
            List<YouTubeCandidate> results = new List<YouTubeCandidate>();
            CollectVideoRenderers(root, results);
            return results;
        }

        private static void CollectVideoRenderers(object node, List<YouTubeCandidate> results)
        {
            if (node == null || results.Count >= 15) return;

            IList list = node as IList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    CollectVideoRenderers(list[i], results);
                }
                return;
            }

            IDictionary<string, object> dict = node as IDictionary<string, object>;
            if (dict == null) return;

            object vrObj;
            if (dict.TryGetValue("videoRenderer", out vrObj) && vrObj is IDictionary<string, object>)
            {
                string videoId = GetString(vrObj, "videoId");
                if (!string.IsNullOrEmpty(videoId))
                {
                    YouTubeCandidate c = new YouTubeCandidate();
                    c.VideoId = videoId;
                    c.Url = "https://www.youtube.com/watch?v=" + videoId;
                    c.Title = ExtractRunsText(GetDict(vrObj, "title"));
                    c.Channel = ExtractRunsText(GetDict(vrObj, "ownerText"));
                    c.DurationText = GetString(GetDict(vrObj, "lengthText"), "simpleText");
                    c.DurationSeconds = ParseColonDuration(c.DurationText);

                    // Ignore les livestreams (pas de durée)
                    if (c.DurationSeconds.HasValue)
                    {
                        results.Add(c);
                    }
                }
                return;
            }

            foreach (KeyValuePair<string, object> kv in dict)
            {
                CollectVideoRenderers(kv.Value, results);
            }
        }

        private static YouTubeCandidate PickBestCandidate(ResolvedTrack track, List<YouTubeCandidate> candidates)
        {
            string normTargetTitle = NormalizeText(track.Title);
            string normTargetArtist = NormalizeText(track.Artist);
            string[] titleWords = normTargetTitle.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string[] artistWords = normTargetArtist.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            string[] unwantedKeywords =
            {
                "cover", "karaoke", "reaction", "8d audio", "slowed", "sped up",
                "nightcore", "tutorial", "piano cover", "guitar cover", "live", "remix"
            };

            YouTubeCandidate best = candidates[0];
            int bestScore = int.MinValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                YouTubeCandidate c = candidates[i];
                int score = Math.Max(0, 10 - i); // Légère préférence pour le classement naturel YouTube

                string normYtTitle = NormalizeText(c.Title);
                string normYtChannel = NormalizeText(c.Channel);

                // Score de durée
                if (track.DurationSeconds.HasValue && c.DurationSeconds.HasValue)
                {
                    int diff = Math.Abs(track.DurationSeconds.Value - c.DurationSeconds.Value);
                    if (diff <= 3) score += 45;
                    else if (diff <= 10) score += 30;
                    else if (diff <= 15) score += 15;
                    else if (diff > 30) score -= 35;
                }

                // Mots du titre présents dans le titre YouTube
                for (int w = 0; w < titleWords.Length; w++)
                {
                    if (titleWords[w].Length >= 2 && normYtTitle.Contains(titleWords[w]))
                    {
                        score += 8;
                    }
                }

                // Artiste présent dans le titre ou le nom de la chaîne
                for (int w = 0; w < artistWords.Length; w++)
                {
                    if (artistWords[w].Length >= 2 &&
                        (normYtTitle.Contains(artistWords[w]) || normYtChannel.Contains(artistWords[w])))
                    {
                        score += 8;
                    }
                }

                // Bonus chaîne officielle / audio officiel
                if (normYtChannel.EndsWith(" topic") || normYtChannel.Contains("vevo") ||
                    normYtTitle.Contains("official audio") || normYtTitle.Contains("official video"))
                {
                    score += 12;
                }

                // Pénalité si mots parasites absents de la source originale
                for (int k = 0; k < unwantedKeywords.Length; k++)
                {
                    string kw = unwantedKeywords[k];
                    if (normYtTitle.Contains(kw) && !normTargetTitle.Contains(kw))
                    {
                        score -= 25;
                    }
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            return best;
        }

        // =====================================================================
        // UTILITAIRES HTTP / JSON / PARSING
        // =====================================================================
        private static HttpWebRequest CreateRequest(string url, string method)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.UserAgent = BrowserUserAgent;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Headers["Accept-Language"] = "en-US,en;q=0.9";
            return req;
        }

        private static string HttpGet(string url)
        {
            HttpWebRequest req = CreateRequest(url, "GET");
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream stream = resp.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static string HttpPostJson(string url, string jsonBody)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
            HttpWebRequest req = CreateRequest(url, "POST");
            req.ContentType = "application/json; charset=utf-8";
            req.ContentLength = bytes.Length;

            using (Stream reqStream = req.GetRequestStream())
            {
                reqStream.Write(bytes, 0, bytes.Length);
            }

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream respStream = resp.GetResponseStream())
            using (StreamReader reader = new StreamReader(respStream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 32 * 1024 * 1024;
            return serializer;
        }

        private static object ParseJson(string json)
        {
            return CreateSerializer().DeserializeObject(json);
        }

        private static object NavigatePath(object root, params string[] keys)
        {
            object current = root;
            for (int i = 0; i < keys.Length; i++)
            {
                IDictionary<string, object> dict = current as IDictionary<string, object>;
                if (dict == null || !dict.TryGetValue(keys[i], out current))
                {
                    return null;
                }
            }
            return current;
        }

        private static IDictionary<string, object> GetDict(object obj, string key)
        {
            IDictionary<string, object> dict = obj as IDictionary<string, object>;
            object val;
            if (dict != null && dict.TryGetValue(key, out val))
            {
                return val as IDictionary<string, object>;
            }
            return null;
        }

        private static IList GetList(object obj, string key)
        {
            IDictionary<string, object> dict = obj as IDictionary<string, object>;
            object val;
            if (dict != null && dict.TryGetValue(key, out val))
            {
                return val as IList;
            }
            return null;
        }

        private static string GetString(object obj, string key)
        {
            IDictionary<string, object> dict = obj as IDictionary<string, object>;
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val, CultureInfo.InvariantCulture);
            }
            return null;
        }

        private static long? GetNullableLong(object obj, string key)
        {
            IDictionary<string, object> dict = obj as IDictionary<string, object>;
            object val;
            if (dict == null || !dict.TryGetValue(key, out val) || val == null)
            {
                return null;
            }
            try
            {
                return Convert.ToInt64(val, CultureInfo.InvariantCulture);
            }
            catch
            {
                return null;
            }
        }

        private static string ExtractRunsText(object obj)
        {
            IList runs = GetList(obj, "runs");
            if (runs == null)
            {
                return GetString(obj, "simpleText") ?? string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < runs.Count; i++)
            {
                sb.Append(GetString(runs[i], "text"));
            }
            return sb.ToString();
        }

        private static int? ParseColonDuration(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string[] parts = text.Trim().Split(':');
            int total = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                int val;
                if (!int.TryParse(parts[i], out val)) return null;
                total = (total * 60) + val;
            }
            return total;
        }

        private static int? ParseIsoDuration(string iso)
        {
            if (string.IsNullOrWhiteSpace(iso)) return null;
            Match m = Regex.Match(iso, @"PT(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            int h = m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 0;
            int min = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
            int s = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
            int total = (h * 3600) + (min * 60) + s;
            return total > 0 ? (int?)total : null;
        }

        private static string ExtractMetaContent(string html, string propertyName)
        {
            string pattern1 = "<meta[^>]+property=[\"']" + Regex.Escape(propertyName) + "[\"'][^>]+content=[\"']([^\"']+)[\"']";
            Match m = Regex.Match(html, pattern1, RegexOptions.IgnoreCase);
            if (!m.Success)
            {
                string pattern2 = "<meta[^>]+content=[\"']([^\"']+)[\"'][^>]+property=[\"']" + Regex.Escape(propertyName) + "[\"']";
                m = Regex.Match(html, pattern2, RegexOptions.IgnoreCase);
            }
            return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value.Trim()) : null;
        }

        private static string ExtractQueryParam(string query, string paramName)
        {
            if (string.IsNullOrEmpty(query)) return null;
            Match m = Regex.Match(query, @"(?:^\?|&)" + Regex.Escape(paramName) + @"=([^&]+)", RegexOptions.IgnoreCase);
            return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : null;
        }

        private static string NormalizeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string decomposed = text.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < decomposed.Length; i++)
            {
                char ch = decomposed[i];
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
                else
                {
                    sb.Append(' ');
                }
            }
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        private static string FirstNonEmpty(params string[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(values[i]))
                {
                    return values[i].Trim();
                }
            }
            return null;
        }
    }
}