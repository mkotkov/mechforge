using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MechForge.Wpf.Controls;
using MechForge.Wpf.ViewModels;

namespace MechForge.Wpf;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is MainViewModel vm && e.NewValue is ProjectTreeNode node)
            vm.SelectNode(node);
    }

    private void FlowTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is MainViewModel vm && e.NewValue is MainViewModel.KinematicFlowNode node)
            vm.SelectedFlowNode = node;
    }

    private void ParameterInput_Changed(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.ValidateAndCalculateCommand.Execute(null);
    }

    private void DataGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            Dispatcher.BeginInvoke(() => vm.ValidateAndCalculateCommand.Execute(null));
    }
}

public sealed class IndexPlusOneConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is int idx ? idx + 1 : value;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}