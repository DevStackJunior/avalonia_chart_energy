using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Chart_Energy.Models;
using Chart_Energy.Services;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using static Chart_Energy.Services.DataTransformationService;

namespace Chart_Energy.ViewModels
{
    public sealed class ChartViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        private void Raise([CallerMemberName] string? p = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));

        private void RaiseMany(params string[] names) { foreach (var n in names) Raise(n); }

        private string FormatAxisLabel(DateTime ts) => _scale switch
        {
            ImportScale.Year => ts.ToString("MMM", CultureInfo.InvariantCulture),      // Jan, Feb, ...
            ImportScale.Month => ts.ToString("dd MMM", CultureInfo.InvariantCulture),
            ImportScale.Day => ts.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            _ => ts.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        };

        private string FormatTooltip(DateTime ts) => _scale switch
        {
            ImportScale.Year => ts.ToString("yyyy MMM", CultureInfo.InvariantCulture),     // 2025 Oct
            ImportScale.Month => ts.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),   // 2025-10-05
            ImportScale.Day => ts.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            _ => ts.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        };

        private readonly DataTransformationService _transform = new();

        private List<LoadRecord> _raw = new();      
        private List<LoadRecord> _working = new();  
        private List<DateTime> _times = new();
        private List<double> _values = new();

        private ImportScale _scale = ImportScale.Day;
        public ImportScale Scale
        {
            get => _scale;
            set
            {
                if (value == _scale) return;
                _scale = value;
                ApplyScaleAndRebuild();
                Raise(nameof(Scale));
            }
        }
        public Array ScaleOptions { get; } = Enum.GetValues(typeof(ImportScale));

        private string? _sourceName;
        public string? SourceName
        {
            get => _sourceName;
            private set { _sourceName = value; Raise(); }
        }

        public IEnumerable<ISeries> ChartSeries { get; private set; } = Array.Empty<ISeries>();
        public IEnumerable<Axis> XAxes { get; private set; } = Array.Empty<Axis>();
        public IEnumerable<Axis> YAxes { get; private set; } = Array.Empty<Axis>();

        public ChartViewModel() { }

        public void LoadFromRecords(IReadOnlyList<LoadRecord> raw, string? sourceName)
        {
            _raw = new List<LoadRecord>(raw);
            SourceName = sourceName;

            ApplyScaleAndRebuild();
            RaiseMany(nameof(SourceName), nameof(Scale));
        }

        private void ApplyScaleAndRebuild()
        {
            _working = new List<LoadRecord>(_transform.Aggregate(_raw, _scale));

            _times = new List<DateTime>(_working.Count);
            _values = new List<double>(_working.Count);
            foreach (var r in _working) { _times.Add(r.Timestamp); _values.Add(r.Value); }

            int labelsRotation = _scale == ImportScale.Day ? 15 : 0;

            XAxes = new[]
            {
                new Axis
                {
                    Name = "Time",
                    Labeler = v =>
                    {
                        int i = (int)Math.Round(v);
                        if (i < 0 || i >= _times.Count) return string.Empty;
                        return FormatAxisLabel(_times[i]);
                    },
                    LabelsRotation = labelsRotation
                }
            };

            YAxes = new[]
            {
                new Axis
                {
                    Name = "Value",
                    Labeler = v => v.ToString("0.##")
                }
            };

            var valuesObs = new ObservableCollection<double>(_values);
            var line = new LineSeries<double>
            {
                Name = $"{SourceName ?? "Series"} ({_scale})",
                Values = valuesObs,
                GeometrySize = 4,
                LineSmoothness = 0
            };
            ChartSeries = new[] { line };

            var maxIndex = _values.Count > 0 ? _values.Count - 1 : 0;
            foreach (var ax in XAxes)
            {
                ax.UnitWidth = 1;
                ax.MinLimit = -0.5;
                ax.MaxLimit = maxIndex + 0.5;
            }

            RaiseMany(nameof(ChartSeries), nameof(XAxes), nameof(YAxes));
        }
    }
}
