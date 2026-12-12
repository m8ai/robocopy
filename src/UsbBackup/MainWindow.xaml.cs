using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using UsbBackup.ViewModels;

namespace UsbBackup;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Ausgabe automatisch nach unten scrollen
        ((INotifyCollectionChanged)OutputList.Items).CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add && OutputList.Items.Count > 0)
                OutputList.ScrollIntoView(OutputList.Items[^1]);
        };
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!ViewModel.ConfirmClose())
            e.Cancel = true;
        base.OnClosing(e);
    }

    private void CopyOutput_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        var lines = OutputList.SelectedItems.Count > 0
            ? OutputList.SelectedItems.Cast<string>()
            : OutputList.Items.Cast<string>();
        Clipboard.SetText(string.Join(Environment.NewLine, lines));
    }
}
