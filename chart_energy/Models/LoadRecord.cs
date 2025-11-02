using System;

namespace Chart_Energy.Models
{
    public sealed class LoadRecord
    {
        public DateTime Timestamp { get; init; }
        public double Value { get; init; }

        public LoadRecord(DateTime timestamp, double value)
        {
            Timestamp = DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
            Value = value;
        }
    }
}
