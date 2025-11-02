using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using Chart_Energy.Models;
using Chart_Energy.Services;

namespace Chart_Energy.ViewModels
{
    /// <summary>
    /// ViewModel principal responsable de la logique d’importation de fichiers.
    /// Il permet à l’utilisateur de sélectionner un fichier CSV ou Excel,
    /// de charger son contenu, de prévisualiser les données et de valider l’import.
    /// Ce composant est utilisé dans le cadre du pattern MVVM.
    /// </summary>
    public class ImportViewModel : INotifyPropertyChanged
    {
        // --------------------------------------------------------------------
        // SECTION 1 : Dépendances externes (services utilisés)
        // --------------------------------------------------------------------

        /// <summary>
        /// Service de chargement des fichiers CSV.
        /// Contient la logique de lecture et de conversion des fichiers texte.
        /// </summary>
        private readonly CsvDataLoader _csv;

        /// <summary>
        /// Service de chargement des fichiers Excel (.xlsx).
        /// Utilise ClosedXML pour lire les feuilles de calcul.
        /// </summary>
        private readonly ExcelDataLoader _xlsx;

        /// <summary>
        /// Service chargé de transformer ou agréger les données importées.
        /// (Non utilisé directement ici, mais injecté pour extension future.)
        /// </summary>
        private readonly DataTransformationService _transform;

        /// <summary>
        /// Service responsable de la gestion et du formatage des messages d’erreur.
        /// Fournit des méthodes pour afficher les erreurs lisiblement.
        /// </summary>
        private readonly ErrorHandlerService _errors;

        // --------------------------------------------------------------------
        // SECTION 2 : Champs privés de gestion d’état
        // --------------------------------------------------------------------

        /// <summary>
        /// Chemin absolu du fichier actuellement importé.
        /// Permet d’afficher le nom du fichier à l’utilisateur.
        /// </summary>
        private string? _filePath;

        /// <summary>
        /// Message d’erreur actuel (si une erreur survient lors de l’importation).
        /// Sert à informer l’utilisateur via l’interface.
        /// </summary>
        private string? _errorMessage;

        /// <summary>
        /// État global du ViewModel.
        /// Peut prendre les valeurs "Idle", "Loading", "Loaded" ou "Error".
        /// Sert à afficher le statut dans l’interface graphique.
        /// </summary>
        private string _status = "Idle";

        /// <summary>
        /// Objet contenant le dernier résultat d’importation complet.
        /// Conserve les données importées et les éventuelles erreurs.
        /// </summary>
        private ImportResult? _lastImportResult;

        // --------------------------------------------------------------------
        // SECTION 3 : Collections liées à la vue
        // --------------------------------------------------------------------

        /// <summary>
        /// Liste observable des enregistrements importés.
        /// Cette collection est liée à la vue pour afficher un aperçu du contenu du fichier.
        /// Chaque modification (ajout ou suppression) déclenche une mise à jour automatique.
        /// </summary>
        public ObservableCollection<LoadRecord> PreviewRows { get; } = new();

        // --------------------------------------------------------------------
        // SECTION 4 : Propriétés liées à l’interface utilisateur
        // --------------------------------------------------------------------

