
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AngleSharp;
using AngleSharp.Dom;
using Dega.Team.WebApp.Data;
using Dega.Team.WebApp.Data.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Caching.Memory;

namespace Dega.Team.WebApp.Integrations.University;

public record DstuNewsItem(
    string Title,
    string Category,
    string DateText,
    string Url,
    string ImageUrl,
    string Location = "г. Ростов-на-Дону, пл. Гагарина, 1",
    DateTime? ParsedDate = null,
    string Body = "",
    string? AdminKey = null,
    bool IsManual = false,
    string VideoUrl = "")
{
    private const string DefaultEventImagePath = "/images/events/dstu-banner.svg";

    public bool IsTop { get; init; }

    public bool HasImage =>
        !string.IsNullOrWhiteSpace(ImageUrl) &&
        !ImageUrl.EndsWith(DefaultEventImagePath, StringComparison.OrdinalIgnoreCase);
}

public interface IDstuNewsService
{
    Task<List<DstuNewsItem>> GetLatestNewsAsync(
        string? categoryFilter = null);

    Task<List<DstuNewsItem>> GetLatestNewsPageAsync(
        int page = 1,
        string? categoryFilter = null);

    Task<List<DstuNewsItem>> GetLatestNewsPageAsync(
        string? categoryFilter,
        int page,
        int pageSize);

    Task<List<DstuNewsItem>> GetNewsPageAsync(
        int page = 1,
        string? categoryFilter = null);

    Task<List<DstuNewsItem>> GetLocalEventsAsync(
        string? categoryFilter = null,
        string? locationFilter = null);

    Task<List<DstuNewsItem>> SearchAllAsync(string query);
}

public class DstuNewsService : IDstuNewsService
{
    private const string BaseUrl = "https://news.donstu.ru/";
    private const string NewsUrl = BaseUrl + "news/";

    private readonly HttpClient _httpClient;
    private readonly IMemoryCache? _cache;
    private readonly IDbContextFactory<ApplicationDbContext>? _dbContextFactory;
    private readonly ILogger<DstuNewsService>? _logger;

    public DstuNewsService(
        HttpClient httpClient,
        IWebHostEnvironment? env = null,
        ILogger<DstuNewsService>? logger = null,
        IMemoryCache? cache = null,
        IDbContextFactory<ApplicationDbContext>? dbContextFactory = null)
    {
        _httpClient = httpClient;
        _cache = cache;
        _dbContextFactory = dbContextFactory;
        _logger = logger;

        if (!_httpClient.DefaultRequestHeaders.Contains("User-Agent"))
        {
            _httpClient.DefaultRequestHeaders.Add(
                "User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/128.0.0.0 Safari/537.36");
        }
    }

    public Task<List<DstuNewsItem>> GetLatestNewsAsync(
        string? categoryFilter = null)
    {
        return GetNewsPageAsync(1, categoryFilter);
    }

    public Task<List<DstuNewsItem>> GetLatestNewsPageAsync(
        int page = 1,
        string? categoryFilter = null)
    {
        return GetNewsPageAsync(page, categoryFilter);
    }

    public async Task<List<DstuNewsItem>> GetLatestNewsPageAsync(
        string? categoryFilter,
        int page,
        int pageSize)
    {
        var items = await GetNewsPageAsync(page, categoryFilter);

        // The university portal already paginates its own listing. Do not Take(pageSize)
        // here: doing so discards the tail of each source page and makes later pages
        // appear to contain duplicates or missing records.
        return items;
    }

