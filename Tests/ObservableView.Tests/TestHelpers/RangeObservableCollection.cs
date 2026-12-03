using System.Collections.Specialized;
using System.ComponentModel;

namespace ObservableView.Tests.TestHelpers
{
    /// <summary>
    /// An <see cref="ObservableCollection{T}"/> that adds several items with a single Add notification,
    /// like the page loads of Paging.MAUI's InfiniteScrollCollection.
    /// </summary>
    public sealed class RangeObservableCollection<T> : ObservableCollection<T>
    {
        public RangeObservableCollection(IEnumerable<T> items)
            : base(items)
        {
        }

        public void AddRange(IReadOnlyList<T> items)
        {
            this.CheckReentrancy();

            var startIndex = this.Count;
            foreach (var item in items)
            {
                this.Items.Add(item);
            }

            this.OnPropertyChanged(new PropertyChangedEventArgs(nameof(this.Count)));
            this.OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            this.OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, items.ToList(), startIndex));
        }
    }
}
