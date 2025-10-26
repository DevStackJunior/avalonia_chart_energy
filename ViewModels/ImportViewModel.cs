using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Input;
using Chart_Energy.Models;
using Chart_Energy.Services;
using static Chart_Energy.Services.DataTransformationService;
using static SkiaSharp.HarfBuzz.SKShaper;

namespace Chart_Energy.ViewModels
{
    public class ImportViewModel : INotifyPropertyChanged
    {
        private readonly CsvDataLoader _csv;
        private readonly ExcelDataLoader _xlsx;
        private readonly DataTransformationService _transform;
        private readonly ErrorHandlerService _errors;

        private string? _filePath;
        private string? _errorMessage;
        private string _status = "Idle";

        public ObservableCollection<LoadRecord> PreviewRows { get; } = new();

        public string? FilePath
        {
            get => _filePath;
            private set { _filePath = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanAccept)); }
        }

        public string? ErrorMessage
        {
            get => _errorMessage;
            private set
            {
                _errorMessage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(CanAccept));
                _acceptCommand?.RaiseCanExecuteChanged();
            }
        }
        private ImportResult? _lastImportResult;
        public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

        public string Status
        {
            get => _status;
            private set { _status = value; OnPropertyChanged(); }
        }

        public string RowCountText => PreviewRows.Count > 0 ? $"Rows: {PreviewRows.Count}" : string.Empty;

        public bool CanAccept => !HasError && PreviewRows.Count > 0;

        public ICommand ClearCommand { get; }
        private readonly RelayCommand _acceptCommand;
        public ICommand AcceptCommand => _acceptCommand;

        public event PropertyChangedEventHandler? PropertyChanged;

        public event Action<ImportResult>? ImportAccepted;

        public ImportViewModel()
            : this(new CsvDataLoader(), new ExcelDataLoader(), new DataTransformationService(), new ErrorHandlerService())
        {
        }

        public ImportViewModel(CsvDataLoader csv,
                               ExcelDataLoader xlsx,
                               DataTransformationService transform,
                               ErrorHandlerService errors)
        {
            _csv = csv;
            _xlsx = xlsx;
            _transform = transform;
            _errors = errors;

            ClearCommand = new RelayCommand(_ => Clear());
            _acceptCommand = new RelayCommand(_ => OnAccept(), _ => CanAccept);


            // هر تغییری در ردیف‌ها => RowCountText/CanAccept آپدیت و دکمه Apply ریفرش شود
            PreviewRows.CollectionChanged += (_, __) =>
            {
                OnPropertyChanged(nameof(RowCountText));
                OnPropertyChanged(nameof(CanAccept));
                _acceptCommand.RaiseCanExecuteChanged();
            };
        }

        public async Task LoadCsvAsync(string path)
        {
            await LoadCoreAsync(path, FileKind.Csv);
        }

        public async Task LoadXlsxAsync(string path)
        {
            await LoadCoreAsync(path, FileKind.Xlsx);
        }

        private async Task LoadCoreAsync(string path, FileKind kind)
        {
            try
            {
                Status = "Loading…";
                ErrorMessage = null;
                FilePath = path;
                PreviewRows.Clear();

                ImportResult result = kind switch
                {
                    FileKind.Csv => await _csv.LoadAsync(path),
                    FileKind.Xlsx => await _xlsx.LoadAsync(path),
                    _ => throw new NotSupportedException()
                };
                _lastImportResult = result;

                if (result.Errors.Count > 0)
                {
                    ErrorMessage = string.Join(Environment.NewLine, result.Errors);
                    Status = "Error";
                    return;
                }

                foreach (var r in result.Records)
                    PreviewRows.Add(r);

                Status = "Loaded";
                OnPropertyChanged(nameof(RowCountText));
                OnPropertyChanged(nameof(CanAccept));
                _acceptCommand.RaiseCanExecuteChanged();

            }
            catch (FormatException ex)
            {
                ErrorMessage = _errors.Printable("Import error: malformed file.", ex);
                Status = "Error";
            }
            catch (Exception ex)
            {
                ErrorMessage = _errors.Printable("Unexpected import error.", ex);
                Status = "Error";
            }
        }

        private void Clear()
        {
            FilePath = null;
            ErrorMessage = null;
            Status = "Idle";
            PreviewRows.Clear();
            OnPropertyChanged(nameof(RowCountText));
            OnPropertyChanged(nameof(CanAccept));
            _acceptCommand.RaiseCanExecuteChanged();
        }

        private void OnAccept()
        {
            if (!CanAccept) return;

            var sourceName = _lastImportResult?.SourceName ?? "file";
            var raw = _lastImportResult?.Records ?? PreviewRows.ToList();
            var result = new ImportResult(raw, sourceName);

            ImportAccepted?.Invoke(result);
        }

        private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(name);
            return true;
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        private enum FileKind { Csv, Xlsx }
    }

    public sealed class RelayCommand : ICommand
    {
        private readonly Action<object?> _execute;
        private readonly Predicate<object?>? _canExecute;

        public RelayCommand(Action<object?> execute, Predicate<object?>? canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }

        public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;
        public void Execute(object? parameter) => _execute(parameter);

        public event EventHandler? CanExecuteChanged;
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
