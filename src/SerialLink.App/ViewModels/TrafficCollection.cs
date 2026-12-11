using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace SerialLink.App.ViewModels;

/// <summary>
/// ObservableCollection with batched append and bounded head-trimming to keep 10,000-frame UI updates fast.
/// </summary>
public sealed class TrafficCollection<T> : ObservableCollection<T>
{
    public void AddRangeAndTrim(IReadOnlyList<T> items, int maxItems)
    {
        if (items.Count == 0) return;

        if (items.Count == 1 && Count < maxItems)
        {
            Add(items[0]);
            return;
        }

        CheckReentrancy();
        foreach (var item in items)
        {
            Items.Add(item);
        }

        if (Items.Count > maxItems)
        {
            var excess = Items.Count - maxItems;
            if (Items is List<T> list)
            {
                list.RemoveRange(0, excess);
            }
            else
            {
                for (var i = 0; i < excess; i++) Items.RemoveAt(0);
            }
        }

        OnPropertyChanged(new PropertyChangedEventArgs("Count"));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
