using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia.Threading;
using Chart_Energy.Models;
using Chart_Energy.Services;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace Chart_Energy.ViewModels
{
    public sealed class LiveViewModel : INotifyPropertyChanged, IDisposable
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        private void Raise([CallerMemberName] string? p = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));

        private readonly ApiService _api;
        private readonly DispatcherTimer _pollTimer;

        private readonly ObservableCollection<ObservablePoint> _points = new();
        private IReadOnlyList<LoadRecord> _todayData = Array.Empty<LoadRecord>();

        private DateTime _currentDateUtc;
        private int? _lastFetchedHourUtc;

        public ObservableCollection<ISeries> Series { get; } = new();
        public Axis[] XAxes { get; }
        public Axis[] YAxes { get; }

        public LiveViewModel()
        {
            _api = new ApiService();
            _currentDateUtc = DateTime.UtcNow.Date; // today (UTC)

            // X axis: OADate(double) -> HH:mm
            XAxes = new[]
            {
                new Axis
                {
                    Name = "Time (UTC)",
                    Labeler = v => DateTime.FromOADate(v).ToString("HH:mm", CultureInfo.InvariantCulture),
                    SeparatorsPaint = new SolidColorPaint(new SKColor(220, 220, 220))
                }
            };

            YAxes = new[]
            {
                new Axis
                {
                    Name = "Load (MW)",
                    SeparatorsPaint = new SolidColorPaint(new SKColor(220, 220, 220))
                }
            };

            var line = new LineSeries<ObservablePoint>
            {
                Name = "Today's Load",
                Values = _points,
                GeometrySize = 6,
                Stroke = new SolidColorPaint(new SKColor(66, 133, 244)) { StrokeThickness = 2 },
                Fill = null,
                DataLabelsFormatter = cp =>
                {
                    var m = (ObservablePoint)cp.Model!;
                    return $"{DateTime.FromOADate(m.X ?? 0):HH:mm} — {m.Y:0.##} MW";
                },
            };
            Series.Add(line);

            SetXAxisDayWindow(_currentDateUtc);

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _pollTimer.Tick += async (_, __) => await PollAsync();
            _pollTimer.Start();

            _ = RefreshTodayAsync(); 
        }

        private async Task PollAsync()
        {
            var now = DateTime.UtcNow;
            var today = now.Date;

            if (today != _currentDateUtc)
            {
                _currentDateUtc = today;
                _lastFetchedHourUtc = null;
                SetXAxisDayWindow(_currentDateUtc);
                await RefreshTodayAsync();
                return;
            }

            if (_lastFetchedHourUtc == null || now.Hour != _lastFetchedHourUtc.Value)
            {
                await RefreshTodayAsync();
            }
        }

        private async Task RefreshTodayAsync()
        {
            try
            {
                var now = DateTime.UtcNow;
                _todayData = await _api.GetDailyLoadAsync(_currentDateUtc);

                var start = _currentDateUtc;
                var end = _currentDateUtc.AddDays(1);

                var todaysPoints = _todayData
                    .Where(r => r.Timestamp >= start && r.Timestamp < end)
                    .OrderBy(r => r.Timestamp)
                    .Take(24)
                    .Select(r => new ObservablePoint(r.Timestamp.ToOADate(), r.Value))
                    .ToList();

                _points.Clear();
                foreach (var p in todaysPoints) _points.Add(p);

                if (todaysPoints.Count > 0)
                {

                    double minY = todaysPoints.Min(p => p.Y ?? 0);
                    double maxY = todaysPoints.Max(p => p.Y ?? 0);

                    if (Math.Abs(maxY - minY) < 1e-9)
                        maxY = minY + 1; 

                    YAxes[0].MinLimit = minY;
                    YAxes[0].MaxLimit = maxY;
                }
                else
                {
                    YAxes[0].MinLimit = null;
                    YAxes[0].MaxLimit = null;
                }

                _lastFetchedHourUtc = now.Hour;

                Raise(nameof(Series));
                Raise(nameof(XAxes));
                Raise(nameof(YAxes));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[LiveViewModel] API refresh failed: {ex.Message}");
            }
        }

        private void SetXAxisDayWindow(DateTime dayUtc)
        {
            XAxes[0].MinLimit = dayUtc.ToOADate();
            XAxes[0].MaxLimit = dayUtc.AddDays(1).ToOADate();
            Raise(nameof(XAxes));
        }

        public void Dispose()
        {
            _pollTimer.Stop();
            _pollTimer.Tick -= async (_, __) => await PollAsync();
        }
    }
}
