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
    /// <summary>
    /// ViewModel responsable de la gestion et de l’affichage du graphique principal.
    /// Il transforme les données importées selon une échelle temporelle
    /// (jour, mois ou année) et les affiche via LiveCharts.
    /// </summary>
    public sealed class ChartViewModel : INotifyPropertyChanged
    {
        // --------------------------------------------------------------------
        // Événement de notification pour le data binding (liaison de données)
        // --------------------------------------------------------------------
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Déclenche une notification lorsqu’une propriété est modifiée.
        /// </summary>
        private void Raise([CallerMemberName] string? p = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));

        /// <summary>
        /// Déclenche plusieurs notifications pour différentes propriétés.
        /// </summary>
        private void RaiseMany(params string[] names)
        {
            foreach (var n in names)
                Raise(n);
        }

        // --------------------------------------------------------------------
        // Méthodes de formatage des étiquettes et infobulles selon l’échelle
        // --------------------------------------------------------------------

        /// <summary>
        /// Définit le format d’affichage des étiquettes sur l’axe X en fonction de l’échelle.
        /// </summary>
        private string FormatAxisLabel(DateTime ts) => _scale switch
        {
            ImportScale.Year => ts.ToString("MMM", CultureInfo.InvariantCulture),
            ImportScale.Month => ts.ToString("dd MMM", CultureInfo.InvariantCulture),
            ImportScale.Day => ts.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            _ => ts.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        };

        /// <summary>
        /// Définit le format d’affichage des infobulles selon l’échelle choisie.
        /// </summary>
        private string FormatTooltip(DateTime ts) => _scale switch
        {
            ImportScale.Year => ts.ToString("yyyy MMM", CultureInfo.InvariantCulture),
            ImportScale.Month => ts.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ImportScale.Day => ts.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            _ => ts.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        };

        // --------------------------------------------------------------------
        // Champs internes : stockage des données et configuration
        // --------------------------------------------------------------------

        private readonly DataTransformationService _transform = new();

        private List<LoadRecord> _raw = new();        // Données originales importées
        private List<LoadRecord> _working = new();    // Données agrégées selon l’échelle
        private List<DateTime> _times = new();        // Liste des timestamps (axe X)
        private List<double> _values = new();         // Liste des valeurs numériques (axe Y)

        private ImportScale _scale = ImportScale.Day; // Échelle temporelle actuelle (Jour par défaut)

        /// <summary>
        /// Niveau d’agrégation sélectionné : Jour, Mois ou Année.
        /// </summary>
        public ImportScale Scale
        {
            get => _scale;
            set
            {
                // Vérifie si la valeur change avant de déclencher une reconstruction du graphique.
                if (value == _scale)
                    return;

                _scale = value;

                // Reconstruit complètement le graphique avec la nouvelle échelle.
                ApplyScaleAndRebuild();

                // Notifie la vue du changement.
                Raise(nameof(Scale));
            }
        }

        /// <summary>
        /// Liste des échelles disponibles (liée à un ComboBox dans la vue).
        /// </summary>
        public Array ScaleOptions { get; } = Enum.GetValues(typeof(ImportScale));

        private string? _sourceName;

        /// <summary>
        /// Nom du fichier ou de la source de données actuellement chargée.
        /// </summary>
        public string? SourceName
        {
            get => _sourceName;
            private set
            {
                _sourceName = value;
                Raise();
            }
        }

        // Objets LiveCharts utilisés pour la représentation graphique.
        public IEnumerable<ISeries> ChartSeries { get; private set; } = Array.Empty<ISeries>();
        public IEnumerable<Axis> XAxes { get; private set; } = Array.Empty<Axis>();
        public IEnumerable<Axis> YAxes { get; private set; } = Array.Empty<Axis>();

        // --------------------------------------------------------------------
        // Constructeur
        // --------------------------------------------------------------------
        /// <summary>
        /// Initialise une nouvelle instance du ViewModel sans données au départ.
        /// </summary>
        public ChartViewModel() { }

        // --------------------------------------------------------------------
        // Chargement des données et initialisation du graphique
        // --------------------------------------------------------------------

        /// <summary>
        /// Charge les enregistrements donnés et prépare le graphique correspondant.
        /// </summary>
        /// <param name="raw">Liste d’objets LoadRecord contenant les données source.</param>
        /// <param name="sourceName">Nom du fichier ou du flux d’origine.</param>
        public void LoadFromRecords(IReadOnlyList<LoadRecord> raw, string? sourceName)
        {
            // Stocke les données brutes dans une nouvelle liste.
            _raw = new List<LoadRecord>(raw);

            // Mémorise le nom de la source.
            SourceName = sourceName;

            // Construit le graphique initial selon l’échelle par défaut.
            ApplyScaleAndRebuild();

            // Notifie la vue des changements principaux.
            RaiseMany(nameof(SourceName), nameof(Scale));
        }

        // --------------------------------------------------------------------
        // Méthode principale : construit le graphique selon l’échelle choisie
        // --------------------------------------------------------------------

        /// <summary>
        /// Applique le niveau d’agrégation choisi (jour, mois, année)
        /// puis reconstruit les axes et les séries du graphique.
        /// </summary>
        private void ApplyScaleAndRebuild()
        {
            // Étape 1 : agrège les données selon l’échelle actuelle (via DataTransformationService).
            _working = new List<LoadRecord>(_transform.Aggregate(_raw, _scale));

            // Étape 2 : sépare les données agrégées en deux listes distinctes :
            // - _times pour les dates (axe X)
            // - _values pour les valeurs numériques (axe Y)
            _times = new List<DateTime>(_working.Count);
            _values = new List<double>(_working.Count);

            foreach (var record in _working)
            {
                _times.Add(record.Timestamp);
                _values.Add(record.Value);
            }

            // Étape 3 : détermine la rotation des étiquettes en fonction de l’échelle choisie.
            int labelsRotation = _scale == ImportScale.Day ? 15 : 0;

            // Étape 4 : configuration de l’axe X (temps)
            // Chaque valeur sur l’axe X correspond à l’index d’un point (_times[i]).
            XAxes = new[]
            {
                new Axis
                {
                    Name = "Time",
                    Labeler = v =>
                    {
                        int i = (int)Math.Round(v);

                        // Évite les dépassements d’index.
                        if (i < 0 || i >= _times.Count)
                            return string.Empty;

                        // Retourne la date formatée selon l’échelle.
                        return FormatAxisLabel(_times[i]);
                    },
                    LabelsRotation = labelsRotation
                }
            };

            // Étape 5 : configuration de l’axe Y (valeurs)
            // Chaque graduation affiche les valeurs numériques arrondies à deux décimales.
            YAxes = new[]
            {
                new Axis
                {
                    Name = "Value",
                    Labeler = v => v.ToString("0.##")
                }
            };

            // Étape 6 : création de la série de données (courbe principale)
            // On utilise une collection observable pour permettre une mise à jour dynamique.
            var valuesObs = new ObservableCollection<double>(_values);

            var line = new LineSeries<double>
            {
                Name = $"{SourceName ?? "Series"} ({_scale})",
                Values = valuesObs,
                GeometrySize = 4,
                LineSmoothness = 0
            };

            // Affecte la série créée au graphique.
            ChartSeries = new[] { line };

            // Étape 7 : ajustement des limites et de la largeur des unités sur l’axe X.
            var maxIndex = _values.Count > 0 ? _values.Count - 1 : 0;

            foreach (var axis in XAxes)
            {
                axis.UnitWidth = 1;
                axis.MinLimit = -0.5;
                axis.MaxLimit = maxIndex + 0.5;
            }

            // Étape 8 : notification finale à la vue pour rafraîchir le graphique.
            RaiseMany(nameof(ChartSeries), nameof(XAxes), nameof(YAxes));
        }
    }
}