    public async Task<List<DstuNewsItem>> GetNewsPageAsync(
        int page = 1,
        string? categoryFilter = null)
    {
        var cacheKey = $"dstu-news:{page}:{categoryFilter ?? ""}";
        if (_cache?.TryGetValue(cacheKey, out List<DstuNewsItem>? cached) == true &&
            cached is not null)
        {
            return cached;
        }

        var result = new List<DstuNewsItem>();

        try
        {
            // The source site uses Bitrix pagination. Keep the source page number intact;
            // each click in DEGA.TEAM requests the next real page from this listing.
            var url = page <= 1
                ? NewsUrl
                : $"{NewsUrl}?PAGEN_1={page}";

            var html = await GetHtmlWithRetryAsync(url);
            var context = BrowsingContext.New(Configuration.Default);
            var document = await context.OpenAsync(req => req.Content(html));
            var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Parse cards from their headings instead of every nested /news/ link.
            // The portal places links on both image and title, which previously
            // caused the same card to be collected more than once.
            foreach (var heading in document.QuerySelectorAll("h1, h2, h3, h4"))
            {
                var title = Regex.Replace(heading.TextContent ?? string.Empty, @"\s+", " ").Trim();
                if (title.Length < 14 || title.Length > 400) continue;

                var card = FindCardContainer(heading, "/news/");
                if (card is null) continue;

                var linkEl = heading.Closest("a")
                             ?? card.QuerySelector("a[href*='/news/']");
                var href = linkEl?.GetAttribute("href");
                if (string.IsNullOrWhiteSpace(href)) continue;

                var fullUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? href
                    : new Uri(new Uri(BaseUrl), href).ToString();
                fullUrl = CanonicalizeUrl(fullUrl);
                if (!fullUrl.Contains("/news/", StringComparison.OrdinalIgnoreCase) ||
                    fullUrl.TrimEnd('/').Equals(NewsUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase) ||
                    !seenUrls.Add(fullUrl) || !seenTitles.Add(NormalizeTitle(title)))
                    continue;

                var image = card.QuerySelector("img, [style*='background']");
                var rawSrc = ExtractImageSource(image) ?? ExtractRawImageSrc(card);
                var blockText = card.TextContent ?? title;
                var bodyText = card.QuerySelector("p")?.TextContent.Trim() ?? title;
                if (IsApplicantContent(title, blockText)) continue;
                result.Add(new DstuNewsItem(
                    title,
                    DetectCategory(blockText),
                    ExtractDate(blockText),
                    fullUrl,
                    ToProxyUrl(rawSrc, BaseUrl),
                    "ДГТУ, пл. Гагарина, 1",
                    null,
                    bodyText));
            }

            // Some source templates render the card title as a linked paragraph
            // rather than a heading. Use these only when the heading parser found none.
            if (result.Count == 0)
            {
                foreach (var link in document.QuerySelectorAll("a[href*='/news/']"))
                {
                    var href = link.GetAttribute("href");
                    var title = Regex.Replace(link.QuerySelector("img")?.GetAttribute("alt") ?? link.TextContent ?? "", @"\s+", " ").Trim();
                    if (string.IsNullOrWhiteSpace(href) || title.Length < 14 || title.Length > 400) continue;
                    var fullUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        ? href : new Uri(new Uri(BaseUrl), href).ToString();
                    fullUrl = CanonicalizeUrl(fullUrl);
                    if (!fullUrl.Contains("/news/", StringComparison.OrdinalIgnoreCase) ||
                        fullUrl.TrimEnd('/').Equals(NewsUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase) ||
                        !seenUrls.Add(fullUrl) || !seenTitles.Add(NormalizeTitle(title))) continue;
                    var card = FindCardContainer(link, "/news/") ?? link;
                    var rawSrc = ExtractImageSource(card.QuerySelector("img")) ?? ExtractRawImageSrc(card);
                    var text = card.TextContent ?? title;
                    if (IsApplicantContent(title, text)) continue;
                    result.Add(new DstuNewsItem(title, DetectCategory(text), ExtractDate(text), fullUrl,
                        ToProxyUrl(rawSrc, BaseUrl), "ДГТУ, пл. Гагарина, 1", null,
                        card.QuerySelector("p")?.TextContent.Trim() ?? title));
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            // Never cache an empty page: the UI can retry and the previous cached
            // page remains available if the university portal is temporarily slow.
            if (_cache?.TryGetValue(cacheKey, out List<DstuNewsItem>? stale) == true && stale is not null)
                return stale;
            throw;
        }

        if (!string.IsNullOrEmpty(categoryFilter))
        {
            result = result
                .Where(x => x.Category == categoryFilter)
                .ToList();
        }

        if (result.Count > 0)
            _cache?.Set(cacheKey, result, TimeSpan.FromMinutes(10));
        return result;
    }

    public async Task<List<DstuNewsItem>> GetLocalEventsAsync(
        string? categoryFilter = null,
        string? locationFilter = null)
    {
        // The public university calendar is no longer imported. The events feed is
        // populated exclusively by events created and approved inside DEGA.TEAM.
        var manualEvents = await GetManualEventsAsync();
        return await FilterAndSortEventsAsync(manualEvents, categoryFilter, locationFilter);
    }

    private async Task<List<DstuNewsItem>> FilterAndSortEventsAsync(
        List<DstuNewsItem> events,
        string? categoryFilter,
        string? locationFilter)
    {
        var eventsWithOverrides = await ApplyEventAdminOverridesAsync(events);
        return eventsWithOverrides
            .Where(item =>
                item.IsTop ||
                (string.IsNullOrEmpty(categoryFilter) ||
                 item.Category.Equals(categoryFilter, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrEmpty(locationFilter) ||
                 item.Location.Contains(locationFilter, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.IsTop)
            .ThenBy(item => item.ParsedDate ?? DateTime.MaxValue)
            .ToList();
    }

    private static string NormalizeDeduplicationText(string? value) =>
        Regex.Replace((value ?? string.Empty).Replace('ё', 'е').Replace('Ё', 'Е'), @"[^\p{L}\p{N}]+", " ").Trim().ToUpperInvariant();

    private async Task<List<DstuNewsItem>> GetManualEventsAsync()
    {
        if (_dbContextFactory is null)
            return [];

        await using var db = await _dbContextFactory.CreateDbContextAsync();
        var manualEvents = await db.Events.AsNoTracking()
            .Where(item => item.ExternalId.StartsWith(Event.ManualExternalIdPrefix))
            .ToListAsync();

        return manualEvents.Select(item =>
        {
            var localDate = DateTime.SpecifyKind(item.EventDate, DateTimeKind.Utc).ToLocalTime();
            return new DstuNewsItem(
                item.Title,
                DetectEventType(item.Category, item.Title),
                localDate.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("ru-RU")),
                item.SourceUrl,
                item.ImageUrl,
                item.Location,
                localDate,
                item.Description,
                item.ExternalId,
                true,
                item.VideoUrl)
            {
                IsTop = item.IsTop
            };
        }).ToList();
    }

    private async Task<List<DstuNewsItem>> ApplyEventAdminOverridesAsync(List<DstuNewsItem> events)
    {
        if (_dbContextFactory is null) return events;

        await using var db = await _dbContextFactory.CreateDbContextAsync();
        var overrides = await db.EventAdminOverrides.AsNoTracking().ToListAsync();
        if (overrides.Count == 0) return events;

        var overridesByKey = overrides.ToDictionary(item => item.EventKey, StringComparer.OrdinalIgnoreCase);
        var result = new List<DstuNewsItem>(events.Count);
        foreach (var item in events)
        {
            var eventKey = item.AdminKey ?? item.Url;
            if (!overridesByKey.TryGetValue(eventKey, out var itemOverride))
            {
                result.Add(item);
                continue;
            }

            if (itemOverride.IsDeleted) continue;

            result.Add(item with
            {
                Title = itemOverride.Title,
                Category = DetectEventType(itemOverride.Category, itemOverride.Title),
                DateText = itemOverride.DateText,
                Location = itemOverride.Location,
                Body = itemOverride.Body,
                ParsedDate = itemOverride.ParsedDate,
                IsTop = itemOverride.IsTop,
                AdminKey = eventKey
            });
        }

        return result;
    }

    public async Task<List<DstuNewsItem>> SearchAllAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return new List<DstuNewsItem>();

        var newsTask = GetNewsPageAsync(1);
        var eventsTask = GetLocalEventsAsync();

        await Task.WhenAll(newsTask, eventsTask);

        return newsTask.Result
            .Concat(eventsTask.Result)
            .Where(item =>
                item.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Category.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Location.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                item.Body.Contains(query, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(item => $"{NormalizeDeduplicationText(item.Title)}|{item.ParsedDate?.ToString("yyyyMMddHHmm") ?? item.DateText}|{NormalizeDeduplicationText(item.Location)}")
            .ToList();
    }


    private async Task<string> GetHtmlWithRetryAsync(string url)
    {
        Exception? lastError = null;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
                lastError = ex;
                if (attempt < 3)
                    await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt));
            }
        }
        throw new HttpRequestException($"Не удалось загрузить страницу источника ДГТУ: {url}", lastError);
    }

    private static IElement? FindCardContainer(IElement element, string requiredHrefPart)
    {
        IElement? current = element;
        for (var depth = 0; current is not null && depth < 7; depth++, current = current.ParentElement)
        {
            var text = current.TextContent ?? string.Empty;
            var hasArticleLink = current.QuerySelector($"a[href*='{requiredHrefPart}']") is not null ||
                                 current.Closest($"a[href*='{requiredHrefPart}']") is not null;
            if (hasArticleLink && (current.QuerySelector("img") is not null ||
                                   current.QuerySelector("time, .date, [class*='date']") is not null ||
                                   text.Length > 35))
                return current;
        }
        return element.ParentElement;
    }

    private static string? ExtractImageSource(IElement? imgEl)
    {
        if (imgEl is null) return null;
        var source = new[]
        {
            imgEl.GetAttribute("data-src"), imgEl.GetAttribute("data-original"),
            imgEl.GetAttribute("data-lazy-src"), imgEl.GetAttribute("data-lazy"),
            imgEl.GetAttribute("data-bg"), imgEl.GetAttribute("data-background"),
            imgEl.GetAttribute("src"), imgEl.GetAttribute("data-srcset"),
            imgEl.GetAttribute("srcset")
        }.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value) &&
            !value.StartsWith("data:image", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(source)) return null;
        // srcset contains comma-separated candidates; use the first URL.
        var candidate = source.Split(',')[0].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (candidate.Length == 0) return null;
        source = candidate[0].Trim('\'', '\"');
        return source.StartsWith("data:image", StringComparison.OrdinalIgnoreCase) ? null : source;
    }

