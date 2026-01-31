using System;
using System.Linq;
using Hdvbua.Models;
using Shared.Model.Templates;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Web;
using System.Threading.Tasks;
using System.Collections.Generic;
using Lampac.Engine.CORE;
using CoreHttpClient = Lampac.Engine.CORE.HttpClient;

namespace Hdvbua.Controllers
{
    public class HdvbuaInvoke
    {
        string? host;
        string apihost;
        Func<string, ValueTask<string?>> onget;
        Func<string, string> onstreamfile;
        Action? requesterror;

        public HdvbuaInvoke(string? host, string apihost, Func<string, ValueTask<string?>> onget, Func<string, string> onstreamfile, Action? requesterror = null)
        {
            this.host = host != null ? $"{host}/" : null;
            this.apihost = apihost;
            this.onget = onget;
            this.onstreamfile = onstreamfile;
            this.requesterror = requesterror;
        }

        // Пошук і парсинг фільму/серіалу на eneyida.tv, повертає Result (movie або serial)
        public async ValueTask<Result?> Embed(long kinopoisk_id, string imdb_id, string title, string original_title, int year = 0)
        {
            //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] EMBED CALLED: kinopoisk_id={kinopoisk_id}, title={title}, original_title={original_title}, year={year}\n");
            // 1. Пошук фільму/серіалу по kinopoisk_id
            int MAX_PAGES = 6;
            int page = 0;
            bool found = false;
            string? selectedNewslink = null;
            string? selectedMainTitle = null;
            string? selectedOrigTitle = null;
            string? selectedFoundYear = null;
            string syear = year > 0 ? year.ToString() : null;
            string stitle = (title ?? "").ToLower().Trim();
            string sorig = (original_title ?? "").ToLower().Trim();
            for (; page < MAX_PAGES && !found; page++)
            {
                int search_start = page; // eneyida.tv використовує search_start=0,1,2...
                string searchUrl = $"https://eneyida.tv/index.php?do=search&subaction=search&search_start={search_start}&full_search=0&story={HttpUtility.UrlEncode(title ?? original_title)}";
                string searchHtml = await CoreHttpClient.Get(searchUrl);
                if (string.IsNullOrEmpty(searchHtml)) {
                    //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] RETURN NULL: searchHtml empty (page={page})\n");
                    break;
                }
            var rows = searchHtml.Split("<article ");
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] search results count={rows.Length - 1} (page={page})\n");
            foreach (string row in rows.Skip(1))
            {
                if (row.Contains(">Анонс</div>") || row.Contains(">Трейлер</div>"))
                    continue;
                string newslink = Regex.Match(row, "href=\"(https?://[^/]+/[^\\\"]+\\.html)\"").Groups[1].Value;
                    if (string.IsNullOrWhiteSpace(newslink))
                        continue;
                    string mainTitle = Regex.Match(row, "<a[^>]+class=\"short_title\"[^>]*>([^<]+)</a>").Groups[1].Value.Trim().ToLower();
                    var g = Regex.Match(row, "class=\"short_subtitle\">(<a [^>]+>([0-9]{4})</a>)?([^<]+)</div>").Groups;
                    string origTitle = System.Net.WebUtility.HtmlDecode(g[3].Value.Replace("&bull;", "")).ToLower().Trim();
                    string foundYear = g[2].Value;
                    bool mainTitleEq = !string.IsNullOrEmpty(mainTitle) && mainTitle == stitle;
                    bool origTitleEq = !string.IsNullOrEmpty(origTitle) && origTitle == sorig;
                    bool yearEq = !string.IsNullOrEmpty(syear) && foundYear == syear;
                    //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] CANDIDATE: mainTitle={mainTitle}, origTitle={origTitle}, foundYear={foundYear}, yearEq={yearEq}, mainTitleEq={mainTitleEq}, origTitleEq={origTitleEq}, newslink={newslink}, page={page}\n");
                    if (yearEq && (mainTitleEq || origTitleEq))
                    {
                        //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] OK: exact match newslink={newslink}, mainTitle={mainTitle}, origTitle={origTitle}, foundYear={foundYear}, page={page}\n");
                        selectedNewslink = newslink;
                        selectedMainTitle = mainTitle;
                        selectedOrigTitle = origTitle;
                        selectedFoundYear = foundYear;
                        found = true;
                        break;
                    }
                    // Якщо не знайдено ідеального збігу, зберігаємо першого кандидата як fallback
                    if (selectedNewslink == null)
                    {
                        selectedNewslink = newslink;
                        selectedMainTitle = mainTitle;
                        selectedOrigTitle = origTitle;
                        selectedFoundYear = foundYear;
                    }
                }
            }
            if (string.IsNullOrEmpty(selectedNewslink)) { //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] RETURN NULL: filmUrl empty (pages checked={page})\n");
                requesterror?.Invoke();
                return null;
            }
            // Якщо рік задано і не знайдено точного збігу на жодній сторінці — повертаємо null
            if (!string.IsNullOrEmpty(syear) && !found)
            {
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] RETURN NULL: no exact match for year and title on all pages (syear={syear})\n");
                requesterror?.Invoke();
                return null;
            }
            if (string.IsNullOrEmpty(syear))
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] WARNING: year not provided, using first candidate (pages checked={page})\n");
                ;
            else if (!(selectedFoundYear == syear && (selectedMainTitle == stitle || selectedOrigTitle == sorig)))
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] WARNING: no exact match, using first candidate: mainTitle={selectedMainTitle}, origTitle={selectedOrigTitle}, foundYear={selectedFoundYear}, pages checked={page}\n");
                ;
            string filmUrl = selectedNewslink;

            // 2. Парсинг сторінки фільму/серіалу
            string? filmHtml = await CoreHttpClient.Get(filmUrl);
            if (string.IsNullOrEmpty(filmHtml)) { //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] RETURN NULL: filmHtml empty\n");
                requesterror?.Invoke();
                return null;
            }
            var h1 = Regex.Match(filmHtml, "<h1[^>]*>([^<]+)</h1>").Groups[1].Value.Trim();

            // 3. Пошук iframe hdvbua.pro
            var iframe = Regex.Match(filmHtml, "<iframe[^>]+src=[\"']([^\"']*hdvbua\\.pro[^\"']*)[\"']", RegexOptions.IgnoreCase);
            if (!iframe.Success) { //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] RETURN NULL: iframe not found\n");
                requesterror?.Invoke();
                return null;
            }
            string playerUrl = iframe.Groups[1].Value;
            if (!playerUrl.StartsWith("http")) playerUrl = "https://hdvbua.pro" + playerUrl;

            string? playerHtml = await CoreHttpClient.Get(playerUrl);
            if (string.IsNullOrEmpty(playerHtml)) { //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] RETURN NULL: playerHtml empty\n");
                requesterror?.Invoke();
                return null;
            }

            // 4. Парсинг file:'...' (серіал) або <source>/<video> (фільм)
            var fileMatch = Regex.Match(playerHtml, @"file\s*[:=]\s*['""](\[.*?\])['""]", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (fileMatch.Success && fileMatch.Groups[1].Value.TrimStart().StartsWith("[{") )
            {
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] SERIAL JSON: {fileMatch.Groups[1].Value}\n");
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] SERIAL BLOCK FOUND\n");
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] SERIAL BLOCK FOUND, root.Count={root?.Count}\n");
                var root = System.Text.Json.JsonSerializer.Deserialize<List<Voice>>(fileMatch.Groups[1].Value);
                if (root == null || root.Count == 0) { /*System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] RETURN NULL: serial root empty\n");*/ return null; }
                var serialDict = ToSerialDict(root);
                // Додаємо TMDB-постер для серіалів, якщо його немає у hdvbua
                string tmdbPoster = Shared.Model.Base.PosterApi.Find(kinopoisk_id, imdb_id);
                foreach (var voices in serialDict.Values)
                {
                    foreach (var voice in voices)
                    {
                        if (voice.folder != null)
                        {
                            foreach (var season in voice.folder)
                            {
                                if (season.folder != null)
                                {
                                    foreach (var episode in season.folder)
                                    {
                                        if (string.IsNullOrEmpty(episode.poster))
                                            episode.poster = tmdbPoster;
                                    }
                                }
                            }
                        }
                    }
                }
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] SERIAL KEYS: {string.Join(",", serialDict.Keys)}\n");
                foreach (var key in serialDict.Keys)
                {
                    var voices = serialDict[key];
                    foreach (var voice in voices)
                    {
                        //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] SEASON {key}, VOICE {voice.title}, EPISODES: {voice.folder?.Count}\n");
                    }
                }
                return new Result { foundTitle = h1, serial = serialDict };
            }
            else
            {
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] MOVIE BLOCK\n");
                string m3u8 = Regex.Match(playerHtml, @"file:\s*""([^""]+\.m3u8)""").Groups[1].Value;
                if (string.IsNullOrEmpty(m3u8))
                {
                    m3u8 = Regex.Match(playerHtml, @"src=""([^""]+\.m3u8)""").Groups[1].Value;
                }
                if (string.IsNullOrEmpty(m3u8)) { //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] RETURN NULL: m3u8 empty\n");
                    return null;
                }
                return new Result
                {
                    foundTitle = h1,
                    movie = new List<Movie> { new Movie { translation = h1 + " (HDVBua)", links = new List<(string, string)> { (m3u8, "auto") } } }
                };
            }
        }

        // Перетворює список озвучок у словник сезонів для швидкого доступу
        Dictionary<string, List<Voice>> ToSerialDict(List<Voice> root)
        {
            //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] ToSerialDict: voices={root.Count}\n");
            var dict = new Dictionary<string, List<Voice>>();
            foreach (var voice in root)
            {
                //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] ToSerialDict: voice={voice.title}, seasons={voice.folder?.Count}\n");
                if (voice.folder != null)
                {
                    foreach (var season in voice.folder)
                    {
                        //System.IO.File.AppendAllText("D:/Lampac/diag_hdvbua_invoke.txt", $"[{DateTime.Now:HH:mm:ss}] ToSerialDict: season.title={season.title}, episodes={season.folder?.Count}\n");
                        string seasonNum = System.Text.RegularExpressions.Regex.Match(season.title, @"(\d+)").Groups[1].Value;
                        if (!dict.ContainsKey(seasonNum)) dict[seasonNum] = new List<Voice>();
                        if (!dict[seasonNum].Contains(voice))
                            dict[seasonNum].Add(voice);
                    }
                }
            }
            return dict;
        }

        // Формує HTML для результату (серіал/фільм): вибір сезонів, озвучок, серій
        public string Html(Result? md, long kinopoisk_id, string imdb_id, string title, string original_title, int t, int s, bool rjson = false)
        {
            if (md == null)
                return string.Empty;

            string enc_title = System.Web.HttpUtility.UrlEncode(title);
            string enc_original_title = System.Web.HttpUtility.UrlEncode(original_title);

            // Фільм
            if (md.movie != null && md.movie.Count > 0)
            {
                var tpl = new MovieTpl(md.foundTitle ?? title, original_title);
                foreach (var movie in md.movie)
                {
                    var streamquality = new StreamQualityTpl(movie.links);
                    tpl.Append(movie.translation, streamquality.Firts().link, streamquality: streamquality);
                }
                return rjson ? tpl.ToJson() : tpl.ToHtml();
            }
            // Серіал
            if (md.serial != null && md.serial.Count > 0)
            {
                try
                {
                    // s == -1: тільки вибір сезонів
                    if (s == -1)
                    {
                        var hashseason = new HashSet<string>();
                        var tpl = new Shared.Model.Templates.SeasonTpl();
                        foreach (var voice in md.serial.SelectMany(x => x.Value))
                        {
                            foreach (var season in voice.folder)
                            {
                                if (hashseason.Contains(season.title))
                                    continue;
                                hashseason.Add(season.title);
                                string seasonNum = System.Text.RegularExpressions.Regex.Match(season.title, @"(\d+)").Groups[1].Value;
                                if (string.IsNullOrEmpty(seasonNum))
                                    continue;
                                string link = $"{host.TrimEnd('/')}/hdvbua?rjson={rjson}&kinopoisk_id={kinopoisk_id}&imdb_id={imdb_id}&title={enc_title}&original_title={enc_original_title}&s={seasonNum}";
                                tpl.Append(season.title, link, seasonNum);
                            }
                        }
                        return tpl.ToHtml();
                    }
                    // s >= 1: вибір озвучок + серії
                    else
                    {
                        // Вибір озвучок
                        var vtpl = new Shared.Model.Templates.VoiceTpl();
                var voices = md.serial.ContainsKey(s.ToString()) ? md.serial[s.ToString()] : null;
                if (voices == null || voices.Count == 0)
                    return string.Empty;
                        if (t == -1)
                            t = 0;
                for (int i = 0; i < voices.Count; i++)
                {
                            if (voices[i].folder.FirstOrDefault(f => {
                                var m = System.Text.RegularExpressions.Regex.Match(f.title, @"(\d+)");
                                return m.Success && m.Groups[1].Value == s.ToString();
                            }) == null)
                                continue;
                            string link = $"{host.TrimEnd('/')}/hdvbua?rjson={rjson}&kinopoisk_id={kinopoisk_id}&imdb_id={imdb_id}&title={enc_title}&original_title={enc_original_title}&s={s}&t={i}";
                            vtpl.Append(voices[i].title, t == i, link);
                        }
                        // Серії з потрібного сезону у вибраній озвучці
                var selectedVoice = voices[t];
                        var selectedSeason = selectedVoice.folder.FirstOrDefault(f => {
                            var m = System.Text.RegularExpressions.Regex.Match(f.title, @"(\d+)");
                            return m.Success && m.Groups[1].Value == s.ToString();
                        });
                        if (selectedSeason == null)
                            return vtpl.ToHtml();
                        var etpl = new Shared.Model.Templates.EpisodeTpl(selectedSeason.folder.Count);
                        for (int epIdx = 0; epIdx < selectedSeason.folder.Count; epIdx++)
                        {
                            var episode = selectedSeason.folder[epIdx];
                            string tmdbPoster = Shared.Model.Base.PosterApi.Find(kinopoisk_id, imdb_id);
                            if (string.IsNullOrWhiteSpace(episode.poster) || episode.poster.Contains("noimage") || episode.poster.Contains("/default"))
                                episode.poster = tmdbPoster;
                            // Витягуємо номер серії з file (sXXeYY), якщо не знайдено — з назви, якщо і там немає — індекс
                            var match = System.Text.RegularExpressions.Regex.Match(episode.file ?? "", @"s(\\d+)e(\\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            string epNum = match.Success ? match.Groups[2].Value : System.Text.RegularExpressions.Regex.Match(episode.title ?? "", @"\\d+").Value;
                            if (string.IsNullOrEmpty(epNum))
                                epNum = (epIdx + 1).ToString();
                            // --- Додаємо субтитри ---
                            Shared.Model.Templates.SubtitleTpl? subtitles = null;
                            if (!string.IsNullOrEmpty(episode.subtitle))
                            {
                                var subMatch = System.Text.RegularExpressions.Regex.Match(episode.subtitle, @"\[([^\]]+)\](https?://[^,]+)");
                                if (subMatch.Success)
                                {
                                    subtitles = new Shared.Model.Templates.SubtitleTpl(1);
                                    while (subMatch.Success)
                                    {
                                        subtitles.Value.Append(subMatch.Groups[1].Value, subMatch.Groups[2].Value);
                                        subMatch = subMatch.NextMatch();
                                    }
                                }
                            }
                            etpl.Append(episode.title, title ?? original_title, s.ToString(), epNum, episode.file, subtitles: subtitles);
                        }
                        return vtpl.ToHtml() + etpl.ToHtml();
                    }
                }
                catch { return string.Empty; }
            }
            return string.Empty;
        }
    }
} 