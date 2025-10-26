using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Chart_Energy.Models;
using CsvHelper;
using CsvHelper.Configuration;

namespace Chart_Energy.Services
{

    public sealed class CsvDataLoader
    {

        public async Task<ImportResult> LoadAsync(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return ImportResult.FromError("CSV", "File path is empty.");

            if (!File.Exists(filePath))
                return ImportResult.FromError("CSV", $"File not found: {filePath}");

            try
            {
                var config = new CsvConfiguration(CultureInfo.InvariantCulture)
                {
                    HasHeaderRecord = true,
                    DetectDelimiter = true,          // allow comma/semicolon/Tab
                    TrimOptions = TrimOptions.Trim,
                    BadDataFound = null,
                    MissingFieldFound = null,
                    PrepareHeaderForMatch = args => args.Header?.Trim() ?? string.Empty
                };

                using var stream = File.OpenRead(filePath);
                using var reader = new StreamReader(stream);
                using var csv = new CsvReader(reader, config);

                if (!await csv.ReadAsync() || !csv.ReadHeader())
                    return ImportResult.FromError(Path.GetFileName(filePath), "CSV header row is missing.");

                var header = csv.HeaderRecord ?? Array.Empty<string>();

                var tsCol = Find(header, "Timestamp", "Time", "Date", "DateTime", "Datetime");
                var valCol = Find(header, "Value", "Load", "Amount");

                if (tsCol is null || valCol is null)
                    return ImportResult.FromError(Path.GetFileName(filePath),
                        "Required columns not found. Expecting 'Timestamp' and 'Value' (case-insensitive).");

                var records = new List<LoadRecord>(capacity: 4096);

                while (await csv.ReadAsync())
                {
                    var tsRaw = csv.GetField(tsCol);
                    var valRaw = csv.GetField(valCol);

                    if (!TryParseDateTimeUtc(tsRaw, out var ts))
                        continue; 

                    if (!TryParseDouble(valRaw, out var value))
                        continue;

                    records.Add(new LoadRecord(ts, value));
                }

                if (records.Count == 0)
                    return ImportResult.FromError(Path.GetFileName(filePath), "No valid data rows were found.");

                records.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));

                return new ImportResult(records, Path.GetFileName(filePath));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return ImportResult.FromError(Path.GetFileName(filePath), $"CSV import failed: {ex.Message}");
            }
        }

        private static string? Find(string[] header, params string[] candidates)
        {
            foreach (var h in header)
            {
                foreach (var c in candidates)
                {
                    if (string.Equals(h, c, StringComparison.OrdinalIgnoreCase))
                        return h;
                }
            }
            return null;
        }

        private static bool TryParseDateTimeUtc(string? input, out DateTime utc)
        {
            utc = default;
            if (string.IsNullOrWhiteSpace(input)) return false;

            // Try parse with a few common patterns; fallback to DateTime.Parse
            string[] formats =
            {
                "yyyy-MM-dd HH:mm:ss",
                "yyyy-MM-ddTHH:mm:ss",
                "yyyy-MM-ddTHH:mm:ssZ",
                "yyyy/MM/dd HH:mm",
                "MM/dd/yyyy HH:mm",
                "dd/MM/yyyy HH:mm",
                "yyyy-MM-dd",
                "MM/dd/yyyy",
                "dd/MM/yyyy"
            };

            if (DateTime.TryParseExact(input.Trim(), formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dt))
            {
                utc = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                return true;
            }

            if (DateTime.TryParse(input.Trim(), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dt))
            {
                utc = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                return true;
            }

            return false;
        }

        private static bool TryParseDouble(string? input, out double value)
        {
            return double.TryParse(input?.Trim(), NumberStyles.Float | NumberStyles.AllowThousands,
                   CultureInfo.InvariantCulture, out value);
        }
    }
}
