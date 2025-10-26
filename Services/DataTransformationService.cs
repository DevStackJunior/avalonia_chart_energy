using System;
using System.Collections.Generic;
using Chart_Energy.Models;

namespace Chart_Energy.Services
{
    public sealed class DataTransformationService
    {
        public enum ImportScale { Day, Month, Year }
        public ChartSeriesModel ToSeries(IReadOnlyList<LoadRecord> records, string? title = null)
        {
            if (records is null || records.Count == 0)
                return new ChartSeriesModel(Array.Empty<DateTime>(), Array.Empty<double>(), title);

            var n = records.Count;
            var times = new DateTime[n];
            var values = new double[n];

            for (int i = 0; i < n; i++)
            {
                times[i] = records[i].Timestamp; 
                values[i] = records[i].Value;
            }

            return new ChartSeriesModel(times, values, title);
        }

        public IEnumerable<LoadRecord> Aggregate(IEnumerable<LoadRecord> records, ImportScale scale)
        {
            if (records is null) yield break;

            var cleaned = records
                .Where(r => r is not null)
                .Select(MapToWorkingShape)            
                .Where(r => r.HasValue)                  
                .Select(r => r!.Value)
                .Where(r => !double.IsNaN(r.Value) && !double.IsInfinity(r.Value))
                .OrderBy(r => r.TimestampUtc);

            Func<WorkingRecord, DateTime> bucketSelector = scale switch
            {
                ImportScale.Day => static r => TruncateToHourUtc(r.TimestampUtc),
                ImportScale.Month => static r => TruncateToDayUtc(r.TimestampUtc),
                ImportScale.Year => static r => TruncateToMonthUtc(r.TimestampUtc),
                _ => throw new NotSupportedException($"Scale {scale} not supported.")
            };

            var groups = cleaned.GroupBy(bucketSelector).OrderBy(g => g.Key);

            foreach (var g in groups)
            {
                var avg = g.Average(x => x.Value);

                yield return new LoadRecord(g.Key, avg);
            }
        }

        #region Helpers

        private readonly record struct WorkingRecord(DateTime TimestampUtc, double Value);

        private static WorkingRecord? MapToWorkingShape(LoadRecord r)
        {
            if (r is null) return null;

            DateTime ts = r.Timestamp;

            if (ts.Kind == DateTimeKind.Unspecified) ts = DateTime.SpecifyKind(ts, DateTimeKind.Utc);
            else if (ts.Kind == DateTimeKind.Local) ts = ts.ToUniversalTime();

            return new WorkingRecord(ts, r.Value);
        }

        private static DateTime TruncateToHourUtc(DateTime tsUtc)
        {
            return new DateTime(tsUtc.Year, tsUtc.Month, tsUtc.Day, tsUtc.Hour, 0, 0, 0, DateTimeKind.Utc);
        }

        private static DateTime TruncateToDayUtc(DateTime tsUtc)
        {
            return new DateTime(tsUtc.Year, tsUtc.Month, tsUtc.Day, 0, 0, 0, 0, DateTimeKind.Utc);
        }

        private static DateTime TruncateToMonthUtc(DateTime tsUtc)
        {
            return new DateTime(tsUtc.Year, tsUtc.Month, 1, 0, 0, 0, 0, DateTimeKind.Utc);
        }

        #endregion
    }
}
