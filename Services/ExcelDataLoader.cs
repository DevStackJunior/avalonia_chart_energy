using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Chart_Energy.Models;
using ClosedXML.Excel;

namespace Chart_Energy.Services
{
    public sealed class ExcelDataLoader
    {
        public Task<ImportResult> LoadAsync(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return Task.FromResult(ImportResult.FromError("XLSX", "File path is empty."));

            if (!File.Exists(filePath))
                return Task.FromResult(ImportResult.FromError("XLSX", $"File not found: {filePath}"));

            try
            {
                using var wb = new XLWorkbook(filePath);
                var ws = wb.Worksheet(1); 
                var sourceName = $"{Path.GetFileName(filePath)}::{ws.Name}";

                var headerRow = ws.Row(1);
                if (headerRow.IsEmpty())
                    return Task.FromResult(ImportResult.FromError(sourceName, "Worksheet header row is empty."));

                var headerMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var lastCell = headerRow.LastCellUsed();
                if (lastCell == null)
                    return Task.FromResult(ImportResult.FromError(sourceName, "Worksheet header row not found."));

                for (int c = 1; c <= lastCell.Address.ColumnNumber; c++)
                {
                    var text = headerRow.Cell(c).GetString().Trim();
                    if (!string.IsNullOrEmpty(text))
                        headerMap[text] = c;
                }

                var tsCol = Find(headerMap, "Timestamp", "Time", "Date", "DateTime", "Datetime");
                var valCol = Find(headerMap, "Value", "Load", "Amount");

                if (tsCol is null || valCol is null)
                    return Task.FromResult(ImportResult.FromError(sourceName,
                        "Required columns not found. Expecting 'Timestamp' and 'Value' (case-insensitive)."));

                var records = new List<LoadRecord>(capacity: 4096);

                var firstDataRow = 2;
                var lastRowUsed = ws.LastRowUsed()?.RowNumber() ?? ws.RowCount();

                for (int r = firstDataRow; r <= lastRowUsed; r++)
                {
                    var tsCell = ws.Cell(r, tsCol.Value);
                    var valCell = ws.Cell(r, valCol.Value);

                    if (!TryGetDateTimeUtc(tsCell, out var ts))
                        continue;

                    if (!TryGetDouble(valCell, out var value))
                        continue;

                    records.Add(new LoadRecord(ts, value));
                }

                if (records.Count == 0)
                    return Task.FromResult(ImportResult.FromError(sourceName, "No valid data rows were found."));

                records.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));

                return Task.FromResult(new ImportResult(records, sourceName));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return Task.FromResult(ImportResult.FromError(Path.GetFileName(filePath), $"XLSX import failed: {ex.Message}"));
            }
        }

        private static int? Find(Dictionary<string, int> headerMap, params string[] candidates)
        {
            foreach (var c in candidates)
            {
                if (headerMap.TryGetValue(c, out var col))
                    return col;
            }
            return null;
        }

        private static bool TryGetDateTimeUtc(IXLCell cell, out DateTime utc)
        {
            utc = default;

            if (cell.DataType == XLDataType.DateTime)
            {
                var dt = cell.GetDateTime();
                utc = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                return true;
            }

            var text = cell.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(text)) return false;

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

            if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
            {
                utc = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
                return true;
            }

            if (DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out parsed))
            {
                utc = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
                return true;
            }

            return false;
        }

        private static bool TryGetDouble(IXLCell cell, out double value)
        {
            if (cell.DataType == XLDataType.Number)
            {
                value = cell.GetDouble();
                return true;
            }

            var text = cell.GetString()?.Trim();
            return double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands,
                                   CultureInfo.InvariantCulture, out value);
        }
    }
}
