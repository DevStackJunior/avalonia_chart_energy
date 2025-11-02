using System;
using System.Collections.Generic;

namespace Chart_Energy.Models
{
    /// <summary>
    /// Normalized output of an import operation (CSV/XLSX).
    /// </summary>
    public sealed class ImportResult
    {
        public IReadOnlyList<LoadRecord> Records { get; init; }
        public string SourceName { get; init; }
        public List<string> Errors { get; init; } = new();
        public bool Success => Errors.Count == 0 && Records.Count > 0;

        public ImportResult(IReadOnlyList<LoadRecord> records, string sourceName, string? error = null)
        {
            Records = records ?? Array.Empty<LoadRecord>();
            SourceName = sourceName ?? string.Empty;
            if (error is not null)
                Errors = new List<string> { error };
        }

        public static ImportResult FromError(string sourceName, string error)
            => new(Array.Empty<LoadRecord>(), sourceName, error);
    }
}
