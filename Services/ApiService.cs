using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Xml.Linq;
using Chart_Energy.Models;
using LiveChartsCore.Drawing;

namespace Chart_Energy.Services
{
    /// <summary>
    /// ApiService handles fetching and parsing electricity load data
    /// from the ENTSO-E Transparency API (used for European energy data).
    /// </summary>
    public sealed class ApiService
    {
        // Shared HttpClient instance used to send HTTP requests.
        private readonly HttpClient _httpClient = new();

        // Random generator (not used here but may be used for fake/mock data).
        private readonly Random _rng = new Random();

        /// <summary>
        /// Builds a UTC time window that corresponds to the full "local day"
        /// for the given timezone. 
        /// Example: For Europe/Zurich on DST switch days, this can return
        /// a 23-hour or 25-hour window instead of a fixed 24 hours.
        /// </summary>
        /// <param name="todayLocalDate">The local date (in the target timezone)</param>
        /// <param name="timeZoneId">IANA/Windows timezone ID (e.g., "Europe/Zurich")</param>
        /// <returns>(fromUtc, toUtc) representing the UTC range of that local day</returns>
        public static (DateTime fromUtc, DateTime toUtc) BuildEntsoeWindowForLocalDay(DateTime todayLocalDate, string timeZoneId)
        {
            // Find the timezone info for the specified zone (e.g., CET/CEST in Switzerland)
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);

            // Local start of day at 00:00:00 (unspecified kind, to be converted to UTC)
            var localStart = new DateTime(todayLocalDate.Year, todayLocalDate.Month, todayLocalDate.Day, 0, 0, 0, DateTimeKind.Unspecified);

            // Local end of day = start of next day
            var localEnd = localStart.AddDays(1);

            // Convert both boundaries to UTC based on timezone rules (including DST)
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, tz);
            var toUtc = TimeZoneInfo.ConvertTimeToUtc(localEnd, tz);