    private static string NormalizeTitle(string title) =>
        Regex.Replace(title ?? string.Empty, @"\s+", " ").Trim();

    private static string CanonicalizeUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return value;
        var builder = new UriBuilder(uri) { Fragment = "" };
        // Tracking parameters must not make one article look like multiple stories.
        var query = System.Web.HttpUtility.ParseQueryString(builder.Query);
        foreach (var key in query.AllKeys.Where(k => k is not null &&
                     (k.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) ||
                      k.Equals("from", StringComparison.OrdinalIgnoreCase) ||
                      k.Equals("yclid", StringComparison.OrdinalIgnoreCase) ||
                      k.Equals("_openstat", StringComparison.OrdinalIgnoreCase))).ToList()) query.Remove(key);
        builder.Query = query.ToString() ?? "";
        return builder.Uri.ToString().TrimEnd('/');
    }

    private static string? ExtractRawImageSrc(IElement? card)
    {
        if (card is null)
            return null;

        var imgEl = card.QuerySelector("img");

        var src = ExtractImageSource(imgEl);

        if (!string.IsNullOrWhiteSpace(src))
            return src;

        var styled = card.QuerySelector("[style*='background']") ?? card;
        var style = styled.GetAttribute("style") ?? "";

        var match = Regex.Match(
            style,
            @"url\(['""]?(.*?)['""]?\)",
            RegexOptions.IgnoreCase);

        return match.Success ? match.Groups[1].Value : null;
    }

    private static string ToProxyUrl(string? src, string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(src) ||
            src.Contains("data:image", StringComparison.OrdinalIgnoreCase))
        {
            return "/images/events/dstu-banner.svg";
        }

        string fullUrl;

        if (src.StartsWith("//"))
            fullUrl = $"https:{src}";
        else if (Uri.TryCreate(src, UriKind.Absolute, out var absolute))
            fullUrl = absolute.Scheme == Uri.UriSchemeHttp ? new UriBuilder(absolute) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri.ToString() : absolute.ToString();
        else
            fullUrl = new Uri(new Uri(baseUrl), src).ToString();

        return $"/api/img?url={Uri.EscapeDataString(fullUrl)}";
    }

    private static string ExtractDate(string text)
    {
        var match = Regex.Match(
            text,
            @"\d{1,2}\s+[а-яё]+\s+202\d",
            RegexOptions.IgnoreCase);

        return match.Success
            ? match.Value
            : DateTime.Now.ToString(
                "dd.MM.yyyy",
                CultureInfo.InvariantCulture);
    }

    private static string DetectCategory(string rawText)
    {
        if (rawText.Contains("Наука"))
            return "Наука";

        if (rawText.Contains("Образование"))
            return "Образование";

        if (rawText.Contains("Спорт"))
            return "Спорт";

        if (rawText.Contains("Опорный вуз"))
            return "Опорный вуз";

        return "Жизнь университета";
    }

    private static bool IsApplicantContent(string title, string body)
    {
        var text = $"{title} {body}";
        return text.Contains("абитуриент", StringComparison.OrdinalIgnoreCase)
            || text.Contains("приёмная кампания", StringComparison.OrdinalIgnoreCase)
            || text.Contains("приемная кампания", StringComparison.OrdinalIgnoreCase)
            || text.Contains("поступление", StringComparison.OrdinalIgnoreCase)
            || text.Contains("поступающим", StringComparison.OrdinalIgnoreCase);
    }

    private static string DetectEventType(string sourceType, string content)
    {
        var normalizedSource = (sourceType ?? string.Empty).ToLowerInvariant().Replace('ё', 'е');
        if (normalizedSource.Contains("факультет") || normalizedSource.Contains("институт") ||
            normalizedSource.Contains("кафедр") || normalizedSource.Contains("направлен"))
            normalizedSource = string.Empty;
        var text = $"{normalizedSource} {content}".ToLowerInvariant().Replace('ё', 'е');
        if (text.Contains("хакатон")) return "Хакатон";
        if (text.Contains("олимпиад")) return "Олимпиада";
        if (text.Contains("конференц")) return "Конференция";
        if (text.Contains("встреч")) return "Встреча";
        if (text.Contains("акци") || text.Contains("субботник") || text.Contains("донор")) return "Акция";
        if (text.Contains("спорт") || text.Contains("соревнован") || text.Contains("турнир")) return "Спорт";
        if (text.Contains("культур") || text.Contains("концерт") || text.Contains("выстав") || text.Contains("театр")) return "Культура";
        if (text.Contains("наук") || text.Contains("научн") || text.Contains("исследован")) return "Наука";
        if (text.Contains("фестивал")) return "Фестиваль";
        return string.Empty;
    }
}
