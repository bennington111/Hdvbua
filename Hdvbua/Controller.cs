using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Web;
using System.Linq;
using Shared.Engine.CORE;
using Lampac.Engine;
using Shared.Model.Templates;
using Hdvbua.Models;
using System.Net.Http;
using HtmlAgilityPack;
using System.IO;
using System.Text.RegularExpressions;
using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Lampac.Engine.CORE;

namespace Hdvbua.Controllers
{
    public class HdvbUa : BaseController
    {
        [HttpGet]
        [Route("hdvbua")]
        async public ValueTask<ActionResult> Index(long kinopoisk_id, string imdb_id = "", string title = "", string original_title = "", int year = 0, int t = -1, int s = -1, bool origsource = false, bool rjson = false)
        {
            var init = ModInit.HdvbUa;
            if (!init.enable)
                return Forbid();

            reset: var proxyManager = new ProxyManager(init);
            var proxy = proxyManager.Get();

            var oninvk = new HdvbuaInvoke
            (
               host,
               init.corsHost(),
               ongettourl => Lampac.Engine.CORE.HttpClient.Get(init.cors(ongettourl), timeoutSeconds: 8, proxy: proxy, headers: httpHeaders(init), statusCodeOK: false),
               streamfile => HostStreamProxy(init, streamfile, proxy: proxy),
               requesterror: () => { proxyManager.Refresh(); }
            );

            var cache = await InvokeCache<Result>(
                $"hdvbua:view:{kinopoisk_id}",
                cacheTime(40, init: init),
                proxyManager,
                async res => {
                    return await oninvk.Embed(kinopoisk_id, imdb_id, title, original_title, year);
                }
            );

            // fallback/reset логіка якщо треба

            var html = oninvk.Html(cache.Value, kinopoisk_id, imdb_id, title, original_title, t, s, rjson: rjson);
            if (rjson)
                return Content(html, "application/json; charset=utf-8");
            return Content(html, "text/html; charset=utf-8");
        }