            // Return the corresponding UTC window for this local day
            return (fromUtc, toUtc);
        }

        /// <summary>
        /// Floors a UTC timestamp down to the nearest local hour
        /// (for hourly grouping based on the local timezone),
        /// then converts it back to UTC.
        /// </summary>
        private static DateTime FloorToLocalHourAsUtc(DateTime tsUtc, TimeZoneInfo tz)
        {
            // Convert UTC time to local time
            var local = TimeZoneInfo.ConvertTimeFromUtc(tsUtc, tz);

            // Truncate (floor) to the start of the local hour
            var flooredLocal = new DateTime(local.Year, local.Month, local.Day, local.Hour, 0, 0, DateTimeKind.Unspecified);

            // Convert back to UTC (so timestamps are consistent for storage/chart)
            return TimeZoneInfo.ConvertTimeToUtc(flooredLocal, tz);
        }

        // Security token for ENTSO-E Transparency API
        public const string _securityToken = "ae0e0365-eb95-4cda-b290-ad04d43faf11";

        /// <summary>
        /// Fetches hourly load data for a given UTC date.
        /// Internally, it determines the corresponding local-day window
        /// (e.g., 22:00Z - 23:00Z next day for Europe/Zurich on DST),
        /// queries the ENTSO-E API, and aggregates the results to hourly averages.
        /// </summary>
        /// <param name="dateUtc">Target date (UTC) to fetch data for</param>
        /// <returns>List of LoadRecord entries (hourly values for that local day)</returns>
        public async Task<IReadOnlyList<LoadRecord>> GetDailyLoadAsync(DateTime dateUtc)
        {
            // Target timezone: Switzerland (used for bidding zone 10YCH-SWISSGRIDZ)
            var tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

            // Convert UTC date to local date (drop time portion)
            var localDay = TimeZoneInfo.ConvertTimeFromUtc(dateUtc, tz).Date;

            // Build the UTC time window corresponding to this local day
            var (fromUtc, toUtc) = BuildEntsoeWindowForLocalDay(localDay, "Europe/Zurich");

            // Format start/end timestamps for ENTSO-E API (yyyyMMddHHmm)
            string start = fromUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
            string end = toUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);

            // Build full ENTSO-E API request URL
            // processType=A16 → Realized load; A01 → Day-ahead forecast
            var url = "https://web-api.tp.entsoe.eu/api"
                    + $"?securityToken={_securityToken}&documentType=A65&processType=A16"
                    + "&outBiddingZone_Domain=10YCH-SWISSGRIDZ"
                    + $"&periodStart={start}&periodEnd={end}";

            // Create HTTP request
            using var req = new HttpRequestMessage(HttpMethod.Get, url);

            // Send request and get response
            using var res = await _httpClient.SendAsync(req);
            res.EnsureSuccessStatusCode(); // Throw if not 2xx

            // Read response XML content
            var xml = await res.Content.ReadAsStringAsync();

            // Parse XML into an XDocument for structured access
            var xdoc = XDocument.Parse(xml);
            XNamespace ns = "urn:iec62325.351:tc57wg16:451-6:generationloaddocument:3:0";

            // List for raw timestamp/value pairs (UTC, double)
            var raw = new List<(DateTime tsUtc, double val)>();

            // Each <Period> represents a set of points (1h or 15m intervals)
            foreach (var period in xdoc.Descendants(ns + "Period"))
            {
                var interval = period.Element(ns + "timeInterval");
                var startStr = interval?.Element(ns + "start")?.Value;
                var resStr = period.Element(ns + "resolution")?.Value;

                // Skip if missing start or resolution
                if (string.IsNullOrWhiteSpace(startStr) || string.IsNullOrWhiteSpace(resStr)) continue;

                // Parse period start as UTC DateTime
                if (!DateTime.TryParse(startStr, null, DateTimeStyles.AdjustToUniversal, out var periodStartUtc)) continue;

                // Parse ISO duration string (PT60M, PT15M, etc.)
                if (!TryParseIsoDuration(resStr, out var step)) continue;

                // Loop through all <Point> elements and extract timestamp/value
                foreach (var p in period.Elements(ns + "Point"))
                {
                    if (!int.TryParse(p.Element(ns + "position")?.Value, out int pos)) continue;
                    if (!double.TryParse(p.Element(ns + "quantity")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double val)) continue;

                    // Calculate timestamp = periodStart + (position - 1) * step
                    var ts = periodStartUtc.AddTicks(step.Ticks * (pos - 1));
                    raw.Add((ts, val));
                }
            }

            // Filter points: only those within the current "local-day" UTC window
            var inWindow = raw
                .Where(r => r.tsUtc >= fromUtc && r.tsUtc < toUtc)
                .OrderBy(r => r.tsUtc)
                .ToList();

            // Optionally, cut off future points (only include up to current UTC time)
            var nowUtc = DateTime.UtcNow;
            var cutOffFuture = true;
            if (cutOffFuture)
                inWindow = inWindow.Where(r => r.tsUtc <= nowUtc).ToList();

            // Group points into hourly buckets based on local timezone hour boundaries
            var hourly = inWindow
                .GroupBy(r => FloorToLocalHourAsUtc(r.tsUtc, tz)) // Group by local hour (converted to UTC)
                .Select(g => new LoadRecord(g.Key, g.Average(x => x.val))) // Take hourly average
                .OrderBy(r => r.Timestamp)
                .ToList();

            // Return ordered list of hourly load records
            return hourly;
        }

        /// <summary>
        /// Parses ISO-8601 duration strings like "PT15M", "PT30M", "PT1H" into a TimeSpan.
        /// Supports the common ENTSO-E resolutions (15m, 30m, 60m).
        /// </summary>
        private static bool TryParseIsoDuration(string iso, out TimeSpan span)
        {
            span = default;

            // One hour (PT1H or PT60M)
            if (iso.Equals("PT1H", StringComparison.OrdinalIgnoreCase) || iso.Equals("PT60M", StringComparison.OrdinalIgnoreCase))
            {
                span = TimeSpan.FromHours(1);
                return true;
            }

            // Half hour (PT30M)
            if (iso.Equals("PT30M", StringComparison.OrdinalIgnoreCase))
            {
                span = TimeSpan.FromMinutes(30);
                return true;
            }

            // Quarter hour (PT15M)
            if (iso.Equals("PT15M", StringComparison.OrdinalIgnoreCase))
            {
                span = TimeSpan.FromMinutes(15);
                return true;
            }

            // Fallback: PT{n}M format
            if (iso.StartsWith("PT", StringComparison.OrdinalIgnoreCase) && iso.EndsWith("M", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(iso.Substring(2, iso.Length - 3), out var m))
            {
                span = TimeSpan.FromMinutes(m);
                return true;
            }

            // Unsupported format
            return false;
        }
    }
}
