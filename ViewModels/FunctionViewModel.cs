using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Chart_Energy.Extensions;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.Defaults;
using SkiaSharp;

namespace Chart_Energy.ViewModels
{
    public sealed class FunctionViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        private void Raise([CallerMemberName] string? p = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
        private void RaiseMany(params string[] names) { foreach (var n in names) Raise(n); }

        private double _start = -10;
        private double _end = 10;
        private double _step = 0.1;

        public double Start { get => _start; set { _start = value; Rebuild(); Raise(); } }
        public double End { get => _end; set { _end = value; Rebuild(); Raise(); } }
        public double Step { get => _step; set { _step = value <= 0 ? 0.1 : value; Rebuild(); Raise(); } }

        private bool _showX2 = true;
        private bool _showSin = true;
        private bool _showXSin = true;

        public bool ShowX2 { get => _showX2; set { _showX2 = value; Rebuild(); Raise(); } }
        public bool ShowSin { get => _showSin; set { _showSin = value; Rebuild(); Raise(); } }
        public bool ShowXSin { get => _showXSin; set { _showXSin = value; Rebuild(); Raise(); } }

        public ObservableCollection<ISeries> Series { get; } = new();
        public Axis[] XAxes { get; }
        public Axis[] YAxes { get; }

        public FunctionViewModel()
        {
            XAxes = new[]
            {
                new Axis
                {
                    Name = "x",
                    MinLimit = Start,
                    MaxLimit = End,
                    SeparatorsPaint = new SolidColorPaint(new SKColor(220,220,220))
                }
            };

            YAxes = new[]
            {
                new Axis
                {
                    Name = "f(x)",
                    SeparatorsPaint = new SolidColorPaint(new SKColor(220,220,220))
                }
            };

            Rebuild();
        }

        private void Rebuild()
        {
            Series.Clear();

            var builtIns = FunctionExtensions.GetBuiltInFunctions();

            void add(string label, Func<double, double> fx, SKColor color)
            {
                var pts = fx.Sample(Start, End, Step)
                            .Select(p => new ObservablePoint(p.X, p.Y))
                            .ToArray();

                Series.Add(new LineSeries<ObservablePoint>
                {
                    Name = label,
                    Values = pts,
                    GeometrySize = 0,
                    Stroke = new SolidColorPaint(color) { StrokeThickness = 2 },
                    Fill = null,
                    XToolTipLabelFormatter = x => $"x={x:0.###}",
                    YToolTipLabelFormatter = y => $"y={y:0.###}"
                });
            }

            if (ShowX2)
                add(builtIns[0].Label, builtIns[0].Fx, new SKColor(66, 133, 244));     // blue
            if (ShowSin)
                add(builtIns[1].Label, builtIns[1].Fx, new SKColor(219, 68, 55));      // red
            if (ShowXSin)
                add(builtIns[2].Label, builtIns[2].Fx, new SKColor(244, 180, 0));      // amber

            if (XAxes is { Length: > 0 })
            {
                XAxes[0].MinLimit = Start;
                XAxes[0].MaxLimit = End;
            }

            RaiseMany(nameof(Series), nameof(XAxes), nameof(YAxes));
        }
    }
}
