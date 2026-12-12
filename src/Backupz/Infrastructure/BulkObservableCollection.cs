using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Backupz.Infrastructure;

/// <summary>
/// ObservableCollection, die viele Einträge auf einmal hinzufügen kann und dabei nur
/// EIN Änderungs-Ereignis auslöst (statt eines pro Zeile).
/// </summary>
public sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    /// <summary>Hängt <paramref name="items"/> an und entfernt vorne alles über <paramref name="maxCount"/>.</summary>
    public void AddRange(IReadOnlyCollection<T> items, int maxCount)
    {
        if (items.Count == 0) return;
        CheckReentrancy();

        var list = (List<T>)Items; // ObservableCollection() verwendet intern eine List<T>
        list.AddRange(items);
        int excess = list.Count - maxCount;
        if (excess > 0)
            list.RemoveRange(0, excess);

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