        async ValueTask<Result> search(string imdb_id, long kinopoisk_id, int serial, string title, string original_title, int year)
        {
            string logFile = "D:/Lampac/diag_hdvbua_search.txt";
            void Log(string msg) { /*try { System.IO.File.AppendAllText(logFile, $"[{DateTime.Now:HH:mm:ss}] {msg}\n"); } catch {}*/ }
            //Log($"SEARCH CALLED: imdb_id={imdb_id}, kinopoisk_id={kinopoisk_id}, serial={serial}, title={title}, original_title={original_title}, year={year}");

            string memKey = $"HdvbUa:view:{kinopoisk_id}:{imdb_id}";
            if (hybridCache.TryGetValue(memKey, out Result res))
            {
                return res;
            }

            res = new Result();
            try
            {
                string searchTitle = title ?? original_title;
                if (string.IsNullOrWhiteSpace(searchTitle))
                    return null;
                string searchUrl = $"https://eneyida.tv/index.php?do=search&subaction=search&search_start=0&full_search=0&story={System.Web.HttpUtility.UrlEncode(searchTitle)}";
                //Log($"searchUrl={searchUrl}");
                using var httpClient = new System.Net.Http.HttpClient();
                var searchHtml = await httpClient.GetStringAsync(searchUrl);
                var rows = searchHtml.Split("<article ");
                //Log($"search results count={rows.Length - 1}");
                string? stitle = (title ?? "").ToLower().Trim();
                string? sorig = (original_title ?? "").ToLower().Trim();
                string syear = year > 0 ? year.ToString() : null;
                //Log($"syear (from input year) = {syear}");
                string bestLink = null;
                int bestLev = int.MaxValue;
                string bestTitle = null;
                var candidates = new List<(string mainTitle, string origTitle, string foundYear, string newslink)>();
                foreach (string row in rows.Skip(1))
                {
                    if (row.Contains(">Анонс</div>") || row.Contains(">Трейлер</div>"))
                        continue;
                    string newslink = System.Text.RegularExpressions.Regex.Match(row, "href=\"(https?://[^/]+/[^\\\"]+\\.html)\"").Groups[1].Value;
                    if (string.IsNullOrWhiteSpace(newslink))
                        continue;
                    //Log($"candidate newslink={newslink}");
                    string mainTitle = System.Text.RegularExpressions.Regex.Match(row, "<a[^>]+class=\"short_title\"[^>]*>([^<]+)</a>").Groups[1].Value.Trim().ToLower();
                    var g = System.Text.RegularExpressions.Regex.Match(row, "class=\"short_subtitle\">(<a [^>]+>([0-9]{4})</a>)?([^<]+)</div>").Groups;
                    string origTitle = System.Net.WebUtility.HtmlDecode(g[3].Value.Replace("&bull;", "")).ToLower().Trim();
                    string foundYear = g[2].Value;
                    //Log($"foundYear (from search result) = {foundYear}");
                    bool mainTitleEq = !string.IsNullOrEmpty(mainTitle) && mainTitle == stitle;
                    bool origTitleEq = !string.IsNullOrEmpty(origTitle) && origTitle == sorig;
                    bool yearEq = !string.IsNullOrEmpty(syear) && foundYear == syear;
                    //Log($"yearEq = {yearEq} (syear={syear}, foundYear={foundYear})");
                    //Log($"CANDIDATE: mainTitle={mainTitle}, origTitle={origTitle}, foundYear={foundYear}, newslink={newslink}");
                    if (yearEq && (mainTitleEq || origTitleEq))
                    {
                        //Log($"OK: exact match newslink={newslink}, mainTitle={mainTitle}, origTitle={origTitle}, foundYear={foundYear}");
                        string filmUrl = newslink;
                        if (!filmUrl.StartsWith("http"))
                            filmUrl = "https://eneyida.tv" + filmUrl;
                        //Log($"try filmUrl={filmUrl}");

                        var filmHtml = await httpClient.GetStringAsync(filmUrl);
                        var doc = new HtmlAgilityPack.HtmlDocument();
                        doc.LoadHtml(filmHtml);
                        var playerLinks = doc.DocumentNode.SelectNodes("//iframe[contains(@src, 'hdvbua.pro/embed') or contains(@src, 'hdvbua.pro/vid')] | //a[contains(@href, 'hdvbua.pro/embed') or contains(@href, 'hdvbua.pro/vid')]");
                        string playerUrl = null;
                        if (playerLinks != null)
                        {
                            foreach (var node in playerLinks)
                            {
                                string url = node.GetAttributeValue("src", null) ?? node.GetAttributeValue("href", null);
                                if (string.IsNullOrEmpty(url)) continue;
                                if (url.Contains("trailer") || url.Contains("?tr=1")) continue;
                                playerUrl = url;
                                break;
                            }
                        }
                        if (string.IsNullOrEmpty(playerUrl)) { /*Log($"skip: no playerUrl");*/ continue; }
                        if (!playerUrl.StartsWith("http"))
                            playerUrl = "https://hdvbua.pro" + playerUrl;
                        //Log($"try playerUrl={playerUrl}");

                        var playerHtml = await httpClient.GetStringAsync(playerUrl);
                        var fileMatches = System.Text.RegularExpressions.Regex.Matches(
                            playerHtml,
                            @"file\s*[:=]\s*['""](.+?)['""]",
                            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline
                        );
                        //Log($"file: matches found={fileMatches.Count}");
                        foreach (System.Text.RegularExpressions.Match fileMatch in fileMatches)
                        {
                            string fileJson = fileMatch.Groups[1].Value;
                            if (fileJson.TrimStart().StartsWith("[{"))
                            {
                                try
                                {
                                    var arr = Newtonsoft.Json.Linq.JArray.Parse(fileJson);
                                    bool hasFolder = arr.Any(x => x["folder"] != null);
                                    //Log($"file: is array, hasFolder={hasFolder}");
                                    if (hasFolder)
                                    {
                                        //Log($"SUCCESS: serial found");
                                        var serialDict = new Dictionary<string, List<Hdvbua.Models.Voice>>();
                                        foreach (var voiceObj in arr)
                                        {
                                            string voiceName = voiceObj["title"]?.ToString() ?? "HDVBua";
                                            var seasons = voiceObj["folder"] as Newtonsoft.Json.Linq.JArray;
                                            if (seasons == null) continue;
                                            foreach (var seasonObj in seasons)
                                            {
                                                string seasonTitle = seasonObj["title"]?.ToString() ?? "1 сезон";
                                                var seasonMatch = System.Text.RegularExpressions.Regex.Match(seasonTitle, @"(\d+)");
                                                string seasonNum = seasonMatch.Success ? seasonMatch.Groups[1].Value : "1";
                                                var episodesArr = seasonObj["folder"] as Newtonsoft.Json.Linq.JArray;
                                                if (episodesArr == null) continue;
                                                var episodes = new List<Hdvbua.Models.Episode>();
                                                foreach (var epObj in episodesArr)
                                                {
                                                    string epTitle = epObj["title"]?.ToString() ?? "";
                                                    string epM3u8 = epObj["file"]?.ToString() ?? "";
                                                    string epId = epObj["id"]?.ToString() ?? "";
                                                    string epPoster = epObj["poster"]?.ToString() ?? "";
                                                    string epSubtitle = epObj["subtitle"]?.ToString() ?? "";
                                                    if (string.IsNullOrEmpty(epM3u8)) continue;
                                                    episodes.Add(new Hdvbua.Models.Episode
                                                    {
                                                        title = epTitle,
                                                        file = epM3u8,
                                                        id = epId,
                                                        poster = epPoster,
                                                        subtitle = epSubtitle
                                                    });
                                                }
                                                var season = new Hdvbua.Models.Season
                                                {
                                                    title = seasonTitle,
                                                    folder = episodes
                                                };
                                                var voice = new Hdvbua.Models.Voice
                                                {
                                                    title = voiceName,
                                                    folder = new List<Hdvbua.Models.Season> { season }
                                                };
                                                if (!serialDict.ContainsKey(seasonNum))
                                                    serialDict[seasonNum] = new List<Hdvbua.Models.Voice>();
                                                serialDict[seasonNum].Add(voice);
                                            }
                                        }
                                        res.serial = serialDict;
                                        hybridCache.Set(memKey, res, cacheTime(10));
                                        return res;
                                    }
                                    else
                                    {
                                        Log($"skip: array but no folder");
                                    }
                                }
                                catch (Exception ex) { Log($"skip: array parse error {ex.Message}"); }
                            }
                            else if (fileJson.Contains(".m3u8"))
                            {
                                Log($"file: is m3u8 string");
                                string m3u8 = fileJson;
                                string maxQuality = "auto";
                                try
                                {
                                    var m3u8Content = await httpClient.GetStringAsync(m3u8);
                                    var qualities = System.Text.RegularExpressions.Regex.Matches(m3u8Content, @"RESOLUTION=\d+x(\d+)");
                                    int max = 0;
                                    foreach (System.Text.RegularExpressions.Match match in qualities)
                                    {
                                        if (int.TryParse(match.Groups[1].Value, out int h) && h > max)
                                            max = h;
                                    }
                                    if (max >= 2160) maxQuality = "2160p";
                                    else if (max >= 1440) maxQuality = "1440p";
                                    else if (max >= 1080) maxQuality = "1080p";
                                    else if (max >= 720) maxQuality = "720p";
                                    else if (max >= 480) maxQuality = "480p";
                                    else if (max > 0) maxQuality = $"{max}p";
                                }
                                catch { }
                                res.movie = new List<Movie>()
                                {
                                    new Movie()
                                    {
                                        translation = string.IsNullOrEmpty(mainTitle) ? "HDVBua" : $"{mainTitle} (HDVBua)",
                                        links = new List<(string, string)> { (m3u8, maxQuality) }
                                    }
                                };
                                hybridCache.Set(memKey, res, cacheTime(10));
                                Log($"SUCCESS: movie found");
                                return res;
                            }
                            else
                            {
                                Log($"skip: file unknown type");
                            }
                        }
                    }
                    if (yearEq)
                    {
                        candidates.Add((mainTitle, origTitle, foundYear, newslink));
                    }
                }
                if (candidates.Count > 0)
                {
                    Log($"NO EXACT MATCH: candidates count={candidates.Count}");
                    res.candidates = candidates.Select(c => new Candidate { mainTitle = c.mainTitle, origTitle = c.origTitle, year = c.foundYear, link = c.newslink }).ToList();
                    return res;
                }
                Log($"NO MATCH FOUND");
                return null;
            }
            catch (Exception ex)
            {
                Log($"EXCEPTION: {ex.Message}");
                return null;
            }
        }

        static int LevenshteinDistance(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b?.Length ?? 0;
            if (string.IsNullOrEmpty(b)) return a.Length;
            int[,] d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(
                        Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                        d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }
    }
}
