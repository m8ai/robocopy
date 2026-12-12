using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Backupz.ViewModels;

namespace Backupz;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Ausgabe automatisch nach unten scrollen – aber nur, wenn man unten ist.
        // Wer nach oben scrollt, um etwas nachzulesen, wird nicht ständig zurückgerissen.
        OutputList.Loaded += (_, _) =>
        {
            if (FindChild<ScrollViewer>(OutputList) is not { } viewer) return;
            viewer.ScrollChanged += (_, e) =>
            {
                if (e.ExtentHeightChange == 0)
                    _autoScroll = viewer.VerticalOffset >= viewer.ScrollableHeight - 1;
            };
        };

        ((INotifyCollectionChanged)OutputList.Items).CollectionChanged += (_, _) =>
        {
            if (_autoScroll && OutputList.Items.Count > 0)
                OutputList.ScrollIntoView(OutputList.Items[^1]);
        };
    }

    private bool _autoScroll = true;

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            if (FindChild<T>(child) is { } nested) return nested;
        }
        return null;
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
