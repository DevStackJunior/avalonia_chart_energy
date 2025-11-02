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
    /// <summary>
    /// ViewModel responsable de l’affichage de fonctions mathématiques
    /// sous forme de graphiques (ex : x², sin(x), x·sin(x)).
    /// Il permet de modifier dynamiquement les bornes, le pas d’échantillonnage
    /// et les fonctions visibles à l’écran.
    /// </summary>
    public sealed class FunctionViewModel : INotifyPropertyChanged
    {
        // --------------------------------------------------------------------
        // Événement de notification de changement de propriété (MVVM)
        // --------------------------------------------------------------------
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Déclenche un événement pour signaler le changement d’une propriété.
        /// </summary>
        private void Raise([CallerMemberName] string? p = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));

        /// <summary>
        /// Déclenche plusieurs notifications de changement à la fois.
        /// </summary>
        private void RaiseMany(params string[] names)
        {
            foreach (var n in names)
                Raise(n);
        }

        // --------------------------------------------------------------------
        // Champs internes de configuration : bornes et pas d’échantillonnage
        // --------------------------------------------------------------------

        private double _start = -10;
        private double _end = 10;
        private double _step = 0.1;

        /// <summary>
        /// Valeur minimale de l’intervalle sur l’axe X.
        /// Chaque modification reconstruit le graphique.
        /// </summary>
        public double Start
        {
            get => _start;
            set
            {
                _start = value;
                Rebuild();
                Raise();
            }
        }

        /// <summary>
        /// Valeur maximale de l’intervalle sur l’axe X.
        /// </summary>
        public double End
        {
            get => _end;
            set
            {
                _end = value;
                Rebuild();
                Raise();
            }
        }

        /// <summary>
        /// Pas d’échantillonnage (distance entre deux points calculés).
        /// Empêche l’utilisateur de définir une valeur négative ou nulle.
        /// </summary>
        public double Step
        {
            get => _step;
            set
            {
                if (value <= 0)
                    _step = 0.1;
                else
                    _step = value;

                Rebuild();
                Raise();
            }
        }

        // --------------------------------------------------------------------
        // Paramètres booléens : affichage des différentes fonctions
        // --------------------------------------------------------------------

        private bool _showX2 = true;
        private bool _showSin = true;
        private bool _showXSin = true;

        /// <summary>
        /// Indique si la fonction x² doit être affichée.
        /// </summary>
        public bool ShowX2
        {
            get => _showX2;
            set
            {
                _showX2 = value;
                Rebuild();
                Raise();
            }
        }

        /// <summary>
        /// Indique si la fonction sin(x) doit être affichée.
        /// </summary>
        public bool ShowSin
        {
            get => _showSin;
            set
            {
                _showSin = value;
                Rebuild();
                Raise();
            }
        }

        /// <summary>
        /// Indique si la fonction x·sin(x) doit être affichée.
        /// </summary>
        public bool ShowXSin
        {
            get => _showXSin;
            set
            {
                _showXSin = value;
                Rebuild();
                Raise();
            }
        }

        // --------------------------------------------------------------------
        // Propriétés de données graphiques (LiveCharts)
        // --------------------------------------------------------------------

        public ObservableCollection<ISeries> Series { get; } = new();

        public Axis[] XAxes { get; }

        public Axis[] YAxes { get; }

        // --------------------------------------------------------------------
        // Constructeur
        // --------------------------------------------------------------------
        /// <summary>
        /// Initialise les axes du graphique et génère la première série de données.
        /// </summary>
        public FunctionViewModel()
        {
            // Configuration de l’axe horizontal (X)
            XAxes = new[]
            {
                new Axis
                {
                    Name = "x",
                    MinLimit = Start,
                    MaxLimit = End,
                    SeparatorsPaint = new SolidColorPaint(new SKColor(220, 220, 220))
                }
            };

            // Configuration de l’axe vertical (Y)
            YAxes = new[]
            {
                new Axis
                {
                    Name = "f(x)",
                    SeparatorsPaint = new SolidColorPaint(new SKColor(220, 220, 220))
                }
            };

            // Construction initiale du graphique
            Rebuild();
        }

        // --------------------------------------------------------------------
        // Reconstruction complète du graphique
        // --------------------------------------------------------------------
        /// <summary>
        /// Recalcule et redessine toutes les fonctions selon les paramètres actuels.
        /// Supprime les séries existantes, recrée les points et redéfinit les axes.
        /// </summary>
        private void Rebuild()
        {
            // Étape 1 : vider les anciennes séries pour éviter les doublons.
            Series.Clear();

            // Étape 2 : récupérer les fonctions mathématiques disponibles.
            var builtIns = FunctionExtensions.GetBuiltInFunctions();

            // Étape 3 : fonction interne locale permettant d’ajouter une courbe.
            void add(string label, Func<double, double> fx, SKColor color)
            {
                // Génère les points d’échantillonnage à partir des bornes et du pas.
                var sampledPoints = fx
                    .Sample(Start, End, Step)
                    .Select(p => new ObservablePoint(p.X, p.Y))
                    .ToArray();

                // Crée une nouvelle série de type "courbe"
                var series = new LineSeries<ObservablePoint>
                {
                    Name = label,
                    Values = sampledPoints,
                    GeometrySize = 0,
                    Stroke = new SolidColorPaint(color)
                    {
                        StrokeThickness = 2
                    },
                    Fill = null,
                    XToolTipLabelFormatter = x => $"x={x:0.###}",
                    YToolTipLabelFormatter = y => $"y={y:0.###}"
                };

                // Ajoute la série créée à la collection affichée.
                Series.Add(series);
            }

            // Étape 4 : ajouter les fonctions activées par l’utilisateur.

            if (ShowX2)
                add(builtIns[0].Label, builtIns[0].Fx, new SKColor(66, 133, 244));

            if (ShowSin)
                add(builtIns[1].Label, builtIns[1].Fx, new SKColor(219, 68, 55));

            if (ShowXSin)
                add(builtIns[2].Label, builtIns[2].Fx, new SKColor(244, 180, 0));

            // Étape 5 : ajustement des bornes de l’axe X selon les nouvelles valeurs.
            if (XAxes is { Length: > 0 })
            {
                XAxes[0].MinLimit = Start;
                XAxes[0].MaxLimit = End;
            }

            // Étape 6 : notifier la vue pour mettre à jour les éléments graphiques.
            RaiseMany(nameof(Series), nameof(XAxes), nameof(YAxes));
        }
    }
}
