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
    /// <summary>
    /// ViewModel responsable de l’affichage en temps réel de la consommation énergétique.
    /// Ce composant interroge régulièrement l’API, met à jour les données du graphique,
    /// et gère le rafraîchissement automatique toutes les minutes.
    /// </summary>
    public sealed class LiveViewModel : INotifyPropertyChanged, IDisposable
    {
        // --------------------------------------------------------------------
        // SECTION 1 : Gestion de la notification de propriétés
        // --------------------------------------------------------------------

        /// <summary>
        /// Événement déclenché lorsqu'une propriété change.
        /// Nécessaire pour le mécanisme de data binding.
        /// </summary>
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Déclenche un événement de changement pour une propriété donnée.
        /// Utilisé par les propriétés dépendantes de l’interface.
        /// </summary>
        private void Raise([CallerMemberName] string? p = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
        }

        // --------------------------------------------------------------------
        // SECTION 2 : Dépendances et variables internes
        // --------------------------------------------------------------------

        /// <summary>
        /// Service permettant de récupérer les données de consommation auprès de l’API.
        /// </summary>
        private readonly ApiService _api;

        /// <summary>
        /// Timer (Avalonia DispatcherTimer) déclenchant un rafraîchissement automatique des données.
        /// </summary>
        private readonly DispatcherTimer _pollTimer;

        /// <summary>
        /// Collection observable contenant les points actuellement affichés sur le graphique.
        /// </summary>
        private readonly ObservableCollection<ObservablePoint> _points = new();

        /// <summary>
        /// Liste brute des enregistrements de charge du jour.
        /// Contient les données reçues depuis l’API.
        /// </summary>
        private IReadOnlyList<LoadRecord> _todayData = Array.Empty<LoadRecord>();

        /// <summary>
        /// Date du jour en cours (en UTC). Permet de détecter le changement de journée.
        /// </summary>
        private DateTime _currentDateUtc;

        /// <summary>
        /// Heure UTC correspondant à la dernière récupération de données.
        /// Utilisée pour éviter des appels inutiles à l’API.
        /// </summary>
        private int? _lastFetchedHourUtc;

        // --------------------------------------------------------------------
        // SECTION 3 : Propriétés publiques liées au graphique
        // --------------------------------------------------------------------

        /// <summary>
        /// Liste des séries actuellement affichées dans le graphique.
        /// Contient une ou plusieurs courbes de données.
        /// </summary>
        public ObservableCollection<ISeries> Series { get; } = new();

        /// <summary>
        /// Axe horizontal du graphique (temps, exprimé en heures UTC).
        /// </summary>
        public Axis[] XAxes { get; }

        /// <summary>
        /// Axe vertical du graphique (valeurs de consommation en MWh).
        /// </summary>
        public Axis[] YAxes { get; }

        // --------------------------------------------------------------------
        // SECTION 4 : Constructeur principal
        // --------------------------------------------------------------------

        /// <summary>
        /// Initialise le ViewModel, configure les axes et la série du graphique,
        /// et démarre le rafraîchissement automatique des données.
        /// </summary>
        public LiveViewModel()
        {
            // Création du service API
            _api = new ApiService();

            // Initialisation de la date courante (début de journée UTC)
            _currentDateUtc = DateTime.UtcNow.Date;

            // ----------------------------------------------------------------
            // Configuration de l’axe des X (temps)
            // ----------------------------------------------------------------
            XAxes = new[]
            {
                new Axis
                {
                    Name = "Temps (UTC)",
                    // Convertit la valeur numérique (OADate) en heure lisible "HH:mm"
                    Labeler = v => DateTime.FromOADate(v).ToString("HH:mm", CultureInfo.InvariantCulture),
                    SeparatorsPaint = new SolidColorPaint(new SKColor(220, 220, 220))
                }
            };

            // ----------------------------------------------------------------
            // Configuration de l’axe des Y (consommation)
            // ----------------------------------------------------------------
            YAxes = new[]
            {
                new Axis
                {
                    Name = "Consommation (MWh)",
                    SeparatorsPaint = new SolidColorPaint(new SKColor(220, 220, 220))
                }
            };

            // ----------------------------------------------------------------
            // Création de la série principale (courbe de consommation)
            // ----------------------------------------------------------------
            var line = new LineSeries<ObservablePoint>
            {
                Name = "Consommation Actuelle Totale (CH)",
                Values = _points,
                GeometrySize = 6, // Taille des marqueurs
                Stroke = new SolidColorPaint(new SKColor(66, 133, 244))
                {
                    StrokeThickness = 2
                },
                Fill = null,
                // Définition du format des étiquettes affichées au survol
                DataLabelsFormatter = cp =>
                {
                    var point = (ObservablePoint)cp.Model!;
                    return $"{DateTime.FromOADate(point.X ?? 0):HH:mm} — {point.Y:0.##} MW";
                },
            };

            // Ajoute la série à la collection affichée
            Series.Add(line);

            // Initialise la fenêtre de temps de l’axe X (affichage du jour en cours)
            SetXAxisDayWindow(_currentDateUtc);

            // ----------------------------------------------------------------
            // Configuration du timer pour actualiser les données chaque minute
            // ----------------------------------------------------------------
            _pollTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(1)
            };

            _pollTimer.Tick += async (_, __) => await PollAsync();
            _pollTimer.Start();

            // Charge immédiatement les données du jour au démarrage
            _ = RefreshTodayAsync();
        }

        // --------------------------------------------------------------------
        // SECTION 5 : Gestion du rafraîchissement périodique
        // --------------------------------------------------------------------

        /// <summary>
        /// Méthode appelée à chaque déclenchement du timer.
        /// Vérifie si une mise à jour du graphique est nécessaire.
        /// </summary>
        private async Task PollAsync()
        {
            var now = DateTime.UtcNow;
            var today = now.Date;

            // Si la journée a changé → on réinitialise complètement
            if (today != _currentDateUtc)
            {
                _currentDateUtc = today;
                _lastFetchedHourUtc = null;
                SetXAxisDayWindow(_currentDateUtc);
                await RefreshTodayAsync();
                return;
            }

            // Si l’heure courante a changé depuis la dernière récupération → mise à jour
            if (_lastFetchedHourUtc == null || now.Hour != _lastFetchedHourUtc.Value)
            {
                await RefreshTodayAsync();
            }
        }

        // --------------------------------------------------------------------
        // SECTION 6 : Récupération et affichage des données du jour
        // --------------------------------------------------------------------

        /// <summary>
        /// Interroge l’API pour récupérer la consommation du jour,
        /// puis met à jour la série de points et adapte les axes du graphique.
        /// </summary>
        private async Task RefreshTodayAsync()
        {
            try
            {
                var now = DateTime.UtcNow;

                // 1️ Appel à l’API pour récupérer les données journalières
                _todayData = await _api.GetDailyLoadAsync(_currentDateUtc);

                // 2️ Définition de la plage temporelle de la journée courante
                var start = _currentDateUtc;
                var end = _currentDateUtc.AddDays(1);

                // 3️ Sélection et conversion des données dans un format graphique
                var todaysPoints = _todayData
                    .Where(r => r.Timestamp >= start && r.Timestamp < end)
                    .OrderBy(r => r.Timestamp)
                    .Take(24) // limite à 24 points (1 par heure)
                    .Select(r => new ObservablePoint(r.Timestamp.ToOADate(), r.Value))
                    .ToList();

                // 4️ Actualisation des points affichés sur le graphique
                _points.Clear();
                foreach (var point in todaysPoints)
                {
                    _points.Add(point);
                }

                // 5️ Mise à jour de l’échelle verticale (axe Y)
                if (todaysPoints.Count > 0)
                {
                    double minY = todaysPoints.Min(p => p.Y ?? 0);
                    double maxY = todaysPoints.Max(p => p.Y ?? 0);

                    // Empêche une échelle nulle si toutes les valeurs sont identiques
                    if (Math.Abs(maxY - minY) < 1e-9)
                        maxY = minY + 1;

                    YAxes[0].MinLimit = minY;
                    YAxes[0].MaxLimit = maxY;
                }
                else
                {
                    // Si aucune donnée → réinitialise les limites
                    YAxes[0].MinLimit = null;
                    YAxes[0].MaxLimit = null;
                }

                // 6️ Mémorisation de l’heure de mise à jour
                _lastFetchedHourUtc = now.Hour;

                // 7️ Notification au système de data binding
                Raise(nameof(Series));
                Raise(nameof(XAxes));
                Raise(nameof(YAxes));
            }
            catch (Exception ex)
            {
                // En cas d’échec de communication avec l’API, on logge l’erreur
                Console.WriteLine($"[LiveViewModel] API refresh failed: {ex.Message}");
            }
        }

        // --------------------------------------------------------------------
        // SECTION 7 : Configuration de la fenêtre d’affichage (axe X)
        // --------------------------------------------------------------------

        /// <summary>
        /// Définit la plage visible de l’axe X afin d’afficher une journée complète.
        /// Les valeurs sont converties au format OADate pour LiveCharts.
        /// </summary>
        private void SetXAxisDayWindow(DateTime dayUtc)
        {
            XAxes[0].MinLimit = dayUtc.ToOADate();
            XAxes[0].MaxLimit = dayUtc.AddDays(1).ToOADate();
            Raise(nameof(XAxes));
        }

        // --------------------------------------------------------------------
        // SECTION 8 : Libération des ressources
        // --------------------------------------------------------------------

        /// <summary>
        /// Arrête le timer et libère les ressources associées au ViewModel.
        /// Doit être appelé lors de la fermeture de la vue.
        /// </summary>
        public void Dispose()
        {
            _pollTimer.Stop();
            _pollTimer.Tick -= async (_, __) => await PollAsync();
        }
    }
}
