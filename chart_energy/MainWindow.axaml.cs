using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Chart_Energy.ViewModels;
using Chart_Energy.Views;

namespace Chart_Energy
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
        }

        private async void OnImportClick(object? sender, RoutedEventArgs e)
        {
            var importView = new ImportDialog();

            var host = new Window
            {
                Title = "Import Data",
                Width = 900,
                Height = 600,
                Content = importView,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            if (importView.DataContext is ImportViewModel vm)
            {
                vm.ImportAccepted += result =>
                {
                    var chartVm = (ChartViewHost?.DataContext as ChartViewModel);
                    chartVm?.LoadFromRecords(result.Records, result.SourceName);
                    host.Close();
                };
            }

            await host.ShowDialog(this);
        }
    }
}
