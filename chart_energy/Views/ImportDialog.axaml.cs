using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Chart_Energy.ViewModels;

namespace Chart_Energy.Views
{
    public partial class ImportDialog : UserControl
    {
        public ImportDialog()
        {
            InitializeComponent();
        }

        private async void OnSelectCsvFileClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is not ImportViewModel vm) return;
            var path = await PickFileAsync(new[] { "csv" }, "CSV Files");
            if (!string.IsNullOrWhiteSpace(path))
            {
                await vm.LoadCsvAsync(path);
            }
        }

        private async void OnSelectXlsxFileClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is not ImportViewModel vm) return;
            var path = await PickFileAsync(new[] { "xlsx" }, "Excel Files");
            if (!string.IsNullOrWhiteSpace(path))
            {
                await vm.LoadXlsxAsync(path);
            }
        }

        private async Task<string?> PickFileAsync(string[] extensions, string name)
        {
            var window = this.VisualRoot as Window;
            if (window is null) return null;

            var dialog = new OpenFileDialog
            {
                AllowMultiple = false,
                Filters =
                {
                    new FileDialogFilter
                    {
                        Name = name,
                        Extensions = extensions.ToList()
                    }
                }
            };

            var result = await dialog.ShowAsync(window);
            return (result is { Length: > 0 }) ? result[0] : null;
        }
    }
}