        /// <summary>
        /// Chemin du fichier importé (lecture seule pour la vue).
        /// Déclenche la mise à jour du bouton "Accepter" lors de chaque modification.
        /// </summary>
        public string? FilePath
        {
            get => _filePath;
            private set
            {
                _filePath = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanAccept));
            }
        }

        /// <summary>
        /// Message d’erreur courant affiché à l’écran.
        /// Modifie également les propriétés dérivées HasError et CanAccept.
        /// </summary>
        public string? ErrorMessage
        {
            get => _errorMessage;
            private set
            {
                _errorMessage = value;

                // Actualise toutes les propriétés dépendantes
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(CanAccept));

                // Actualise l’état de la commande "Accepter"
                _acceptCommand?.RaiseCanExecuteChanged();
            }
        }

        /// <summary>
        /// Retourne vrai si un message d’erreur est présent.
        /// </summary>
        public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

        /// <summary>
        /// État actuel du processus (Idle, Loading, Loaded, Error).
        /// Mis à jour à chaque changement d’étape.
        /// </summary>
        public string Status
        {
            get => _status;
            private set
            {
                _status = value;
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// Texte décrivant le nombre de lignes actuellement chargées pour l’aperçu.
        /// Exemple : "Rows: 42"
        /// </summary>
        public string RowCountText => PreviewRows.Count > 0 ? $"Rows: {PreviewRows.Count}" : string.Empty;

        /// <summary>
        /// Indique si le bouton "Accepter" doit être activé dans la vue.
        /// Le bouton est actif uniquement si au moins une ligne est chargée et qu’il n’y a pas d’erreur.
        /// </summary>
        public bool CanAccept => !HasError && PreviewRows.Count > 0;

        // --------------------------------------------------------------------
        // SECTION 5 : Commandes et événements
        // --------------------------------------------------------------------

        /// <summary>
        /// Commande permettant de réinitialiser complètement le ViewModel (vider l’aperçu, effacer les erreurs, etc.).
        /// </summary>
        public ICommand ClearCommand { get; }

        /// <summary>
        /// Commande liée au bouton "Accepter", pour valider l’importation.
        /// </summary>
        private readonly RelayCommand _acceptCommand;

        /// <summary>
        /// Exposition publique de la commande "Accepter" pour la vue.
        /// </summary>
        public ICommand AcceptCommand => _acceptCommand;

        /// <summary>
        /// Événement déclenché lorsqu’une propriété est modifiée.
        /// Nécessaire pour le data-binding WPF.
        /// </summary>
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Événement déclenché lorsque l’utilisateur valide l’importation.
        /// Permet au parent (contrôleur ou autre ViewModel) d’être notifié.
        /// </summary>
        public event Action<ImportResult>? ImportAccepted;

        // --------------------------------------------------------------------
        // SECTION 6 : Constructeurs
        // --------------------------------------------------------------------

        /// <summary>
        /// Constructeur par défaut.
        /// Initialise les services et les commandes avec leurs comportements standards.
        /// </summary>
        public ImportViewModel()
            : this(new CsvDataLoader(), new ExcelDataLoader(), new DataTransformationService(), new ErrorHandlerService())
        {
        }

        /// <summary>
        /// Constructeur utilisé pour l’injection de dépendances (tests unitaires ou configuration spécifique).
        /// </summary>
        public ImportViewModel(CsvDataLoader csv,
                               ExcelDataLoader xlsx,
                               DataTransformationService transform,
                               ErrorHandlerService errors)
        {
            _csv = csv;
            _xlsx = xlsx;
            _transform = transform;
            _errors = errors;

            // Initialisation des commandes et leur logique associée
            ClearCommand = new RelayCommand(_ => Clear());
            _acceptCommand = new RelayCommand(_ => OnAccept(), _ => CanAccept);

            // Gestion automatique de la mise à jour de l’interface quand la collection change
            PreviewRows.CollectionChanged += (_, __) =>
            {
                OnPropertyChanged(nameof(RowCountText));
                OnPropertyChanged(nameof(CanAccept));
                _acceptCommand.RaiseCanExecuteChanged();
            };
        }

        // --------------------------------------------------------------------
        // SECTION 7 : Chargement asynchrone des fichiers
        // --------------------------------------------------------------------

        /// <summary>
        /// Charge un fichier CSV de manière asynchrone et remplit la prévisualisation.
        /// </summary>
        public async Task LoadCsvAsync(string path)
        {
            await LoadCoreAsync(path, FileKind.Csv);
        }

        /// <summary>
        /// Charge un fichier Excel (.xlsx) de manière asynchrone et remplit la prévisualisation.
        /// </summary>
        public async Task LoadXlsxAsync(string path)
        {
            await LoadCoreAsync(path, FileKind.Xlsx);
        }

        /// <summary>
        /// Méthode interne commune pour le chargement d’un fichier CSV ou Excel.
        /// Elle choisit le service approprié, gère les erreurs, et actualise la vue.
        /// </summary>
        private async Task LoadCoreAsync(string path, FileKind kind)
        {
            try
            {
                // 1️⃣ Préparation du chargement
                // Réinitialisation de l’état et affichage du statut "Loading"
                Status = "Loading…";
                ErrorMessage = null;
                FilePath = path;
                PreviewRows.Clear();

                // 2️⃣ Chargement du fichier selon son type
                ImportResult result = kind switch
                {
                    FileKind.Csv => await _csv.LoadAsync(path),
                    FileKind.Xlsx => await _xlsx.LoadAsync(path),
                    _ => throw new NotSupportedException()
                };
                _lastImportResult = result;

                // 3️⃣ Vérifie si des erreurs sont survenues pendant l’import
                if (result.Errors.Count > 0)
                {
                    ErrorMessage = string.Join(Environment.NewLine, result.Errors);
                    Status = "Error";
                    return;
                }

                // 4️⃣ Si tout est correct, remplit la liste observable avec les données lues
                foreach (var record in result.Records)
                    PreviewRows.Add(record);

                // 5️⃣ Mise à jour finale du statut et rafraîchissement des propriétés liées à la vue
                Status = "Loaded";
                OnPropertyChanged(nameof(RowCountText));
                OnPropertyChanged(nameof(CanAccept));
                _acceptCommand.RaiseCanExecuteChanged();
            }
            catch (FormatException ex)
            {
                // Gestion spécifique des erreurs de structure de fichier
                ErrorMessage = _errors.Printable("Import error: malformed file.", ex);
                Status = "Error";
            }
            catch (Exception ex)
            {
                // Gestion générique de toute autre exception (IO, accès refusé, etc.)
                ErrorMessage = _errors.Printable("Unexpected import error.", ex);
                Status = "Error";
            }
        }

        // --------------------------------------------------------------------
        // SECTION 8 : Réinitialisation du ViewModel
        // --------------------------------------------------------------------

        /// <summary>
        /// Vide toutes les données du ViewModel et remet l’état initial.
        /// Appelé quand l’utilisateur clique sur "Clear" ou après un import invalide.
        /// </summary>
        private void Clear()
        {
            // Réinitialisation complète des données
            FilePath = null;
            ErrorMessage = null;
            Status = "Idle";
            PreviewRows.Clear();

            // Notification complète pour rafraîchir l’interface
            OnPropertyChanged(nameof(RowCountText));
            OnPropertyChanged(nameof(CanAccept));
            _acceptCommand.RaiseCanExecuteChanged();
        }

        // --------------------------------------------------------------------
        // SECTION 9 : Validation et notification
        // --------------------------------------------------------------------

        /// <summary>
        /// Confirme l’importation actuelle et déclenche l’événement ImportAccepted.
        /// Sert de passerelle vers le reste de l’application (graphique, traitement, etc.).
        /// </summary>
        private void OnAccept()
        {
            // Vérifie que la commande est valide avant de procéder
            if (!CanAccept)
                return;

            // Récupération des données à valider
            var sourceName = _lastImportResult?.SourceName ?? "file";
            var raw = _lastImportResult?.Records ?? PreviewRows.ToList();

            // Création d’un nouvel objet ImportResult
            var result = new ImportResult(raw, sourceName);

            // Notification des observateurs (ex : ChartViewModel)
            ImportAccepted?.Invoke(result);
        }

        // --------------------------------------------------------------------
        // SECTION 10 : Utilitaires internes
        // --------------------------------------------------------------------

        private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (Equals(field, value))
                return false;

            field = value;
            OnPropertyChanged(name);
            return true;
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        /// <summary>
        /// Types de fichiers supportés pour l’importation.
        /// </summary>
        private enum FileKind { Csv, Xlsx }
    }

    // ------------------------------------------------------------------------
    // SECTION 11 : Commande de support (RelayCommand)
    // ------------------------------------------------------------------------

    /// <summary>
    /// Implémentation générique d’une commande pour le pattern MVVM.
    /// Permet de lier des actions (Execute) et des conditions d’activation (CanExecute)
    /// à des éléments de l’interface utilisateur (boutons, menus…).
    /// </summary>
    public sealed class RelayCommand : ICommand
    {
        private readonly Action<object?> _execute;
        private readonly Predicate<object?>? _canExecute;

        public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }

        public bool CanExecute(object? parameter)
        {
            return _canExecute?.Invoke(parameter) ?? true;
        }

        public void Execute(object? parameter)
        {
            _execute(parameter);
        }

        public event EventHandler? CanExecuteChanged;

        public void RaiseCanExecuteChanged()
        {
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
