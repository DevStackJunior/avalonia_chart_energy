using System;
using System.Collections.Generic;

namespace Chart_Energy.Models
{
    public sealed class ChartSeriesModel
    {
        public IReadOnlyList<DateTime> Times { get; }
        public IReadOnlyList<double> Values { get; }
        public string? Title { get; }

        public ChartSeriesModel(IReadOnlyList<DateTime> times, IReadOnlyList<double> values, string? title = null)
        {
            Times = times ?? Array.Empty<DateTime>();
            Values = values ?? Array.Empty<double>();
            Title = title;
        }

        public bool IsEmpty => Values.Count == 0 || Times.Count == 0;
    }
}
